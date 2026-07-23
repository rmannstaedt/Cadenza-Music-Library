using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Threading;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Application.Models;
using MusicLibrary.Application.Services;
using MusicLibrary.Presentation.Services;

namespace MusicLibrary.Presentation.ViewModels;

public sealed class FolderTreeWorkspaceViewModel : ObservableObject
{
    private const int CurrentTabDefaultsVersion = 1;
    public const string AllMusicWorkspaceKey = "AllMusic";

    private readonly AudioGenreStorageScope? scope;
    private readonly IReadOnlyCollection<AudioGenreStorageScope> scopes;
    private readonly string workspaceKey;
    private readonly AudioLocationPresentationService locations;
    private readonly IAudioFolderTransformationPlanningService? transformationPlanningService;
    private readonly IAudioFolderTransformationExecutionService? transformationExecutionService;
    private readonly IPathRevealService? pathRevealService;
    private readonly IExternalAudioPlayerService? externalAudioPlayerService;
    private readonly IManagedNotesService? managedNotesService;
    private readonly IAudioLocationForgetConfirmationPrompt forgetConfirmationPrompt;
    private readonly IUserSettingsStore userSettingsStore;
    private readonly List<FolderTreePaneViewModel> canonicalPanes = [];
    private readonly Dictionary<FolderTreePaneViewModel, AudioStorageRootRole> rolesByPane = [];
    private readonly object preparationLock = new();
    private readonly SynchronizationContext? uiSynchronizationContext;
    private readonly int uiThreadId;
    private readonly bool useDemandDrivenPublication;
    private FolderTreePaneViewModel? selectedPane;
    private FolderTreePaneViewModel? combinedPane;
    private FolderTreePaneViewModel? unknownPane;
    private IReadOnlyDictionary<string, PaneProjection>? latestProjections;
    private LibraryDataScope? latestProjectionDataScope;
    private Task? preparationTask;
    private LibraryDataScope dataScope = LibraryDataScope.All;
    private bool isActive = true;
    private bool isPreparing;
    private bool isPrepared;
    private string preparationStatus = "Preparing Folder Tree in the background…";
    private int panesInitialized;
    private int projectionGeneration;
    private int appliedStartupResultCount;
    private long lastProjectedLocationVersion;

    public FolderTreeWorkspaceViewModel(
        AudioLocationPresentationService locations,
        IUserSettingsStore userSettingsStore,
        IAudioFolderTransformationPlanningService? transformationPlanningService = null,
        IAudioFolderTransformationExecutionService? transformationExecutionService = null,
        string genreFilter = "Neoclassical",
        IPathRevealService? pathRevealService = null,
        IExternalAudioPlayerService? externalAudioPlayerService = null,
        IManagedNotesService? managedNotesService = null,
        IAudioLocationForgetConfirmationPrompt? forgetConfirmationPrompt = null,
        bool includeAllGenres = false)
    {
        scope = includeAllGenres
            ? null
            : AudioGenreStorageCatalog.GetByGenreFilter(genreFilter);
        scopes = scope is null ? AudioGenreStorageCatalog.Scopes : [scope];
        workspaceKey = scope?.GenreFilter ?? AllMusicWorkspaceKey;
        this.locations = locations;
        this.userSettingsStore = userSettingsStore;
        this.transformationPlanningService = transformationPlanningService;
        this.transformationExecutionService = transformationExecutionService;
        this.pathRevealService = pathRevealService;
        this.externalAudioPlayerService = externalAudioPlayerService;
        this.managedNotesService = managedNotesService;
        this.forgetConfirmationPrompt =
            forgetConfirmationPrompt ?? new DefaultAudioLocationForgetConfirmationPrompt();
        uiSynchronizationContext = SynchronizationContext.Current;
        uiThreadId = Environment.CurrentManagedThreadId;
        useDemandDrivenPublication = uiSynchronizationContext is DispatcherSynchronizationContext;
        DockedPanes = [];
        locations.LocationsChanged += HandleLocationsChanged;
        locations.StartupScanStateChanged += HandleStartupScanStateChanged;
    }

    public event EventHandler<FolderTreePaneViewModel>? DetachRequested;
    public event EventHandler<FolderTreePaneViewModel>? ReattachRequested;
    public event EventHandler<FolderTreePaneViewModel>? PaneActivationRequested;
    public event EventHandler<AudioFolderTransformationPreviewRequestedEventArgs>? TransformationPreviewRequested;
    public event EventHandler<ManagedNotesPreviewRequestedEventArgs>? ManagedNotesPreviewRequested;

    public ObservableCollection<FolderTreePaneViewModel> DockedPanes { get; }
    public IReadOnlyCollection<FolderTreePaneViewModel> AllPanes => canonicalPanes;
    public string GenreFilter => workspaceKey;
    public string CategoryName => scope?.CategoryName ?? "Music";
    public bool IncludesAllGenres => scope is null;
    public LibraryDataScope DataScope => dataScope;
    public bool ShowsPaneTabs => dataScope == LibraryDataScope.New;

    public FolderTreePaneViewModel? SelectedPane
    {
        get => selectedPane;
        set
        {
            if (SetProperty(ref selectedPane, value) && value is not null)
            {
                SaveSelectedPane();
                PublishPaneIfAvailable(value);
            }
        }
    }

    public bool IsActive => isActive;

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

    public void SetIsActive(bool value)
    {
        if (isActive == value)
        {
            return;
        }

        isActive = value;
        if (!value)
        {
            return;
        }

        ApplyStartupScanProgress();
        if (latestProjectionDataScope == dataScope)
        {
            PublishVisibleProjections();
        }

        if (IsPrepared
            && (latestProjectionDataScope != dataScope
                || locations.ChangeVersion != Volatile.Read(ref lastProjectedLocationVersion)))
        {
            _ = ReloadRowsCoreAsync();
        }
    }

    public Task SetDataScopeAsync(LibraryDataScope value)
    {
        if (dataScope == value)
        {
            return Task.CompletedTask;
        }

        dataScope = value;
        OnPropertyChanged(nameof(DataScope));
        OnPropertyChanged(nameof(ShowsPaneTabs));
        Interlocked.Increment(ref projectionGeneration);
        latestProjections = null;
        latestProjectionDataScope = null;
        foreach (var pane in canonicalPanes.Where(pane => pane.IsDetached).ToArray())
        {
            if (ReattachRequested is null)
            {
                Reattach(pane);
            }
            else
            {
                RequestReattach(pane);
            }
        }

        ApplyVisiblePanes();

        foreach (var pane in canonicalPanes.Where(pane =>
                     pane.IsDetached || (IsActive && ReferenceEquals(pane, SelectedPane))))
        {
            pane.SetPreparedRows([]);
            pane.StatusText = "Updating the selected data set…";
        }

        return IsPrepared
            && (IsActive || canonicalPanes.Any(pane => pane.IsDetached))
                ? ReloadRowsCoreAsync()
                : Task.CompletedTask;
    }

    public async Task<bool> SelectFileAsync(
        string rootKey,
        int discId,
        string relativeFolderPath,
        string relativeFilePath)
    {
        await EnsurePreparedAsync();
        var pane = DockedPanes.FirstOrDefault(candidate => string.Equals(
            candidate.RootKey,
            rootKey,
            StringComparison.OrdinalIgnoreCase)
            || candidate.RootKeys.Contains(rootKey, StringComparer.OrdinalIgnoreCase))
            ?? canonicalPanes.FirstOrDefault(candidate => string.Equals(
                candidate.RootKey,
                rootKey,
                StringComparison.OrdinalIgnoreCase)
                || candidate.RootKeys.Contains(rootKey, StringComparer.OrdinalIgnoreCase));
        if (pane is null)
        {
            return false;
        }

        SelectedPane = pane;
        var row = pane.Rows
            .Where(candidate => candidate.DiscId == discId)
            .Where(candidate => candidate.Location is not null
                && PathRevealEligibility.CanReveal(candidate.Location.Status))
            .Where(candidate => string.Equals(
                candidate.Location!.DiscLocation.RelativeFolderPath,
                relativeFolderPath,
                StringComparison.OrdinalIgnoreCase))
            .Where(candidate => string.Equals(
                candidate.Location!.RelativeFilePath,
                relativeFilePath,
                StringComparison.OrdinalIgnoreCase))
            .FirstOrDefault();
        if (row is null)
        {
            return false;
        }

        if (pane.IsDetached)
        {
            PaneActivationRequested?.Invoke(this, pane);
        }

        return await pane.RequestSelectionAsync(row);
    }

    private async Task PrepareCoreAsync()
    {
        IsPreparing = true;
        PreparationStatus = "Loading filepath data in the background… You can use other views while this completes.";

        try
        {
            // Keep the complete snapshot-loading boundary off the dispatcher. An asynchronous
            // provider can still perform synchronous work before its first incomplete await.
            await Task.Run(() => locations.LoadSnapshotAsync());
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

        if (IsPrepared && locations.ChangeVersion != Volatile.Read(ref lastProjectedLocationVersion))
        {
            await ReloadRowsCoreAsync();
        }
    }

    private async Task ReloadRowsCoreAsync()
    {
        var locationVersion = locations.ChangeVersion;
        var state = locations.Current;
        var requestedDataScope = dataScope;
        var membership = LibraryDataScopeClassifier.Classify(state, requestedDataScope);
        EnsurePanes(state);
        ApplyStartupScanState();
        var generation = Interlocked.Increment(ref projectionGeneration);
        var issuesByPaneKey = canonicalPanes.ToDictionary(
            pane => pane.Key,
            pane => (IReadOnlyDictionary<string, IReadOnlyCollection<AudioLocationScanIssue>>)
                pane.ScanIssuesByRootKey.ToDictionary(
                    pair => pair.Key,
                    pair => pair.Value,
                    StringComparer.OrdinalIgnoreCase),
            StringComparer.OrdinalIgnoreCase);
        var projections = uiSynchronizationContext is null
            ? BuildProjections(state, membership, issuesByPaneKey)
            : await Task.Run(() => BuildProjections(state, membership, issuesByPaneKey));

        if (generation != Volatile.Read(ref projectionGeneration)
            || requestedDataScope != dataScope)
        {
            return;
        }

        latestProjections = projections;
        latestProjectionDataScope = requestedDataScope;
        PublishVisibleProjections();
        Volatile.Write(ref lastProjectedLocationVersion, locationVersion);
    }

    private void PublishVisibleProjections()
    {
        if (latestProjections is null)
        {
            return;
        }

        var panes = useDemandDrivenPublication
            ? canonicalPanes.Where(pane =>
                pane.IsDetached || (IsActive && ReferenceEquals(pane, SelectedPane)))
            : IsActive
                ? canonicalPanes
                : canonicalPanes.Where(pane => pane.IsDetached);
        foreach (var pane in panes)
        {
            PublishPaneIfAvailable(pane);
        }
    }

    private void PublishPaneIfAvailable(FolderTreePaneViewModel pane)
    {
        if (latestProjections is null
            || !latestProjections.TryGetValue(pane.Key, out var projection)
            || (!pane.IsDetached && !IsActive))
        {
            return;
        }

        pane.SetPreparedRows(projection.Rows);
        pane.StatusText = BuildStartupAwareStatus(projection.StatusText);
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
        ApplyVisiblePanes(pane);
    }

    private async Task RefreshAsync(FolderTreePaneViewModel pane, bool selectedOnly)
    {
        var cancellationToken = pane.BeginRefresh();

        try
        {
            var state = locations.Current;
            var membership = LibraryDataScopeClassifier.Classify(state, dataScope);
            var selectedDiscIds = selectedOnly
                ? pane.SelectedRows
                    .Where(row => row.DiscId.HasValue)
                    .Select(row => row.DiscId!.Value)
                    .ToHashSet()
                : null;
            var discs = state.CatalogTracks
                .Where(IsCatalogTrackInScope)
                .Where(track => membership.IncludesCatalogDisc(track.DiscId))
                .Where(track => selectedDiscIds is null || selectedDiscIds.Contains(track.DiscId))
                .DistinctBy(track => track.DiscId)
                .Select(track => new AudioCatalogDiscIdentity(track.DiscId, track.DiscIndex))
                .ToArray();
            var selectedRowsHaveNoRoot = selectedOnly
                && pane.SelectedRows.Any(row => row.DiscLocation is null);
            var rootKeys = selectedOnly && !selectedRowsHaveNoRoot
                ? pane.SelectedRows
                    .Select(row => row.DiscLocation?.RootKey)
                    .OfType<string>()
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray()
                : pane.IsUnknown
                    ? WorkspaceRootKeys().ToArray()
                    : pane.RootKeys.ToArray();
            var scanScope = !pane.IsUnknown && !selectedOnly
                ? AudioLocationScanScope.Root
                : AudioLocationScanScope.Selected;
            var progress = new Progress<AudioLocationScanProgress>(value =>
            {
                pane.StatusText = $"Scanning… {value.DiscLocationsFound} folders, {value.AudioFilesFound} audio files";
            });
            var outcome = await locations.RefreshAsync(
                discs,
                rootKeys,
                scanScope,
                progress,
                cancellationToken);
            foreach (var result in outcome.Results)
            {
                foreach (var resultPane in canonicalPanes.Where(candidate => string.Equals(
                             candidate.RootKey,
                             result.RootKey,
                             StringComparison.OrdinalIgnoreCase)
                         || candidate.RootKeys.Contains(result.RootKey, StringComparer.OrdinalIgnoreCase)))
                {
                    resultPane.SetLastScanIssues(result.RootKey, result.Issues);
                }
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

        var rootsByKey = state.Roots.ToDictionary(root => root.Key, StringComparer.OrdinalIgnoreCase);
        foreach (var definition in BuildPaneDefinitions(rootsByKey))
        {
            var pane = new FolderTreePaneViewModel(
                definition.Key,
                definition.Header,
                definition.ToolTip,
                definition.RootKey,
                RefreshAsync,
                RequestDetach,
                RequestReattach,
                SaveColumnWidth,
                definition.ScopeText,
                PreviewTransformationAsync,
                pathRevealService,
                externalAudioPlayerService,
                PreviewManagedNotesAsync,
                rootKeys: definition.RootKeys,
                useSourceOrdering: useDemandDrivenPublication,
                refreshAllLabel: definition.IsCombined || definition.Role != AudioStorageRootRole.Staging
                    ? "Refresh view"
                    : "Refresh tab");
            canonicalPanes.Add(pane);
            if (definition.Role is AudioStorageRootRole role)
            {
                rolesByPane.Add(pane, role);
            }

            if (definition.IsCombined)
            {
                combinedPane = pane;
            }
        }

        unknownPane = new FolderTreePaneViewModel(
            "Unknown",
            "Unknown",
            "Catalog gaps and unresolved filepath observations",
            null,
            RefreshAsync,
            RequestDetach,
            RequestReattach,
            SaveColumnWidth,
            $"Category: {(IncludesAllGenres ? "ALL MUSIC" : scope!.FolderName)}    Catalog gaps and unresolved database observations",
            PreviewTransformationAsync,
            pathRevealService,
            externalAudioPlayerService,
            PreviewManagedNotesAsync,
            ForgetSelectedLocationsAsync,
            useSourceOrdering: useDemandDrivenPublication,
            refreshAllLabel: "Refresh tab");
        canonicalPanes.Add(unknownPane);

        MigrateStoredTabDefaults();
        LoadStoredState();
        ApplyVisiblePanes(FindStoredSelectedPane());
        Volatile.Write(ref panesInitialized, 1);
    }

    private void ApplyVisiblePanes(FolderTreePaneViewModel? preferredPane = null)
    {
        if (canonicalPanes.Count == 0)
        {
            return;
        }

        IReadOnlyCollection<FolderTreePaneViewModel> visiblePanes = dataScope switch
        {
            LibraryDataScope.All when combinedPane is not null => [combinedPane],
            LibraryDataScope.New when unknownPane is not null =>
                canonicalPanes
                    .Where(pane => PaneHasRole(pane, AudioStorageRootRole.Staging)
                        || ReferenceEquals(pane, unknownPane))
                    .ToArray(),
            LibraryDataScope.Prime =>
                canonicalPanes
                    .Where(pane => PaneHasRole(pane, AudioStorageRootRole.Curated))
                    .ToArray(),
            LibraryDataScope.SecondSort =>
                canonicalPanes
                    .Where(pane => PaneHasRole(pane, AudioStorageRootRole.Secondary))
                    .ToArray(),
            _ => []
        };

        DockedPanes.Clear();
        foreach (var pane in canonicalPanes)
        {
            pane.IsDockedAsTab = ShowsPaneTabs && visiblePanes.Contains(pane);
        }

        foreach (var pane in visiblePanes.Where(pane => !pane.IsDetached))
        {
            DockedPanes.Add(pane);
        }

        var selected = preferredPane is not null && DockedPanes.Contains(preferredPane)
            ? preferredPane
            : SelectedPane is not null && DockedPanes.Contains(SelectedPane)
                ? SelectedPane
                : DockedPanes.FirstOrDefault();
        SelectedPane = selected;
    }

    private bool PaneHasRole(FolderTreePaneViewModel pane, AudioStorageRootRole role) =>
        rolesByPane.TryGetValue(pane, out var paneRole) && paneRole == role;

    private IReadOnlyDictionary<string, PaneProjection> BuildProjections(
        AudioLocationSnapshotState state,
        LibraryDataScopeMembership membership,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyCollection<AudioLocationScanIssue>>> issuesByPaneKey)
    {
        var rootKeys = WorkspaceRootKeys();
        var allCatalogDiscs = state.CatalogTracks
            .Where(IsCatalogTrackInScope)
            .GroupBy(track => track.DiscId)
            .Select(group => BuildCatalogDisc(group.ToArray()))
            .ToDictionary(disc => disc.DiscId);
        var catalogDiscs = allCatalogDiscs
            .Where(pair => membership.IncludesCatalogDisc(pair.Key))
            .ToDictionary();
        var activeFileLocations = state.AudioFileLocations
            .Where(location => IsActiveStatus(location.DiscLocation.Status))
            .Where(location => IsActiveStatus(location.Status))
            .Where(membership.IncludesLocationEvidence)
            .ToArray();
        var discPathsWithActiveFiles = activeFileLocations
            .Select(location => DiscPathKey(
                location.DiscLocation.RootKey,
                location.DiscLocation.RelativeFolderPath))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var projections = new Dictionary<string, PaneProjection>(StringComparer.OrdinalIgnoreCase);

        foreach (var pane in canonicalPanes.Where(pane => !pane.IsUnknown))
        {
            var isCombinedPane = ReferenceEquals(pane, combinedPane);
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
                projections[pane.Key] = new PaneProjection(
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
                        catalogDiscs,
                        includeStorageRole: isCombinedPane))
                    .Concat(BuildDiscOnlyRows(
                        state,
                        root,
                        membership,
                        discPathsWithActiveFiles,
                        catalogDiscs,
                        includeStorageRole: isCombinedPane)))
                .Concat(issuesByPaneKey.GetValueOrDefault(
                        pane.Key,
                        new Dictionary<string, IReadOnlyCollection<AudioLocationScanIssue>>())
                    .SelectMany(pair => pair.Value.Select(issue => BuildIssueRow(
                        paneRoots.First(root => string.Equals(
                            root.Key,
                            pair.Key,
                            StringComparison.OrdinalIgnoreCase)),
                        issue,
                        includeStorageRole: isCombinedPane))))
                .ToArray();
            var unavailableRootCount = paneRoots.Count(root => root.IsUnavailable);
            var status = unavailableRootCount > 0
                ? $"{unavailableRootCount} unavailable root(s) — showing {rows.Length} last-known rows"
                : $"{rows.Length} last-known SQL rows — refresh explicitly to verify";
            projections[pane.Key] = new PaneProjection(rows, status);
        }

        if (membership.Scope != LibraryDataScope.New)
        {
            projections["Unknown"] = new PaneProjection(
                [],
                "Unknown locations are available in the NEW data set.");
            return PrepareProjections(projections);
        }

        var activeDiscIds = state.DiscLocations
            .Where(location => rootKeys.Contains(location.RootKey))
            .Where(location => IsActiveStatus(location.Status))
            .Where(membership.IncludesLocationEvidence)
            .Where(location => location.CatalogDiscId.HasValue)
            .Select(location => location.CatalogDiscId!.Value)
            .ToHashSet();
        var unknownCatalogRows = catalogDiscs.Values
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
        projections["Unknown"] = new PaneProjection(
            unknownCatalogRows.Concat(unresolvedRows).ToArray(),
            $"{CountText(unknownCatalogRows.Length, "catalog disc", "catalog discs")} without active filepath inventory; "
            + $"{unresolvedRows.Length} unresolved SQL rows");
        return PrepareProjections(projections);
    }

    private IReadOnlyDictionary<string, PaneProjection> PrepareProjections(
        IReadOnlyDictionary<string, PaneProjection> projections) =>
        projections.ToDictionary(
            pair => pair.Key,
            pair =>
            {
                var pane = canonicalPanes.Single(candidate => string.Equals(
                    candidate.Key,
                    pair.Key,
                    StringComparison.OrdinalIgnoreCase));
                return pair.Value with
                {
                    Rows = FolderTreePaneViewModel.PrepareRows(
                        pair.Value.Rows,
                        pane.ActiveSortColumnName,
                        pane.ActiveSortDirection)
                };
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
        var summary = tracks
            .Select(track => LibraryIndexGroupingProjector.Build(
                track.DiscIndex,
                track.DiscTitle,
                track.Composer,
                track.PerformedBy,
                scope?.DisplayName).Subcategory)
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
            scope?.DisplayName).Category;

    private string BuildFolderCategory(
        AudioStorageRoot root,
        string relativeFolderPath,
        bool includeStorageRole = false)
    {
        var category = IncludesAllGenres
            ? Path.Combine(Path.GetFileName(Path.TrimEndingDirectorySeparator(root.RootPath)), relativeFolderPath)
            : relativeFolderPath;
        return includeStorageRole
            ? Path.Combine(root.DisplayName, category)
            : category;
    }

    private IReadOnlyCollection<PaneDefinition> BuildPaneDefinitions(
        IReadOnlyDictionary<string, AudioStorageRoot> rootsByKey)
    {
        var rolePanes = IncludesAllGenres
            ? new[]
            {
                BuildAggregatePane(AudioStorageRootRole.Curated, "Music", rootsByKey),
                BuildAggregatePane(AudioStorageRootRole.Secondary, "LessGood", rootsByKey),
                BuildAggregatePane(AudioStorageRootRole.Staging, "CdRip", rootsByKey)
            }
            : scope!.Roots
                .OrderBy(root => root.PaneOrder)
                .Where(root => rootsByKey.ContainsKey(root.Key))
                .Select(definition =>
                {
                    var root = rootsByKey[definition.Key];
                    return new PaneDefinition(
                        root.Key,
                        root.DisplayName,
                        root.RootPath,
                        root.Key,
                        [root.Key],
                        BuildScopeText(root),
                        root.Role,
                        IsCombined: false);
                })
                .ToArray();

        var combinedRootKeys = rolePanes
            .SelectMany(pane => pane.RootKeys)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var combined = new PaneDefinition(
            $"{workspaceKey}AllLocations",
            "ALL",
            "All known audio locations",
            null,
            combinedRootKeys,
            $"Category: {(IncludesAllGenres ? "ALL MUSIC" : scope!.FolderName)}    All known audio locations",
            Role: null,
            IsCombined: true);
        return [combined, .. rolePanes];
    }

    private PaneDefinition BuildAggregatePane(
        AudioStorageRootRole role,
        string keySuffix,
        IReadOnlyDictionary<string, AudioStorageRoot> rootsByKey)
    {
        var rootKeys = scopes
            .Select(scopeDefinition => scopeDefinition.Roots.Single(root => root.Role == role).Key)
            .ToArray();
        var roots = rootKeys
            .Where(rootsByKey.ContainsKey)
            .Select(rootKey => rootsByKey[rootKey])
            .ToArray();
        var basePaths = roots
            .Select(root =>
            {
                var categoryPath = Path.TrimEndingDirectorySeparator(root.RootPath);
                return Path.GetDirectoryName(categoryPath) ?? categoryPath;
            })
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var header = role switch
        {
            AudioStorageRootRole.Curated => "MUSIC",
            AudioStorageRootRole.Secondary => "LESS GOOD",
            AudioStorageRootRole.Staging => "INCOMING",
            _ => role.ToString()
        };
        var basePath = basePaths.Length switch
        {
            0 => "Configured audio roots",
            1 => basePaths[0],
            _ => string.Join("; ", basePaths)
        };
        return new PaneDefinition(
            $"{AllMusicWorkspaceKey}{keySuffix}",
            header,
            basePath,
            null,
            rootKeys,
            $"Root: {basePath}    Category: ALL MUSIC",
            role,
            IsCombined: false);
    }

    private HashSet<string> WorkspaceRootKeys() =>
        scopes
            .SelectMany(scopeDefinition => scopeDefinition.Roots)
            .Select(root => root.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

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
            ? pane.StatusText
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

    private bool IsCatalogTrackInScope(AudioCatalogTrack track) =>
        IncludesAllGenres
        || string.Equals(track.Genre, scope!.DisplayName, StringComparison.OrdinalIgnoreCase);

    private async Task ForgetSelectedLocationsAsync(FolderTreePaneViewModel pane)
    {
        var targets = NormalizeForgetTargets(
            pane.SelectedRows
                .Select(FolderTreePaneViewModel.CreateForgetTarget)
                .OfType<AudioLocationForgetTarget>());
        if (targets.Count == 0)
        {
            pane.StatusText = "Select one or more stale or missing observations first";
            return;
        }

        pane.IsForgettingLocations = true;
        try
        {
            var plan = BuildForgetConfirmationPlan(targets);
            if (!await forgetConfirmationPrompt.ConfirmAsync(plan))
            {
                pane.StatusText = "No database observations were forgotten";
                return;
            }

            pane.StatusText = "Forgetting selected database observations…";
            var result = await locations.ForgetAsync(targets);
            if (result.SnapshotPublished)
            {
                await ReloadRowsCoreAsync();
                pane.StatusText =
                    $"Forgot {result.Forgotten.FolderObservationCount} folder observation(s) "
                    + $"and {result.Forgotten.FileObservationCount} file observation(s); "
                    + "folders and files on disk were not changed";
            }
            else
            {
                pane.StatusText = result.WarningMessage
                    ?? "Database observations were forgotten, but the filepath display could not be refreshed";
            }
        }
        catch (Exception exception)
        {
            pane.StatusText = $"Could not forget database observations: {exception.Message}";
        }
        finally
        {
            pane.IsForgettingLocations = false;
        }
    }

    private AudioLocationForgetConfirmationPlan BuildForgetConfirmationPlan(
        IReadOnlyCollection<AudioLocationForgetTarget> targets)
    {
        var state = locations.Current;
        var roots = state.Roots.ToDictionary(root => root.Key, StringComparer.OrdinalIgnoreCase);
        var items = new List<AudioLocationForgetConfirmationItem>();
        var folderCount = 0;
        var fileCount = 0;

        foreach (var target in targets)
        {
            roots.TryGetValue(target.RootKey, out var root);
            var disc = state.DiscLocations.Single(location => Matches(location, target));
            var folderPath = root is null
                ? target.RelativeFolderPath
                : Path.Combine(root.RootPath, target.RelativeFolderPath);
            if (target.RelativeFilePath is null)
            {
                folderCount++;
                fileCount += state.AudioFileLocations.Count(location =>
                    Matches(location.DiscLocation, target));
                items.Add(new AudioLocationForgetConfirmationItem(
                    root?.DisplayName ?? target.RootKey,
                    folderPath,
                    null,
                    disc.Status));
                continue;
            }

            var file = state.AudioFileLocations.Single(location =>
                Matches(location.DiscLocation, target)
                && string.Equals(
                    location.RelativeFilePath,
                    target.RelativeFilePath,
                    StringComparison.OrdinalIgnoreCase));
            fileCount++;
            items.Add(new AudioLocationForgetConfirmationItem(
                root?.DisplayName ?? target.RootKey,
                folderPath,
                target.RelativeFilePath,
                file.Status));
        }

        return new AudioLocationForgetConfirmationPlan(
            targets,
            items,
            folderCount,
            fileCount);
    }

    private static IReadOnlyCollection<AudioLocationForgetTarget> NormalizeForgetTargets(
        IEnumerable<AudioLocationForgetTarget> targets)
    {
        var distinct = targets
            .DistinctBy(ForgetTargetKey, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var folderKeys = distinct
            .Where(target => target.RelativeFilePath is null)
            .Select(ForgetFolderKey)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return distinct
            .Where(target => target.RelativeFilePath is null
                || !folderKeys.Contains(ForgetFolderKey(target)))
            .ToArray();
    }

    private static bool Matches(
        AudioDiscLocationObservation location,
        AudioLocationForgetTarget target) =>
        string.Equals(location.RootKey, target.RootKey, StringComparison.OrdinalIgnoreCase)
        && string.Equals(
            location.RelativeFolderPath,
            target.RelativeFolderPath,
            StringComparison.OrdinalIgnoreCase)
        && location.ObservedDiscIndex == target.ObservedDiscIndex;

    private static string ForgetFolderKey(AudioLocationForgetTarget target) =>
        $"{target.RootKey}\0{target.RelativeFolderPath}\0{target.ObservedDiscIndex}";

    private static string ForgetTargetKey(AudioLocationForgetTarget target) =>
        $"{ForgetFolderKey(target)}\0{target.RelativeFilePath}";

    private void RequestDetach(FolderTreePaneViewModel pane) =>
        DetachRequested?.Invoke(this, pane);

    private void RequestReattach(FolderTreePaneViewModel pane) =>
        ReattachRequested?.Invoke(this, pane);

    private async Task PreviewManagedNotesAsync(FolderTreePaneViewModel pane)
    {
        if (managedNotesService is null)
        {
            pane.StatusText = "Managed notes preview is unavailable";
            return;
        }

        var selections = pane.SelectedRows
            .Where(row => row.DiscId.HasValue
                && row.DiscId.Value > 0
                && PathRevealEligibility.CanReveal(row.Location?.Status ?? row.LocationStatus))
            .Select(row => new ManagedNotesTargetSelection(row.DiscId!.Value, row.FolderPath))
            .DistinctBy(
                selection => $"{selection.DiscId}\0{selection.FolderPath}",
                StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (selections.Length == 0)
        {
            pane.StatusText = "Select one or more retained disc folders first";
            return;
        }

        pane.IsPlanningTransformation = true;
        pane.StatusText = $"Inspecting {selections.Length} managed notes target{(selections.Length == 1 ? string.Empty : "s")}…";
        try
        {
            var plan = await managedNotesService.CreatePlanAsync(selections);
            var preview = new ManagedNotesPreviewViewModel(
                plan,
                entryIds => managedNotesService.ExecuteAsync(plan, entryIds));
            pane.StatusText = $"Notes preview ready: {plan.ReadyCount} ready, {plan.BlockedCount} blocked; no files changed";
            ManagedNotesPreviewRequested?.Invoke(this, new ManagedNotesPreviewRequestedEventArgs(preview));
        }
        catch (Exception exception)
        {
            pane.StatusText = $"Could not prepare managed notes preview: {exception.Message}";
        }
        finally
        {
            pane.IsPlanningTransformation = false;
        }
    }

    private async Task PreviewTransformationAsync(
        FolderTreePaneViewModel pane,
        AudioFolderTransformationTarget target)
    {
        if (transformationPlanningService is null || pane.IsUnknown)
        {
            pane.StatusText = "Folder transformation preview is unavailable";
            return;
        }

        var selections = pane.SelectedRows
            .Where(row => row.DiscId.HasValue
                && row.DiscLocation is not null
                && !string.IsNullOrWhiteSpace(row.FolderCategory)
                && !string.Equals(row.FolderCategory, "unknown", StringComparison.OrdinalIgnoreCase))
            .Select(row => new AudioFolderTransformationSelection(
                row.DiscLocation!.RootKey,
                row.DiscLocation.RelativeFolderPath))
            .DistinctBy(
                selection => $"{selection.RootKey}\0{selection.SourceRelativePath}",
                StringComparer.OrdinalIgnoreCase)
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
            pane.StatusText = $"Preview ready: {plan.AcceptedCount} ready, {plan.RejectedCount} blocked; no folders changed";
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
            readyEntryIds => ExecuteTransformationAsync(pane, plan, readyEntryIds),
            operationId => CreateReversePreviewAsync(pane, operationId));

    private async Task<AudioFolderTransformationExecutionResult?> ExecuteTransformationAsync(
        FolderTreePaneViewModel pane,
        AudioFolderTransformationPlan plan,
        IReadOnlyCollection<string> readyEntryIds)
    {
        if (transformationExecutionService is null)
        {
            pane.StatusText = "Folder transformation execution is unavailable";
            return null;
        }

        pane.IsPlanningTransformation = true;
        pane.StatusText = $"Revalidating and renaming {readyEntryIds.Count} folder{(readyEntryIds.Count == 1 ? string.Empty : "s")}…";
        try
        {
            var result = await transformationExecutionService.ExecuteAsync(plan, readyEntryIds);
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
            pane.StatusText = $"Reverse preview ready: {reversePlan.AcceptedCount} ready, {reversePlan.RejectedCount} blocked";
            return CreateTransformationPreview(pane, reversePlan);
        }
        finally
        {
            pane.IsPlanningTransformation = false;
        }
    }

    private void HandleLocationsChanged(object? sender, EventArgs e)
    {
        // Unopened workspaces observe the latest location version when first prepared.
        // Do not enqueue one terminal callback for every genre workspace.
        if (!IsPrepared || (!IsActive && canonicalPanes.All(pane => !pane.IsDetached)))
        {
            return;
        }

        if (uiSynchronizationContext is not null
            && Environment.CurrentManagedThreadId != uiThreadId)
        {
            uiSynchronizationContext.Post(
                _ => _ = HandleLocationsChangedAsync(),
                null);
            return;
        }

        _ = HandleLocationsChangedAsync();
    }

    private async Task HandleLocationsChangedAsync()
    {
        if (IsPreparing)
        {
            return;
        }

        if (!IsPrepared
            || canonicalPanes.Any(pane => pane.IsRefreshing || pane.IsForgettingLocations))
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

    private void HandleStartupScanStateChanged(object? sender, EventArgs e)
    {
        // MainWindow owns one workspace per genre plus ALL MUSIC. Only a workspace
        // with created panes has user-visible startup progress to update.
        if (Volatile.Read(ref panesInitialized) == 0
            || (!IsActive && canonicalPanes.All(pane => !pane.IsDetached)))
        {
            return;
        }

        if (uiSynchronizationContext is not null
            && Environment.CurrentManagedThreadId != uiThreadId)
        {
            uiSynchronizationContext.Post(
                _ => ApplyStartupScanProgress(),
                null);
            return;
        }

        ApplyStartupScanProgress();
    }

    private void ApplyStartupScanProgress()
    {
        ApplyStartupScanState();
        if (!locations.StartupScanState.IsRunning)
        {
            return;
        }

        foreach (var pane in canonicalPanes)
        {
            pane.StatusText = BuildStartupAwareStatus(pane.StatusText);
        }
    }

    private void ApplyStartupScanState()
    {
        var startupState = locations.StartupScanState;
        foreach (var pane in canonicalPanes)
        {
            pane.IsStartupScanRunning = startupState.IsRunning;
        }

        if (startupState.Results.Count < appliedStartupResultCount)
        {
            appliedStartupResultCount = 0;
        }

        foreach (var result in startupState.Results.Skip(appliedStartupResultCount))
        {
            foreach (var pane in canonicalPanes.Where(candidate =>
                         candidate.RootKeys.Contains(result.RootKey, StringComparer.OrdinalIgnoreCase)))
            {
                pane.SetLastScanIssues(result.RootKey, result.Issues);
            }
        }

        appliedStartupResultCount = startupState.Results.Count;
    }

    private string BuildStartupAwareStatus(string baseStatus)
    {
        var startupState = locations.StartupScanState;
        return startupState.Phase switch
        {
            AudioLocationStartupScanPhase.Running =>
                $"Startup scan in progress — {startupState.CompletedRootCount} of "
                + $"{startupState.TotalRootCount} roots scanned; showing last-known SQL rows",
            AudioLocationStartupScanPhase.CompletedWithIssues =>
                $"Startup scan completed with {StartupIssueCount(startupState)} issue(s); {baseStatus}",
            AudioLocationStartupScanPhase.Cancelled =>
                $"Startup scan cancelled; {baseStatus}",
            AudioLocationStartupScanPhase.Failed =>
                $"Startup scan failed: {startupState.FailureMessage}; {baseStatus}",
            _ => baseStatus
        };
    }

    private static int StartupIssueCount(AudioLocationStartupScanState state) =>
        state.Failures.Count
        + state.Results.Sum(result => result.Issues.Count)
        + state.Results.Count(result => !result.RootEnumerationSucceeded && result.Issues.Count == 0);

    private void LoadStoredState()
    {
        var state = userSettingsStore.LoadUiState();
        var storedWidths = state?.FolderTreeColumnWidthsByGenre is not null
            && state.FolderTreeColumnWidthsByGenre.TryGetValue(workspaceKey, out var genreWidths)
                ? genreWidths
                : string.Equals(workspaceKey, "Neoclassical", StringComparison.OrdinalIgnoreCase)
                    ? state?.FolderTreeColumnWidths
                    : null;
        if (storedWidths is null)
        {
            return;
        }

        foreach (var pane in canonicalPanes)
        {
            if (storedWidths.TryGetValue(pane.Key, out var widths))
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
        var state = userSettingsStore.LoadUiState();
        var selectedKey = state?.FolderTreeSelectedTabKeys is not null
            && state.FolderTreeSelectedTabKeys.TryGetValue(workspaceKey, out var genreSelectedKey)
                ? genreSelectedKey
                : string.Equals(workspaceKey, "Neoclassical", StringComparison.OrdinalIgnoreCase)
                    ? state?.FolderTreeSelectedTabKey
                    : null;
        return canonicalPanes.FirstOrDefault(pane => string.Equals(
            pane.Key,
            selectedKey,
            StringComparison.OrdinalIgnoreCase));
    }

    private void MigrateStoredTabDefaults()
    {
        if (IncludesAllGenres)
        {
            return;
        }

        var state = userSettingsStore.LoadUiState();
        if (state is null || state.FolderTreeTabDefaultsVersion >= CurrentTabDefaultsVersion)
        {
            return;
        }

        if (state.FolderTreeSelectedTabKeys is not null)
        {
            foreach (var genreScope in AudioGenreStorageCatalog.Scopes)
            {
                if (!state.FolderTreeSelectedTabKeys.TryGetValue(genreScope.GenreFilter, out var selectedKey))
                {
                    continue;
                }

                var cdRipKey = genreScope.Roots.Single(root => root.Role == AudioStorageRootRole.Staging).Key;
                if (string.Equals(selectedKey, cdRipKey, StringComparison.OrdinalIgnoreCase))
                {
                    state.FolderTreeSelectedTabKeys[genreScope.GenreFilter] =
                        genreScope.Roots.Single(root => root.Role == AudioStorageRootRole.Curated).Key;
                }
            }
        }

        var neoclassical = AudioGenreStorageCatalog.GetByGenreFilter("Neoclassical");
        var legacyCdRipKey = neoclassical.Roots.Single(root => root.Role == AudioStorageRootRole.Staging).Key;
        if (string.Equals(state.FolderTreeSelectedTabKey, legacyCdRipKey, StringComparison.OrdinalIgnoreCase))
        {
            state.FolderTreeSelectedTabKey =
                neoclassical.Roots.Single(root => root.Role == AudioStorageRootRole.Curated).Key;
        }

        state.FolderTreeTabDefaultsVersion = CurrentTabDefaultsVersion;
        userSettingsStore.SaveUiState(state);
    }

    private void SaveSelectedPane()
    {
        if (!ShowsPaneTabs || SelectedPane is null)
        {
            return;
        }

        var state = userSettingsStore.LoadUiState() ?? new StoredUiState();
        state.FolderTreeTabDefaultsVersion = CurrentTabDefaultsVersion;
        state.FolderTreeSelectedTabKeys ??= new Dictionary<string, string>(StringComparer.Ordinal);
        state.FolderTreeSelectedTabKeys[workspaceKey] = SelectedPane.Key;
        if (string.Equals(workspaceKey, "Neoclassical", StringComparison.OrdinalIgnoreCase))
        {
            state.FolderTreeSelectedTabKey = SelectedPane.Key;
        }
        userSettingsStore.SaveUiState(state);
    }

    private void SaveColumnWidth(FolderTreePaneViewModel pane, string columnName, double width)
    {
        var state = userSettingsStore.LoadUiState() ?? new StoredUiState();
        state.FolderTreeColumnWidthsByGenre ??=
            new Dictionary<string, Dictionary<string, Dictionary<string, double>>>(StringComparer.Ordinal);
        if (!state.FolderTreeColumnWidthsByGenre.TryGetValue(workspaceKey, out var genreWidths))
        {
            genreWidths = new Dictionary<string, Dictionary<string, double>>(StringComparer.Ordinal);
            state.FolderTreeColumnWidthsByGenre[workspaceKey] = genreWidths;
        }
        if (!genreWidths.TryGetValue(pane.Key, out var widths))
        {
            widths = new Dictionary<string, double>(StringComparer.Ordinal);
            genreWidths[pane.Key] = widths;
        }

        widths[columnName] = width;
        if (string.Equals(workspaceKey, "Neoclassical", StringComparison.OrdinalIgnoreCase))
        {
            state.FolderTreeColumnWidths = genreWidths;
        }
        userSettingsStore.SaveUiState(state);
    }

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

    private sealed record PaneProjection(
        IReadOnlyCollection<FolderTreeRowViewModel> Rows,
        string StatusText);

    private sealed record PaneDefinition(
        string Key,
        string Header,
        string ToolTip,
        string? RootKey,
        IReadOnlyCollection<string> RootKeys,
        string ScopeText,
        AudioStorageRootRole? Role,
        bool IsCombined);
}
