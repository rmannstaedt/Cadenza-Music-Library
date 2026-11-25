using System.ComponentModel;
using System.IO;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Presentation.Services;

namespace Cadenza.Presentation.ViewModels;

// Carries the pane's roots, kind, sort, and scan evidence into Folder Tree projection.
internal sealed record FolderTreePaneProjectionInput(
    string Key,
    bool IsCombined,
    FolderTreePaneKind Kind,
    IReadOnlyCollection<string> RootKeys,
    string SortColumn,
    ListSortDirection SortDirection,
    IReadOnlyDictionary<string, IReadOnlyCollection<AudioLocationScanIssue>> Issues);

// Returns prepared rows and status for one pane so the workspace can publish them together.
internal sealed record FolderTreePaneProjection(
    IReadOnlyCollection<FolderTreeRowViewModel> Rows,
    string StatusText,
    string? SortColumn = null,
    ListSortDirection SortDirection = ListSortDirection.Ascending);

// Turns committed audio and intake observations into genre and tier-specific Folder Tree panes.
internal sealed class FolderTreeProjector(AudioGenreStorageScope? genre)
{
    // Indexes shared observations once and builds the requested pane projections from the same snapshot.
    public IReadOnlyDictionary<string, FolderTreePaneProjection> Project(
        AudioLocationSnapshotState state,
        AudioIntakeState intake,
        IReadOnlyCollection<FolderTreePaneProjectionInput> panes,
        LibraryDataScope dataScope = LibraryDataScope.All)
    {
        var rootKeys = panes.SelectMany(pane => pane.RootKeys).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var folders = state.DiscLocations
            .Where(location => rootKeys.Contains(location.RootKey))
            .ToLookup(location => location.RootKey, StringComparer.OrdinalIgnoreCase);
        var files = state.AudioFileLocations
            .Where(file => rootKeys.Contains(file.DiscLocation.RootKey))
            .ToLookup(file => file.DiscLocation.RootKey, StringComparer.OrdinalIgnoreCase);
        var discIds = folders.SelectMany(group => group).Select(folder => folder.CatalogDiscId)
            .Concat(state.RepairIssues.Select(issue => issue.DiscId)).OfType<int>().ToHashSet();
        var catalog = state.CatalogTracks
            .Where(track => discIds.Contains(track.DiscId))
            .GroupBy(track => track.DiscId)
            .Select(group => BuildCatalogDisc(group.ToArray()))
            .ToDictionary(disc => disc.DiscId);
        var rootsByKey = state.Roots.ToDictionary(root => root.Key, StringComparer.OrdinalIgnoreCase);
        var repairsByDisc = state.RepairIssues.Where(issue => issue.DiscId.HasValue)
            .ToLookup(issue => issue.DiscId!.Value);
        var movesByDisc = state.GenreMoves.ToDictionary(move => move.DiscId);

        var projections = new Dictionary<string, FolderTreePaneProjection>(StringComparer.OrdinalIgnoreCase);
        foreach (var pane in panes)
        {
            var roots = pane.RootKeys.Where(rootsByKey.ContainsKey).Select(key => rootsByKey[key]);
            var projection = pane.Kind switch
            {
                FolderTreePaneKind.Unknown => ProjectIntake(intake),
                FolderTreePaneKind.Missing => ProjectMissing(pane, roots, files, catalog),
                FolderTreePaneKind.Errors => ProjectErrors(state, dataScope, catalog, rootsByKey, movesByDisc),
                _ => ProjectFiles(pane, roots, folders, files, catalog, repairsByDisc, movesByDisc)
            };
            projections.Add(pane.Key, projection with
            {
                Rows = PrepareRows(projection.Rows, pane.SortColumn, pane.SortDirection),
                SortColumn = pane.SortColumn,
                SortDirection = pane.SortDirection
            });
        }

        return projections;
    }

    // Builds FILES from current roots and substitutes an unavailable-root warning for that root's prior rows.
    private FolderTreePaneProjection ProjectFiles(
        FolderTreePaneProjectionInput pane,
        IEnumerable<AudioStorageRoot> roots,
        ILookup<string, AudioDiscLocationObservation> folders,
        ILookup<string, AudioFileLocationObservation> files,
        IReadOnlyDictionary<int, CatalogDiscProjection> catalog,
        ILookup<int, CatalogRepairIssue> repairs,
        IReadOnlyDictionary<int, AudioGenreMoveEvidence> moves)
    {
        var rows = new List<FolderTreeRowViewModel>();
        var unavailable = 0;
        var foundFiles = 0;
        foreach (var root in roots)
        {
            var issues = pane.Issues.GetValueOrDefault(root.Key) ?? [];
            var unavailableIssue = FindUnavailableRootIssue(root, issues);
            if (unavailableIssue is not null)
            {
                unavailable++;
                rows.Add(BuildIssueRow(root, unavailableIssue, pane.IsCombined));
                continue;
            }

            var found = files[root.Key].Where(IsKnownFile).ToArray();
            foundFiles += found.Length;
            rows.AddRange(found.Select(file => MarkRepair(
                BuildFileRow(root, file, catalog, pane.IsCombined), repairs, moves)));
            var folderPathsWithFiles = found
                .Select(file => file.DiscLocation.RelativeFolderPath)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            rows.AddRange(BuildDiscOnlyRows(folders[root.Key], root, folderPathsWithFiles, catalog, pane.IsCombined)
                .Select(row => MarkRepair(row, repairs, moves)));
            rows.AddRange(issues.Select(issue => BuildIssueRow(root, issue, pane.IsCombined)));
        }

        var status = $"{CountText(foundFiles, "audio file", "audio files")} from the last successful scan";
        if (unavailable > 0)
        {
            status = $"{CountText(unavailable, "unavailable root", "unavailable roots")}. {status}";
        }

        return new(rows, status);
    }

    // Keeps the ordinary file visible and adds the matching catalog repair state to its presentation.
    private static FolderTreeRowViewModel MarkRepair(
        FolderTreeRowViewModel row, ILookup<int, CatalogRepairIssue> repairs,
        IReadOnlyDictionary<int, AudioGenreMoveEvidence> moves)
    {
        if (row.DiscId is not int discId || row.DiscLocation is not { } folder)
        {
            return row;
        }

        var issue = repairs[discId].FirstOrDefault(repair => repair.IsGenreMove
            ? moves.GetValueOrDefault(discId) is { DestinationStillBound: true } placement && placement.Folders.Any(move =>
                string.Equals(move.RootKey, folder.RootKey, StringComparison.OrdinalIgnoreCase)
                && string.Equals(move.RelativeFolderPath, folder.RelativeFolderPath, StringComparison.OrdinalIgnoreCase))
            : repair.RootKey is null || string.Equals(repair.RootKey, folder.RootKey, StringComparison.OrdinalIgnoreCase));
        return issue is null ? row : row with { Status = "Needs repair", RepairIssue = issue };
    }

    // Projects repair rows into the appropriate tier and genre, including a verified move's destination.
    private FolderTreePaneProjection ProjectErrors(
        AudioLocationSnapshotState state, LibraryDataScope dataScope, IReadOnlyDictionary<int, CatalogDiscProjection> catalog,
        IReadOnlyDictionary<string, AudioStorageRoot> roots, IReadOnlyDictionary<int, AudioGenreMoveEvidence> moves)
    {
        if (state.RepairIssues.Count == 0)
        {
            return new([], "No repair issues");
        }

        var tracks = state.CatalogTracks.ToLookup(track => track.DiscId);
        var membership = LibraryDataScopeClassifier.Classify(state, dataScope);
        var role = LibraryDataScopeClassifier.GetSelectedRootRole(dataScope);
        var relevant = state.RepairIssues.Distinct()
            .Where(issue => IsIssueInScope(issue, role, roots, moves, membership, tracks));
        var rows = relevant.Select(issue =>
        {
            var disc = issue.DiscId is int discId ? catalog.GetValueOrDefault(discId) : null;
            var discIndex = issue.DiscIndex ?? 0;
            var title = disc?.DiscTitle ?? (discIndex > 0 ? "Catalog repair" : "Storage evidence");
            var rootName = issue.RootKey is { } rootKey ? roots.GetValueOrDefault(rootKey)?.DisplayName ?? rootKey : string.Empty;
            return new FolderTreeRowViewModel(issue.DiscId, discIndex, issue.TrackIndex, title,
                disc?.Summary ?? string.Empty, rootName, string.Empty, issue.RelativePath ?? string.Empty,
                issue.Reason, null, disc?.Category ?? (discIndex > 0 ? BuildDiscCategory(discIndex, title) : title),
                FolderCategory: string.IsNullOrWhiteSpace(issue.Genre) ? null : issue.Genre)
            {
                RepairIssue = issue
            };
        }).ToArray();
        return new(rows, CountText(rows.Length, "repair issue", "repair issues"));
    }

    // Uses root, destination, and catalog membership evidence to decide where each issue belongs.
    private bool IsIssueInScope(
        CatalogRepairIssue issue,
        AudioStorageRootRole? role,
        IReadOnlyDictionary<string, AudioStorageRoot> roots,
        IReadOnlyDictionary<int, AudioGenreMoveEvidence> moves,
        LibraryDataScopeMembership membership,
        ILookup<int, AudioCatalogTrack> tracks)
    {
        if (issue.IsGenreMove && issue.DiscId is int moveDiscId && moves.TryGetValue(moveDiscId, out var move))
        {
            return MatchesGenre(issue.Genre) && (role is null
                || FolderTreeRepairIssueScopes.GetBoundMoveRoots(move, roots).Any(root => root.Role == role));
        }
        if (issue.RootKey is { } rootKey)
        {
            return (genre is null || genre.Roots.Any(root => root.Key.Equals(rootKey, StringComparison.OrdinalIgnoreCase)))
                && (role is null || (roots.TryGetValue(rootKey, out var root) && root.Role == role));
        }

        if (role is not null && (issue.DiscId is not int ownedDiscId || !membership.IncludesCatalogDisc(ownedDiscId)))
        {
            return false;
        }

        if (genre is null || !string.IsNullOrWhiteSpace(issue.Genre) || issue.TrackId.HasValue)
        {
            return MatchesGenre(issue.Genre);
        }

        return issue.DiscId is int discId && tracks[discId].Any(track => MatchesGenre(track.Genre));
    }

    private bool MatchesGenre(string? value) => genre is null
        || (EnumDisplay.TryParseTrackGenre(value, out var issueGenre)
            && EnumDisplay.TryParseTrackGenre(genre.GenreFilter, out var workspaceGenre) && issueGenre == workspaceGenre);

    // Shows confirmed missing files and last-known files from currently unavailable roots.
    private FolderTreePaneProjection ProjectMissing(
        FolderTreePaneProjectionInput pane,
        IEnumerable<AudioStorageRoot> roots,
        ILookup<string, AudioFileLocationObservation> files,
        IReadOnlyDictionary<int, CatalogDiscProjection> catalog)
    {
        var rows = new List<FolderTreeRowViewModel>();
        var unavailableFiles = 0;
        foreach (var root in roots)
        {
            var unavailable = FindUnavailableRootIssue(root, pane.Issues.GetValueOrDefault(root.Key) ?? []) is not null;
            foreach (var file in files[root.Key])
            {
                var confirmedMissing = file.Status == AudioLocationStatus.Missing
                    || file.DiscLocation.Status == AudioLocationStatus.Missing;
                if (!confirmedMissing && !(unavailable && IsKnownFile(file)))
                {
                    continue;
                }

                if (!confirmedMissing)
                {
                    unavailableFiles++;
                }

                // Keep the stored observation for recovery and for the confirmed-missing Forget command.
                rows.Add(BuildFileRow(root, file, catalog, pane.IsCombined) with
                {
                    Status = confirmedMissing ? StatusText(AudioLocationStatus.Missing) : "missing (root unavailable)",
                    LocationStatus = confirmedMissing ? AudioLocationStatus.Missing : AudioLocationStatus.UnavailableRoot
                });
            }
        }

        var status = CountText(rows.Count, "missing audio file", "missing audio files");
        return new(rows, unavailableFiles == 0 ? status : $"{status} ({unavailableFiles} from unavailable storage)");
    }

    private static AudioLocationScanIssue? FindUnavailableRootIssue(
        AudioStorageRoot root,
        IReadOnlyCollection<AudioLocationScanIssue> issues) =>
        issues.FirstOrDefault(issue => issue.Status == AudioLocationStatus.UnavailableRoot)
        ?? (root.IsUnavailable
            ? new AudioLocationScanIssue("unavailable-root", root.RootPath, AudioLocationStatus.UnavailableRoot,
                "The configured audio storage root is unavailable.")
            : null);

    // Turns unprocessed NEW intake paths into a separate pane with no assumed catalog association.
    private static FolderTreePaneProjection ProjectIntake(AudioIntakeState intake)
    {
        if (intake.Status != AudioIntakeStatus.Available)
        {
            var status = intake.Status switch
            {
                AudioIntakeStatus.Disabled => "The NEW storage tier is disabled.",
                AudioIntakeStatus.Unavailable => $"The NEW intake folder is unavailable: {intake.RootPath}",
                _ => "Waiting for the NEW intake scan."
            };
            return new([], status);
        }

        var rows = intake.RelativeFilePaths.Select(relativePath =>
        {
            var fullPath = Path.Combine(intake.RootPath!, relativePath);
            var folder = Path.GetDirectoryName(relativePath);
            return new FolderTreeRowViewModel(
                null, 0, null, string.Empty, string.Empty, "NEW",
                Path.GetDirectoryName(fullPath)!, Path.GetFileName(relativePath), "unprocessed", null,
                "Awaiting processing", string.IsNullOrEmpty(folder) ? "-incoming-" : folder)
            {
                IntakeFilePath = fullPath
            };
        }).ToArray();
        return new(rows, CountText(rows.Length, "unprocessed FLAC", "unprocessed FLACs"));
    }

    private FolderTreeRowViewModel BuildFileRow(
        AudioStorageRoot root,
        AudioFileLocationObservation location,
        IReadOnlyDictionary<int, CatalogDiscProjection> catalogByDiscId,
        bool includeStorageRole)
    {
        catalogByDiscId.TryGetValue(location.DiscLocation.CatalogDiscId ?? 0, out var catalog);
        var discIndex = catalog?.DiscIndex ?? location.DiscLocation.ObservedDiscIndex;
        var discTitle = catalog?.DiscTitle ?? "Unmatched disc";
        return new FolderTreeRowViewModel(
            catalog?.DiscId ?? location.DiscLocation.CatalogDiscId,
            discIndex,
            location.PhysicalTrackIndex,
            discTitle,
            catalog?.Summary ?? string.Empty,
            root.DisplayName,
            Path.Combine(root.RootPath, location.DiscLocation.RelativeFolderPath),
            location.RelativeFilePath,
            StatusText(location.Status),
            location,
            catalog?.Category ?? BuildDiscCategory(discIndex, discTitle),
            BuildFolderCategory(root, location.DiscLocation.RelativeFolderPath, includeStorageRole),
            location.DiscLocation.NamingFormat,
            location.DiscLocation.Status,
            location.DiscLocation);
    }

    // Retains observed folder context even when there are no physical file rows to show under it.
    private IEnumerable<FolderTreeRowViewModel> BuildDiscOnlyRows(
        IEnumerable<AudioDiscLocationObservation> folders,
        AudioStorageRoot root,
        IReadOnlySet<string> folderPathsWithFiles,
        IReadOnlyDictionary<int, CatalogDiscProjection> catalogByDiscId,
        bool includeStorageRole)
    {
        foreach (var discLocation in folders.Where(location => IsActiveStatus(location.Status)))
        {
            if (folderPathsWithFiles.Contains(discLocation.RelativeFolderPath))
            {
                continue;
            }

            catalogByDiscId.TryGetValue(discLocation.CatalogDiscId ?? 0, out var catalog);
            var discIndex = catalog?.DiscIndex ?? discLocation.ObservedDiscIndex;
            var discTitle = catalog?.DiscTitle ?? "Unmatched disc";
            yield return new FolderTreeRowViewModel(
                catalog?.DiscId ?? discLocation.CatalogDiscId,
                discIndex,
                null,
                discTitle,
                catalog?.Summary ?? string.Empty,
                root.DisplayName,
                Path.Combine(root.RootPath, discLocation.RelativeFolderPath),
                "(no FLAC files)",
                StatusText(discLocation.Status),
                null,
                catalog?.Category ?? BuildDiscCategory(discIndex, discTitle),
                BuildFolderCategory(root, discLocation.RelativeFolderPath, includeStorageRole),
                discLocation.NamingFormat,
                discLocation.Status,
                discLocation);
        }
    }

    private FolderTreeRowViewModel BuildIssueRow(
        AudioStorageRoot root,
        AudioLocationScanIssue issue,
        bool includeStorageRole) =>
        new(
            null,
            0,
            null,
            "Scan issue",
            issue.Message,
            root.DisplayName,
            issue.Path,
            issue.Message,
            StatusText(issue.Status),
            null,
            "Scan issues",
            BuildFolderCategory(
                root,
                RelativePathForDisplay(root.RootPath, issue.Path),
                includeStorageRole),
            LocationStatus: issue.Status);

    private CatalogDiscProjection BuildCatalogDisc(IReadOnlyCollection<AudioCatalogTrack> tracks)
    {
        var representative = tracks.OrderBy(track => track.TrackIndex).First();
        var genreTracks = tracks.Where(IsCatalogTrackInScope).ToArray();
        var summary = (genreTracks.Length > 0 ? genreTracks : tracks)
            .Select(track => LibraryIndexGroupingProjector.Build(
                track.DiscIndex,
                track.DiscTitle,
                track.Composer,
                track.PerformedBy,
                genre?.DisplayName).Subcategory)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase);
        return new CatalogDiscProjection(
            representative.DiscId,
            representative.DiscIndex,
            representative.DiscTitle,
            BuildDiscCategory(representative.DiscIndex, representative.DiscTitle),
            string.Join("; ", summary));
    }

    private string BuildDiscCategory(int discIndex, string discTitle) =>
        LibraryIndexGroupingProjector.Build(
            discIndex,
            discTitle,
            composer: null,
            performedBy: null,
            genre?.DisplayName).Category;

    private string BuildFolderCategory(
        AudioStorageRoot root,
        string relativeFolderPath,
        bool includeStorageRole = false)
    {
        var category = genre is null
            ? Path.Combine(Path.GetFileName(Path.TrimEndingDirectorySeparator(root.RootPath)), relativeFolderPath)
            : relativeFolderPath;
        return includeStorageRole
            ? Path.Combine(root.DisplayName, category)
            : category;
    }

    // Preorders the source file rows so WPF displays numeric disc and folder group headings in the same order.
    internal static IReadOnlyCollection<FolderTreeRowViewModel> PrepareRows(
        IEnumerable<FolderTreeRowViewModel> rows,
        string activeSortColumnName,
        ListSortDirection activeSortDirection)
    {
        IOrderedEnumerable<FolderTreeRowViewModel> orderedRows = rows
            .OrderBy(row => row.DiscIndex)
            .ThenBy(row => row.FolderCategory, StringComparer.OrdinalIgnoreCase);
        orderedRows = activeSortColumnName switch
        {
            nameof(FolderTreeRowViewModel.Status) when activeSortDirection == ListSortDirection.Descending =>
                orderedRows.ThenByDescending(row => row.Status, StringComparer.OrdinalIgnoreCase),
            nameof(FolderTreeRowViewModel.Status) =>
                orderedRows.ThenBy(row => row.Status, StringComparer.OrdinalIgnoreCase),
            nameof(FolderTreeRowViewModel.FilePath) when activeSortDirection == ListSortDirection.Descending =>
                orderedRows.ThenByDescending(row => row.FilePath, StringComparer.OrdinalIgnoreCase),
            nameof(FolderTreeRowViewModel.FilePath) =>
                orderedRows.ThenBy(row => row.FilePath, StringComparer.OrdinalIgnoreCase),
            nameof(FolderTreeRowViewModel.PhysicalTrackIndex) when activeSortDirection == ListSortDirection.Descending =>
                orderedRows.ThenByDescending(row => row.PhysicalTrackIndex),
            _ => orderedRows.ThenBy(row => row.PhysicalTrackIndex)
        };

        var preparedRows = orderedRows
            .ThenBy(row => row.PhysicalTrackIndex)
            .ThenBy(row => row.FilePath, StringComparer.OrdinalIgnoreCase)
            .Select(row => row with { HasTrailingViewportReserve = false })
            .ToArray();
        if (preparedRows.Length > 0)
        {
            preparedRows[^1] = preparedRows[^1] with { HasTrailingViewportReserve = true };
        }

        return preparedRows;
    }

    private static string RelativePathForDisplay(string rootPath, string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return "unknown";
        }

        var relativePath = Path.GetRelativePath(rootPath, path);
        return relativePath.StartsWith("..", StringComparison.Ordinal)
            ? path
            : relativePath;
    }

    private bool IsCatalogTrackInScope(AudioCatalogTrack track) =>
        genre is null || string.Equals(track.Genre, genre.DisplayName, StringComparison.OrdinalIgnoreCase);

    private static string StatusText(AudioLocationStatus status) => status switch
    {
        AudioLocationStatus.UnavailableRoot => "unavailable root",
        _ => status.ToString().ToLowerInvariant()
    };

    private static bool IsActiveStatus(AudioLocationStatus status) =>
        status is AudioLocationStatus.Known;

    private static bool IsKnownFile(AudioFileLocationObservation file) =>
        IsActiveStatus(file.Status) && IsActiveStatus(file.DiscLocation.Status);

    private static bool IsUnresolvedStatus(AudioLocationStatus status) =>
        status is AudioLocationStatus.Unverified
            or AudioLocationStatus.Stale
            or AudioLocationStatus.Missing;

    private static string CountText(int count, string singular, string plural) =>
        $"{count} {(count == 1 ? singular : plural)}";

    // Keeps the catalog identity and group labels reused across physical observations for one disc.
    private sealed record CatalogDiscProjection(
        int DiscId,
        int DiscIndex,
        string DiscTitle,
        string Category,
        string Summary);

}
