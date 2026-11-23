using System.ComponentModel;
using System.IO;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Services;

namespace Cadenza.Presentation.ViewModels;

internal sealed record FolderTreePaneProjectionInput(
    string Key,
    bool IsCombined,
    bool IsUnknown,
    IReadOnlyCollection<string> RootKeys,
    string SortColumn,
    ListSortDirection SortDirection,
    IReadOnlyDictionary<string, IReadOnlyCollection<AudioLocationScanIssue>> Issues);

internal sealed record FolderTreePaneProjection(
    IReadOnlyCollection<FolderTreeRowViewModel> Rows,
    string StatusText,
    string? SortColumn = null,
    ListSortDirection SortDirection = ListSortDirection.Ascending);

internal sealed class FolderTreeProjector(AudioGenreStorageScope? genre)
{
    public IReadOnlyDictionary<string, FolderTreePaneProjection> Project(
        AudioLocationSnapshotState state,
        LibraryDataScopeMembership membership,
        IReadOnlySet<string> rootKeys,
        IReadOnlyCollection<FolderTreePaneProjectionInput> panes)
    {
        var catalogDiscIdsInGenre = state.CatalogTracks.Where(IsCatalogTrackInScope)
            .Select(track => track.DiscId).ToHashSet();
        var physicalDiscIds = state.DiscLocations.Where(location => rootKeys.Contains(location.RootKey))
            .Select(location => location.CatalogDiscId).OfType<int>().ToHashSet();
        var allCatalogDiscs = state.CatalogTracks
            .Where(track => catalogDiscIdsInGenre.Contains(track.DiscId) || physicalDiscIds.Contains(track.DiscId))
            .GroupBy(track => track.DiscId)
            .Select(group => BuildCatalogDisc(group.ToArray()))
            .ToDictionary(disc => disc.DiscId);
        var activeFileLocations = state.AudioFileLocations
            .Where(location => rootKeys.Contains(location.DiscLocation.RootKey))
            .Where(location => IsActiveStatus(location.DiscLocation.Status))
            .Where(location => IsActiveStatus(location.Status))
            .Where(membership.IncludesLocationEvidence)
            .ToArray();
        var discPathsWithActiveFiles = activeFileLocations
            .Select(location => DiscPathKey(
                location.DiscLocation.RootKey,
                location.DiscLocation.RelativeFolderPath))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var projections = new Dictionary<string, FolderTreePaneProjection>(StringComparer.OrdinalIgnoreCase);

        foreach (var pane in panes.Where(pane => !pane.IsUnknown))
        {
            var isCombinedPane = pane.IsCombined;
            var paneRootKeys = pane.RootKeys.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var paneRoots = state.Roots
                .Where(root => paneRootKeys.Contains(root.Key))
                .ToArray();
            if ((membership.Scope == LibraryDataScope.All && !isCombinedPane)
                || (membership.Scope != LibraryDataScope.All && isCombinedPane)
                || (!isCombinedPane
                    && membership.SelectedRootRole is AudioStorageRootRole selectedRootRole
                    && !paneRoots.Any(root => root.Role == selectedRootRole)))
            {
                projections[pane.Key] = new FolderTreePaneProjection(
                    [],
                    "This storage pane is outside the selected library data set.");
                continue;
            }

            var rows = paneRoots
                .SelectMany(root => activeFileLocations
                    .Where(location => string.Equals(
                        location.DiscLocation.RootKey,
                        root.Key,
                        StringComparison.OrdinalIgnoreCase))
                    .Select(location => BuildFileRow(
                        root,
                        location,
                        allCatalogDiscs,
                        includeStorageRole: isCombinedPane))
                    .Concat(BuildDiscOnlyRows(
                        state,
                        root,
                        membership,
                        discPathsWithActiveFiles,
                        allCatalogDiscs,
                        includeStorageRole: isCombinedPane)))
                .Concat(paneRoots.SelectMany(root =>
                    (pane.Issues.GetValueOrDefault(root.Key) ?? []).Select(issue =>
                        BuildIssueRow(root, issue, includeStorageRole: isCombinedPane))))
                .ToArray();
            var unavailableRootCount = paneRoots.Count(root => root.IsUnavailable);
            var status = unavailableRootCount > 0
                ? $"{unavailableRootCount} unavailable root(s) — showing {rows.Length} last-known rows"
                : $"{rows.Length} last-known SQL rows — refresh explicitly to verify";
            projections[pane.Key] = new FolderTreePaneProjection(rows, status);
        }

        if (membership.Scope != LibraryDataScope.New)
        {
            projections["Unknown"] = new FolderTreePaneProjection(
                [],
                "Unknown locations are available in the NEW data set.");
            return PrepareProjections(projections, panes);
        }

        var activeDiscIds = state.DiscLocations
            .Where(location => rootKeys.Contains(location.RootKey))
            .Where(location => IsActiveStatus(location.Status))
            .Where(membership.IncludesLocationEvidence)
            .Where(location => location.CatalogDiscId.HasValue)
            .Select(location => location.CatalogDiscId!.Value)
            .ToHashSet();
        var unknownCatalogRows = allCatalogDiscs.Values
            .Where(disc => catalogDiscIdsInGenre.Contains(disc.DiscId) && membership.IncludesCatalogDisc(disc.DiscId))
            .Where(disc => !activeDiscIds.Contains(disc.DiscId))
            .OrderBy(disc => disc.DiscIndex)
            .Select(BuildUnknownRow)
            .ToArray();
        var rootsByKey = state.Roots
            .Where(root => rootKeys.Contains(root.Key))
            .ToDictionary(root => root.Key, StringComparer.OrdinalIgnoreCase);
        var unresolvedFiles = state.AudioFileLocations
            .Where(location => rootKeys.Contains(location.DiscLocation.RootKey))
            .Where(location => IsUnresolvedStatus(location.DiscLocation.Status)
                || IsUnresolvedStatus(location.Status))
            .Where(membership.IncludesLocationEvidence)
            .ToArray();
        var discPathsWithUnresolvedFiles = unresolvedFiles
            .Select(location => DiscPathKey(
                location.DiscLocation.RootKey,
                location.DiscLocation.RelativeFolderPath))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var unresolvedRows = unresolvedFiles
            .Where(location => rootsByKey.ContainsKey(location.DiscLocation.RootKey))
            .Select(location => BuildUnresolvedFileRow(
                rootsByKey[location.DiscLocation.RootKey],
                location,
                allCatalogDiscs))
            .Concat(state.DiscLocations
                .Where(location => rootKeys.Contains(location.RootKey))
                .Where(location => IsUnresolvedStatus(location.Status))
                .Where(membership.IncludesLocationEvidence)
                .Where(location => !discPathsWithUnresolvedFiles.Contains(
                    DiscPathKey(location.RootKey, location.RelativeFolderPath)))
                .Where(location => rootsByKey.ContainsKey(location.RootKey))
                .Select(location => BuildUnresolvedDiscRow(
                    rootsByKey[location.RootKey],
                    location,
                    allCatalogDiscs)))
            .ToArray();
        projections["Unknown"] = new FolderTreePaneProjection(
            unknownCatalogRows.Concat(unresolvedRows).ToArray(),
            $"{CountText(unknownCatalogRows.Length, "catalog disc", "catalog discs")} without active filepath inventory; "
            + $"{unresolvedRows.Length} unresolved SQL rows");
        return PrepareProjections(projections, panes);
    }

    private static IReadOnlyDictionary<string, FolderTreePaneProjection> PrepareProjections(
        IReadOnlyDictionary<string, FolderTreePaneProjection> projections,
        IEnumerable<FolderTreePaneProjectionInput> panes) =>
        panes.ToDictionary(
            pane => pane.Key,
            pane => projections[pane.Key] with
            {
                Rows = PrepareRows(projections[pane.Key].Rows, pane.SortColumn, pane.SortDirection),
                SortColumn = pane.SortColumn,
                SortDirection = pane.SortDirection
            },
            StringComparer.OrdinalIgnoreCase);

    private static FolderTreeRowViewModel BuildUnknownRow(CatalogDiscProjection disc) =>
        new(
            disc.DiscId,
            disc.DiscIndex,
            null,
            disc.DiscTitle,
            disc.Summary,
            string.Empty,
            string.Empty,
            "No scanned folder",
            string.Empty,
            null,
            disc.Category,
            disc.Summary);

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

    private IEnumerable<FolderTreeRowViewModel> BuildDiscOnlyRows(
        AudioLocationSnapshotState state,
        AudioStorageRoot root,
        LibraryDataScopeMembership membership,
        IReadOnlySet<string> discPathsWithFiles,
        IReadOnlyDictionary<int, CatalogDiscProjection> catalogByDiscId,
        bool includeStorageRole)
    {
        foreach (var discLocation in state.DiscLocations.Where(location => string.Equals(
                     location.RootKey,
                     root.Key,
                     StringComparison.OrdinalIgnoreCase)
                 && IsActiveStatus(location.Status)
                 && membership.IncludesLocationEvidence(location)))
        {
            if (discPathsWithFiles.Contains(DiscPathKey(root.Key, discLocation.RelativeFolderPath)))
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

    private FolderTreeRowViewModel BuildUnresolvedFileRow(
        AudioStorageRoot root,
        AudioFileLocationObservation location,
        IReadOnlyDictionary<int, CatalogDiscProjection> catalogByDiscId)
    {
        catalogByDiscId.TryGetValue(location.DiscLocation.CatalogDiscId ?? 0, out var catalog);
        var discIndex = catalog?.DiscIndex ?? location.DiscLocation.ObservedDiscIndex;
        var discTitle = catalog?.DiscTitle ?? "Unmatched disc";
        var effectiveStatus = IsUnresolvedStatus(location.DiscLocation.Status)
            ? location.DiscLocation.Status
            : location.Status;
        return new FolderTreeRowViewModel(
            catalog?.DiscId ?? location.DiscLocation.CatalogDiscId,
            discIndex,
            location.PhysicalTrackIndex,
            discTitle,
            catalog?.Summary ?? string.Empty,
            root.DisplayName,
            Path.Combine(root.RootPath, location.DiscLocation.RelativeFolderPath),
            location.RelativeFilePath,
            StatusText(effectiveStatus),
            location,
            "Unresolved locations",
            $"{root.DisplayName}: {BuildFolderCategory(root, location.DiscLocation.RelativeFolderPath)}",
            location.DiscLocation.NamingFormat,
            effectiveStatus,
            location.DiscLocation);
    }

    private FolderTreeRowViewModel BuildUnresolvedDiscRow(
        AudioStorageRoot root,
        AudioDiscLocationObservation location,
        IReadOnlyDictionary<int, CatalogDiscProjection> catalogByDiscId)
    {
        catalogByDiscId.TryGetValue(location.CatalogDiscId ?? 0, out var catalog);
        var discIndex = catalog?.DiscIndex ?? location.ObservedDiscIndex;
        var discTitle = catalog?.DiscTitle ?? "Unmatched disc";
        return new FolderTreeRowViewModel(
            catalog?.DiscId ?? location.CatalogDiscId,
            discIndex,
            null,
            discTitle,
            catalog?.Summary ?? string.Empty,
            root.DisplayName,
            Path.Combine(root.RootPath, location.RelativeFolderPath),
            "(no observed audio files)",
            StatusText(location.Status),
            null,
            "Unresolved locations",
            $"{root.DisplayName}: {BuildFolderCategory(root, location.RelativeFolderPath)}",
            location.NamingFormat,
            location.Status,
            location);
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

    private static string DiscPathKey(string rootKey, string relativeFolderPath) =>
        $"{rootKey}\0{relativeFolderPath}";

    private bool IsCatalogTrackInScope(AudioCatalogTrack track) =>
        genre is null || string.Equals(track.Genre, genre.DisplayName, StringComparison.OrdinalIgnoreCase);

    private static string StatusText(AudioLocationStatus status) => status switch
    {
        AudioLocationStatus.UnavailableRoot => "unavailable root",
        _ => status.ToString().ToLowerInvariant()
    };

    private static bool IsActiveStatus(AudioLocationStatus status) =>
        status is AudioLocationStatus.Known;

    private static bool IsUnresolvedStatus(AudioLocationStatus status) =>
        status is AudioLocationStatus.Unverified
            or AudioLocationStatus.Stale
            or AudioLocationStatus.Missing;

    private static string CountText(int count, string singular, string plural) =>
        $"{count} {(count == 1 ? singular : plural)}";

    private sealed record CatalogDiscProjection(
        int DiscId,
        int DiscIndex,
        string DiscTitle,
        string Category,
        string Summary);

}
