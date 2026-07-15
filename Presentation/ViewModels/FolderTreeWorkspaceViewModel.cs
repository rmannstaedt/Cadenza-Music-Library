using System.Collections.ObjectModel;
using System.IO;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Application.Models;
using MusicLibrary.Application.Services;
using MusicLibrary.Presentation.Services;

namespace MusicLibrary.Presentation.ViewModels;

public sealed class FolderTreeWorkspaceViewModel : ObservableObject
{
    private const string CatalogGenre = "Neoclassical";
    private readonly AudioLocationPresentationService locations;
    private readonly IAudioFolderTransformationPlanningService? transformationPlanningService;
    private readonly IAudioFolderTransformationExecutionService? transformationExecutionService;
    private readonly IFolderTransformationConfirmationPrompt? transformationConfirmationPrompt;
    private readonly IUserSettingsStore userSettingsStore;
    private readonly List<FolderTreePaneViewModel> canonicalPanes = [];
    private readonly object preparationLock = new();
    private readonly SynchronizationContext? uiSynchronizationContext;
    private FolderTreePaneViewModel? selectedPane;
    private Task? preparationTask;
    private bool isPreparing;
    private bool isPrepared;
    private string preparationStatus = "Building Folder Tree…";
    private int projectionGeneration;

    public FolderTreeWorkspaceViewModel(
        AudioLocationPresentationService locations,
        IUserSettingsStore userSettingsStore,
        IAudioFolderTransformationPlanningService? transformationPlanningService = null,
        IAudioFolderTransformationExecutionService? transformationExecutionService = null,
        IFolderTransformationConfirmationPrompt? transformationConfirmationPrompt = null)
    {
        this.locations = locations;
        this.userSettingsStore = userSettingsStore;
        this.transformationPlanningService = transformationPlanningService;
        this.transformationExecutionService = transformationExecutionService;
        this.transformationConfirmationPrompt = transformationConfirmationPrompt;
        uiSynchronizationContext = SynchronizationContext.Current;
        DockedPanes = [];
        locations.LocationsChanged += HandleLocationsChanged;
    }

    public event EventHandler<FolderTreePaneViewModel>? DetachRequested;
    public event EventHandler<FolderTreePaneViewModel>? ReattachRequested;
    public event EventHandler<AudioFolderTransformationPreviewRequestedEventArgs>? TransformationPreviewRequested;

    public ObservableCollection<FolderTreePaneViewModel> DockedPanes { get; }
    public IReadOnlyCollection<FolderTreePaneViewModel> AllPanes => canonicalPanes;

    public FolderTreePaneViewModel? SelectedPane
    {
        get => selectedPane;
        set
        {
            if (SetProperty(ref selectedPane, value) && value is not null)
            {
                SaveSelectedPane();
            }
        }
    }

    public bool IsPreparing
    {
        get => isPreparing;
        private set => SetProperty(ref isPreparing, value);
    }

    public bool IsPrepared
    {
        get => isPrepared;
        private set => SetProperty(ref isPrepared, value);
    }

    public string PreparationStatus
    {
        get => preparationStatus;
        private set => SetProperty(ref preparationStatus, value);
    }

    public Task EnsurePreparedAsync()
    {
        lock (preparationLock)
        {
            if (preparationTask is { IsFaulted: true } or { IsCanceled: true })
            {
                preparationTask = null;
            }

            return preparationTask ??= PrepareCoreAsync();
        }
    }

    public Task ReloadRowsAsync() => IsPrepared
        ? ReloadRowsCoreAsync()
        : EnsurePreparedAsync();

    private async Task PrepareCoreAsync()
    {
        IsPreparing = true;
        PreparationStatus = "Loading filepath data…";

        try
        {
            await locations.LoadSnapshotAsync();
            EnsurePanes(locations.Current);
            PreparationStatus = "Building Folder Tree…";
            await ReloadRowsCoreAsync();
            IsPrepared = true;
            PreparationStatus = "Folder Tree ready";
        }
        catch
        {
            lock (preparationLock)
            {
                preparationTask = null;
            }

            throw;
        }
        finally
        {
            IsPreparing = false;
        }
    }

    private async Task ReloadRowsCoreAsync()
    {
        var state = locations.Current;
        EnsurePanes(state);
        var generation = Interlocked.Increment(ref projectionGeneration);
        var issuesByPaneKey = canonicalPanes.ToDictionary(
            pane => pane.Key,
            pane => (IReadOnlyCollection<AudioLocationScanIssue>)pane.LastScanIssues.ToArray(),
            StringComparer.OrdinalIgnoreCase);
        var projections = uiSynchronizationContext is null
            ? BuildProjections(state, issuesByPaneKey)
            : await Task.Run(() => BuildProjections(state, issuesByPaneKey));

        if (generation != Volatile.Read(ref projectionGeneration))
        {
            return;
        }

        foreach (var pane in canonicalPanes)
        {
            var projection = projections[pane.Key];
            pane.SetRows(projection.Rows);
            pane.StatusText = projection.StatusText;
        }
    }

    public void Detach(FolderTreePaneViewModel pane)
    {
        if (pane.IsDetached || !DockedPanes.Contains(pane))
        {
            return;
        }

        if (ReferenceEquals(SelectedPane, pane))
        {
            SelectedPane = DockedPanes.FirstOrDefault(candidate => candidate != pane);
        }

        if (!DockedPanes.Remove(pane))
        {
            return;
        }

        pane.IsDetached = true;
    }

    public void Reattach(FolderTreePaneViewModel pane)
    {
        if (!pane.IsDetached)
        {
            return;
        }

        pane.IsDetached = false;
        var targetIndex = canonicalPanes.TakeWhile(candidate => candidate != pane)
            .Count(candidate => !candidate.IsDetached);
        DockedPanes.Insert(targetIndex, pane);
        SelectedPane = pane;
    }

    private async Task RefreshAsync(FolderTreePaneViewModel pane, bool selectedOnly)
    {
        var cancellationToken = pane.BeginRefresh();

        try
        {
            var state = locations.Current;
            var selectedDiscIds = selectedOnly
                ? pane.SelectedRows
                    .Where(row => row.DiscId.HasValue)
                    .Select(row => row.DiscId!.Value)
                    .ToHashSet()
                : null;
            var discs = state.CatalogTracks
                .Where(IsCatalogTrackInScope)
                .Where(track => selectedDiscIds is null || selectedDiscIds.Contains(track.DiscId))
                .DistinctBy(track => track.DiscId)
                .Select(track => new AudioCatalogDiscIdentity(track.DiscId, track.DiscIndex))
                .ToArray();
            var rootKeys = pane.RootKey is null ? null : new[] { pane.RootKey };
            var scope = pane.RootKey is not null && !selectedOnly
                ? AudioLocationScanScope.Root
                : AudioLocationScanScope.Selected;
            var progress = new Progress<AudioLocationScanProgress>(value =>
            {
                pane.StatusText = $"Scanning… {value.DiscLocationsFound} folders, {value.AudioFilesFound} audio files";
            });
            var outcome = await locations.RefreshAsync(
                discs,
                rootKeys,
                scope,
                progress,
                cancellationToken);
            foreach (var result in outcome.Results)
            {
                var resultPane = canonicalPanes.Single(candidate => string.Equals(
                    candidate.RootKey,
                    result.RootKey,
                    StringComparison.OrdinalIgnoreCase));
                resultPane.SetLastScanIssues(result.Issues);
            }

            if (pane.IsUnknown)
            {
                // Unknown is a catalog projection, not another storage root. Root-specific
                // failures remain visible on the root pane that the user can act upon.
                pane.SetLastScanIssues([]);
            }

            await ReloadRowsCoreAsync();
            pane.StatusText = BuildRefreshCompletedStatus(pane, outcome);
        }
        catch (OperationCanceledException)
        {
            pane.StatusText = "Refresh cancelled; committed results remain visible";
        }
        catch (Exception exception)
        {
            pane.StatusText = $"Refresh failed: {exception.Message}";
        }
        finally
        {
            pane.EndRefresh();
        }
    }

    private void EnsurePanes(AudioLocationSnapshotState state)
    {
        if (canonicalPanes.Count > 0)
        {
            return;
        }

        var panes = state.Roots
            .OrderBy(root => RootOrder(root.Key))
            .Select(root => new FolderTreePaneViewModel(
                root.Key,
                root.DisplayName,
                root.RootPath,
                root.Key,
                RefreshAsync,
                RequestDetach,
                RequestReattach,
                SaveColumnWidth,
                BuildScopeText(root),
                PreviewTransformationAsync))
            .ToList();
        panes.Add(new FolderTreePaneViewModel(
            "Unknown",
            "Unknown",
            "Catalog discs without scanned filepath inventory",
            null,
            RefreshAsync,
            RequestDetach,
            RequestReattach,
            SaveColumnWidth,
            $"Root: unknown    Category: {CatalogGenre.ToUpperInvariant()}",
            PreviewTransformationAsync));
        canonicalPanes.AddRange(panes);

        foreach (var pane in panes)
        {
            DockedPanes.Add(pane);
        }

        LoadStoredState();
        SelectedPane = FindStoredSelectedPane() ?? DockedPanes.FirstOrDefault();
    }

    private static IReadOnlyDictionary<string, PaneProjection> BuildProjections(
        AudioLocationSnapshotState state,
        IReadOnlyDictionary<string, IReadOnlyCollection<AudioLocationScanIssue>> issuesByPaneKey)
    {
        var catalogDiscs = state.CatalogTracks
            .Where(IsCatalogTrackInScope)
            .GroupBy(track => track.DiscId)
            .Select(group => BuildCatalogDisc(group.ToArray()))
            .ToDictionary(disc => disc.DiscId);
        var discPathsWithFiles = state.AudioFileLocations
            .Select(location => DiscPathKey(
                location.DiscLocation.RootKey,
                location.DiscLocation.RelativeFolderPath))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var projections = new Dictionary<string, PaneProjection>(StringComparer.OrdinalIgnoreCase);

        foreach (var root in state.Roots)
        {
            var rows = state.AudioFileLocations
                .Where(location => string.Equals(
                    location.DiscLocation.RootKey,
                    root.Key,
                    StringComparison.OrdinalIgnoreCase))
                .Select(location => BuildFileRow(root, location, catalogDiscs))
                .Concat(BuildDiscOnlyRows(state, root, discPathsWithFiles, catalogDiscs))
                .Concat(issuesByPaneKey.GetValueOrDefault(root.Key, [])
                    .Select(issue => BuildIssueRow(root, issue)))
                .ToArray();
            var status = root.IsUnavailable
                ? $"Unavailable root — showing {rows.Length} last-known rows"
                : $"{rows.Length} last-known SQL rows — refresh explicitly to verify";
            projections[root.Key] = new PaneProjection(rows, status);
        }

        var retainedDiscIds = state.DiscLocations
            .Where(location => location.CatalogDiscId.HasValue)
            .Select(location => location.CatalogDiscId!.Value)
            .ToHashSet();
        var unknownCatalogRows = catalogDiscs.Values
            .Where(disc => !retainedDiscIds.Contains(disc.DiscId))
            .OrderBy(disc => disc.DiscIndex)
            .Select(BuildUnknownRow)
            .ToArray();
        projections["Unknown"] = new PaneProjection(
            unknownCatalogRows,
            $"{unknownCatalogRows.Length} catalog discs without scanned filepath inventory");
        return projections;
    }

    private static FolderTreeRowViewModel BuildUnknownRow(CatalogDiscProjection disc) =>
        new(
            disc.DiscId,
            disc.DiscIndex,
            null,
            disc.DiscTitle,
            disc.Summary,
            "Unknown",
            "unknown",
            "unknown",
            "unknown",
            null,
            disc.Category,
            "unknown");

    private static FolderTreeRowViewModel BuildFileRow(
        AudioStorageRoot root,
        AudioFileLocationObservation location,
        IReadOnlyDictionary<int, CatalogDiscProjection> catalogByDiscId)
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
            location.DiscLocation.RelativeFolderPath,
            location.DiscLocation.NamingFormat,
            location.DiscLocation.Status);
    }

    private static IEnumerable<FolderTreeRowViewModel> BuildDiscOnlyRows(
        AudioLocationSnapshotState state,
        AudioStorageRoot root,
        IReadOnlySet<string> discPathsWithFiles,
        IReadOnlyDictionary<int, CatalogDiscProjection> catalogByDiscId)
    {
        foreach (var discLocation in state.DiscLocations.Where(location => string.Equals(
                     location.RootKey,
                     root.Key,
                     StringComparison.OrdinalIgnoreCase)))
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
                discLocation.RelativeFolderPath,
                discLocation.NamingFormat,
                discLocation.Status);
        }
    }

    private static FolderTreeRowViewModel BuildIssueRow(
        AudioStorageRoot root,
        AudioLocationScanIssue issue) =>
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
            RelativePathForDisplay(root.RootPath, issue.Path));

    private static CatalogDiscProjection BuildCatalogDisc(IReadOnlyCollection<AudioCatalogTrack> tracks)
    {
        var representative = tracks.OrderBy(track => track.TrackIndex).First();
        var summary = tracks
            .Select(track => LibraryIndexGroupingProjector.Build(
                track.DiscIndex,
                track.DiscTitle,
                track.Composer,
                track.PerformedBy,
                CatalogGenre).Subcategory)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase);
        return new CatalogDiscProjection(
            representative.DiscId,
            representative.DiscIndex,
            representative.DiscTitle,
            BuildDiscCategory(representative.DiscIndex, representative.DiscTitle),
            string.Join("; ", summary));
    }

    private static string BuildDiscCategory(int discIndex, string discTitle) =>
        LibraryIndexGroupingProjector.Build(
            discIndex,
            discTitle,
            composer: null,
            performedBy: null,
            CatalogGenre).Category;

    private static string BuildScopeText(AudioStorageRoot root)
    {
        var categoryPath = Path.TrimEndingDirectorySeparator(root.RootPath);
        var rootPath = Path.GetDirectoryName(categoryPath) ?? categoryPath;
        var category = Path.GetFileName(categoryPath);
        return $"Root: {rootPath}    Category: {category}";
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

    private static string BuildRefreshCompletedStatus(
        FolderTreePaneViewModel pane,
        AudioLocationRefreshOutcome outcome)
    {
        var status = pane.IsUnknown
            ? pane.Rows.Count == 1
                ? "1 catalog disc remains unknown"
                : $"{pane.Rows.Count} catalog discs remain unknown"
            : $"Refresh complete: {outcome.AudioFilesFound} audio files";
        if (outcome.IssueCount == 0)
        {
            return status;
        }

        var issueText = outcome.IssueCount == 1 ? "1 issue" : $"{outcome.IssueCount} issues";
        return pane.IsUnknown
            ? $"{status}; {issueText} in root tabs"
            : $"{status}; {issueText}";
    }

    private static bool IsCatalogTrackInScope(AudioCatalogTrack track) =>
        string.Equals(track.Genre, CatalogGenre, StringComparison.OrdinalIgnoreCase);

    private void RequestDetach(FolderTreePaneViewModel pane) =>
        DetachRequested?.Invoke(this, pane);

    private void RequestReattach(FolderTreePaneViewModel pane) =>
        ReattachRequested?.Invoke(this, pane);

    private async Task PreviewTransformationAsync(
        FolderTreePaneViewModel pane,
        AudioFolderTransformationTarget target)
    {
        if (transformationPlanningService is null || pane.RootKey is null)
        {
            pane.StatusText = "Folder transformation preview is unavailable";
            return;
        }

        var selections = pane.SelectedRows
            .Where(row => row.DiscId.HasValue
                && !string.IsNullOrWhiteSpace(row.FolderCategory)
                && !string.Equals(row.FolderCategory, "unknown", StringComparison.OrdinalIgnoreCase))
            .Select(row => new AudioFolderTransformationSelection(
                pane.RootKey,
                row.FolderCategory!))
            .DistinctBy(selection => selection.SourceRelativePath, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (selections.Length == 0)
        {
            pane.StatusText = "Select one or more scanned disc folders first";
            return;
        }

        pane.IsPlanningTransformation = true;
        pane.StatusText = $"Inspecting {selections.Length} selected folder{(selections.Length == 1 ? string.Empty : "s")}…";

        try
        {
            var plan = await transformationPlanningService.CreatePlanAsync(
                locations.Current,
                selections,
                target);
            var preview = CreateTransformationPreview(pane, plan);
            pane.StatusText = $"Preview ready: {plan.AcceptedCount} accepted, {plan.RejectedCount} rejected; no folders changed";
            TransformationPreviewRequested?.Invoke(
                this,
                new AudioFolderTransformationPreviewRequestedEventArgs(preview));
        }
        catch (Exception exception)
        {
            pane.StatusText = $"Could not prepare transformation preview: {exception.Message}";
        }
        finally
        {
            pane.IsPlanningTransformation = false;
        }
    }

    private AudioFolderTransformationPreviewViewModel CreateTransformationPreview(
        FolderTreePaneViewModel pane,
        AudioFolderTransformationPlan plan) =>
        new(
            plan,
            approvedEntryIds => ExecuteTransformationAsync(pane, plan, approvedEntryIds),
            operationId => CreateReversePreviewAsync(pane, operationId));

    private async Task<AudioFolderTransformationExecutionResult?> ExecuteTransformationAsync(
        FolderTreePaneViewModel pane,
        AudioFolderTransformationPlan plan,
        IReadOnlyCollection<string> approvedEntryIds)
    {
        if (transformationExecutionService is null || transformationConfirmationPrompt is null)
        {
            pane.StatusText = "Folder transformation execution is unavailable";
            return null;
        }

        if (!await transformationConfirmationPrompt.ConfirmAsync(plan, approvedEntryIds))
        {
            pane.StatusText = "Folder rename cancelled; no folders changed";
            return null;
        }

        pane.IsPlanningTransformation = true;
        pane.StatusText = $"Revalidating and renaming {approvedEntryIds.Count} checked folder{(approvedEntryIds.Count == 1 ? string.Empty : "s")}…";
        try
        {
            var result = await transformationExecutionService.ExecuteAsync(plan, approvedEntryIds);
            await locations.LoadSnapshotAsync();
            pane.StatusText = result.Summary;
            return result;
        }
        catch (Exception exception)
        {
            pane.StatusText = $"Folder rename stopped: {exception.Message}";
            throw;
        }
        finally
        {
            pane.IsPlanningTransformation = false;
        }
    }

    private async Task<AudioFolderTransformationPreviewViewModel> CreateReversePreviewAsync(
        FolderTreePaneViewModel pane,
        Guid operationId)
    {
        if (transformationExecutionService is null)
        {
            throw new InvalidOperationException("Folder transformation execution is unavailable.");
        }

        pane.IsPlanningTransformation = true;
        pane.StatusText = "Inspecting verified journal state for reverse preview…";
        try
        {
            var reversePlan = await transformationExecutionService.CreateReversePlanAsync(operationId);
            pane.StatusText = $"Reverse preview ready: {reversePlan.AcceptedCount} accepted, {reversePlan.RejectedCount} rejected";
            return CreateTransformationPreview(pane, reversePlan);
        }
        finally
        {
            pane.IsPlanningTransformation = false;
        }
    }

    private async void HandleLocationsChanged(object? sender, EventArgs e)
    {
        if (!IsPrepared || IsPreparing || canonicalPanes.Any(pane => pane.IsRefreshing))
        {
            return;
        }

        try
        {
            await ReloadRowsCoreAsync();
        }
        catch (Exception exception)
        {
            PreparationStatus = $"Could not rebuild Folder Tree: {exception.Message}";
        }
    }

    private static int RootOrder(string key) => key switch
    {
        "NeoclassicalCdRip" => 0,
        "NeoclassicalMusic" => 1,
        "NeoclassicalMusicLessGood" => 2,
        _ => 10
    };

    private void LoadStoredState()
    {
        var state = userSettingsStore.LoadUiState();
        if (state?.FolderTreeColumnWidths is null)
        {
            return;
        }

        foreach (var pane in canonicalPanes)
        {
            if (state.FolderTreeColumnWidths.TryGetValue(pane.Key, out var widths))
            {
                foreach (var width in widths.Where(width => double.IsFinite(width.Value) && width.Value >= 40))
                {
                    pane.ColumnWidths[width.Key] = width.Value;
                }
            }
        }
    }

    private FolderTreePaneViewModel? FindStoredSelectedPane()
    {
        var selectedKey = userSettingsStore.LoadUiState()?.FolderTreeSelectedTabKey;
        return canonicalPanes.FirstOrDefault(pane => string.Equals(
            pane.Key,
            selectedKey,
            StringComparison.OrdinalIgnoreCase));
    }

    private void SaveSelectedPane()
    {
        if (SelectedPane is null)
        {
            return;
        }

        var state = userSettingsStore.LoadUiState() ?? new StoredUiState();
        state.FolderTreeSelectedTabKey = SelectedPane.Key;
        userSettingsStore.SaveUiState(state);
    }

    private void SaveColumnWidth(FolderTreePaneViewModel pane, string columnName, double width)
    {
        var state = userSettingsStore.LoadUiState() ?? new StoredUiState();
        state.FolderTreeColumnWidths ??= new Dictionary<string, Dictionary<string, double>>(
            StringComparer.Ordinal);
        if (!state.FolderTreeColumnWidths.TryGetValue(pane.Key, out var widths))
        {
            widths = new Dictionary<string, double>(StringComparer.Ordinal);
            state.FolderTreeColumnWidths[pane.Key] = widths;
        }

        widths[columnName] = width;
        userSettingsStore.SaveUiState(state);
    }

    private static string StatusText(AudioLocationStatus status) => status switch
    {
        AudioLocationStatus.UnavailableRoot => "unavailable root",
        _ => status.ToString().ToLowerInvariant()
    };

    private sealed record CatalogDiscProjection(
        int DiscId,
        int DiscIndex,
        string DiscTitle,
        string Category,
        string Summary);

    private sealed record PaneProjection(
        IReadOnlyCollection<FolderTreeRowViewModel> Rows,
        string StatusText);
}
