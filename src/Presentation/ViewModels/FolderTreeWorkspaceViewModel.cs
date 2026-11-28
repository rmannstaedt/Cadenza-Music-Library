using System.Collections.ObjectModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Threading;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Presentation.Services;

namespace Cadenza.Presentation.ViewModels;

// Coordinates the panes for one genre or all music, including projection, refresh, detachment, and physical actions.
public sealed class FolderTreeWorkspaceViewModel : ObservableObject, IDisposable
{
    private const int CurrentTabDefaultsVersion = 1;
    public const string AllMusicWorkspaceKey = "AllMusic";
    private static readonly ConditionalWeakTable<IUserSettingsStore, object> TabStateLocks = new();

    private AudioGenreStorageScope? scope;
    private FolderTreeProjector projector;
    private AudioTierLabels tierLabels = AudioTierLabels.Default;
    private readonly string workspaceKey;
    private readonly AudioLocationPresentationService locations;
    private readonly IAudioFolderTransformationPlanningService? transformationPlanningService;
    private readonly IAudioFolderTransformationExecutionService? transformationExecutionService;
    private readonly IPathRevealService? pathRevealService;
    private readonly IExternalAudioPlayerService? externalAudioPlayerService;
    private readonly IManagedNotesService? managedNotesService;
    private readonly IAudioLocationForgetConfirmationPrompt forgetConfirmationPrompt;
    private readonly Func<FolderTreeRowViewModel, Task>? editCatalogEntryAsync;
    private readonly IUserSettingsStore userSettingsStore;
    private readonly object tabStateLock;
    private readonly List<FolderTreePaneViewModel> canonicalPanes = [];
    private readonly Dictionary<FolderTreePaneViewModel, AudioStorageRootRole> rolesByPane = [];
    private readonly object preparationLock = new();
    private readonly SynchronizationContext? uiSynchronizationContext;
    private readonly int uiThreadId;
    private readonly bool useDemandDrivenPublication;
    private FolderTreePaneViewModel? selectedPane;
    private FolderTreePaneViewModel? pendingStoredPane;
    private IReadOnlyDictionary<string, FolderTreePaneProjection>? latestProjections;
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
    private int appliedStartupFailureCount;
    private long lastProjectedLocationVersion;

    // Builds a genre workspace from the shared location services and callbacks supplied by the shell.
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
        bool includeAllGenres = false,
        Func<FolderTreeRowViewModel, Task>? editCatalogEntryAsync = null,
        AudioGenreStorageScope? configuredScope = null)
    {
        scope = includeAllGenres
            ? null
            : configuredScope ?? AudioGenreStorageCatalog.GetByGenreFilter(genreFilter);
        projector = new FolderTreeProjector(scope);
        workspaceKey = scope?.GenreFilter ?? AllMusicWorkspaceKey;
        this.locations = locations;
        this.userSettingsStore = userSettingsStore;
        tabStateLock = TabStateLocks.GetValue(userSettingsStore, _ => new object());
        this.transformationPlanningService = transformationPlanningService;
        this.transformationExecutionService = transformationExecutionService;
        this.pathRevealService = pathRevealService;
        this.externalAudioPlayerService = externalAudioPlayerService;
        this.managedNotesService = managedNotesService;
        this.forgetConfirmationPrompt =
            forgetConfirmationPrompt ?? new DefaultAudioLocationForgetConfirmationPrompt();
        this.editCatalogEntryAsync = editCatalogEntryAsync;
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

    // Reprojects labels without creating a second workspace when a genre is renamed.
    internal void UpdateGenreScope(AudioGenreStorageScope next)
    {
        if (scope == next)
        {
            return;
        }

        scope = next;
        projector = new FolderTreeProjector(next, tierLabels);
        Interlocked.Increment(ref projectionGeneration);
        HandleLocationsChanged(this, EventArgs.Empty);
    }

    // Keeps tab and row labels on the current SQL preferences without replacing existing panes.
    internal void SetTierLabels(AudioTierLabels labels)
    {
        if (tierLabels == labels)
        {
            return;
        }

        tierLabels = labels;
        projector = new FolderTreeProjector(scope, labels);
        Interlocked.Increment(ref projectionGeneration);
        HandleLocationsChanged(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        locations.LocationsChanged -= HandleLocationsChanged;
        locations.StartupScanStateChanged -= HandleStartupScanStateChanged;
        Interlocked.Increment(ref projectionGeneration);
        SetIsActive(false);
        foreach (var pane in canonicalPanes.Where(pane => pane.IsDetached).ToArray())
        {
            ReattachRequested?.Invoke(this, pane);
        }
    }
    public LibraryDataScope DataScope => dataScope;
    private bool HasCurrentProjection => latestProjectionDataScope == dataScope
        && locations.ChangeVersion == Volatile.Read(ref lastProjectedLocationVersion);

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

    // Shares initial preparation across requests and allows a failed or canceled attempt to be retried.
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

    // Reprojects the current evidence after preparation or joins preparation when it is still pending.
    public Task ReloadRowsAsync() => IsPrepared
        ? ReloadRowsCoreAsync()
        : EnsurePreparedAsync();

    // Applies accumulated updates when this workspace becomes visible or its pane needs to be activated.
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
        if (HasCurrentProjection)
        {
            PublishVisibleProjections();
        }

        if (IsPrepared && !HasCurrentProjection)
        {
            _ = ReloadRowsCoreAsync();
        }
    }

    // Rebuilds pane visibility and projection when the effective browsing tier changes.
    public Task SetDataScopeAsync(LibraryDataScope value)
    {
        if (dataScope == value)
        {
            return Task.CompletedTask;
        }

        dataScope = value;
        OnPropertyChanged(nameof(DataScope));
        Interlocked.Increment(ref projectionGeneration);
        latestProjections = null;
        latestProjectionDataScope = null;
        pendingStoredPane = canonicalPanes.Count > 0 ? FindStoredSelectedPane() : null;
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

        ApplyVisiblePanes(pendingStoredPane);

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

    // Finds the exact requested occurrence and file and awaits selection in its active pane.
    public async Task<bool> SelectFileAsync(
        string rootKey,
        int discId,
        string relativeFolderPath,
        string relativeFilePath)
    {
        await EnsurePreparedAsync();
        var pane = canonicalPanes.FirstOrDefault(candidate =>
            candidate.Kind == FolderTreePaneKind.Files
            && IsPaneInScope(candidate)
            && candidate.RootKeys.Contains(rootKey, StringComparer.OrdinalIgnoreCase));
        if (pane is null)
        {
            return false;
        }

        if (!pane.IsDetached)
        {
            SelectedPane = pane;
        }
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

    // Loads the session evidence and prepares pane rows before reporting the workspace ready.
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

        if (IsPrepared && !HasCurrentProjection)
        {
            await ReloadRowsCoreAsync();
        }
    }

    // Prepares projections off the UI thread and discards results for a superseded scope or snapshot.
    private async Task ReloadRowsCoreAsync()
    {
        var state = locations.Current;
        var requestedDataScope = dataScope;
        EnsurePanes(state);
        ApplyStartupScanState();
        var generation = Interlocked.Increment(ref projectionGeneration);
        var panes = canonicalPanes.Where(IsPaneInScope).Select(pane => new FolderTreePaneProjectionInput(
            pane.Key, IsCombinedPane(pane), pane.Kind, pane.RootKeys,
            pane.ActiveSortColumnName, pane.ActiveSortDirection,
            pane.ScanIssuesByRootKey.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase)))
            .ToArray();
        var capturedProjector = projector;
        var projections = uiSynchronizationContext is null
            ? capturedProjector.Project(state, panes, requestedDataScope)
            : await Task.Run(() => capturedProjector.Project(state, panes, requestedDataScope));

        if (generation != Volatile.Read(ref projectionGeneration)
            || requestedDataScope != dataScope
            || state.Version != locations.ChangeVersion)
        {
            return;
        }

        latestProjections = projections;
        latestProjectionDataScope = requestedDataScope;
        var preferred = pendingStoredPane;
        pendingStoredPane = null;
        ApplyVisiblePanes(preferred);
        PublishVisibleProjections();
        Volatile.Write(ref lastProjectedLocationVersion, state.Version);
    }

    // Applies the prepared projections to visible and detached panes that use the same workspace state.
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
                ? canonicalPanes.Where(IsPaneInScope)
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

        if (pane.ActiveSortColumnName == projection.SortColumn && pane.ActiveSortDirection == projection.SortDirection)
        {
            pane.SetPreparedRows(projection.Rows);
        }
        else
        {
            pane.SetRows(projection.Rows);
        }

        pane.RecoveryMessage = BuildRecoveryMessage();
        pane.StatusText = BuildStartupAwareStatus(projection.StatusText);
    }

    private string? BuildRecoveryMessage()
    {
        var issue = locations.PendingFolderRecovery.FirstOrDefault();
        if (issue is null)
        {
            return null;
        }

        var count = locations.PendingFolderRecovery.Count;
        var additional = count > 1 ? $" {count - 1} additional entries require recovery." : string.Empty;
        return $"Folder operation {issue.OperationId} requires recovery. {issue.Reason}{additional}"
            + $"{Environment.NewLine}Source: {issue.SourcePath}{Environment.NewLine}Target: {issue.TargetPath}";
    }

    private async Task RetryRecoveryAsync(FolderTreePaneViewModel pane)
    {
        pane.StatusText = "Checking the journaled folders…";
        try
        {
            var warning = await locations.RetryFolderRecoveryAsync();
            pane.RecoveryMessage = BuildRecoveryMessage();
            var status = pane.RequiresRecovery ? "Folder recovery still requires attention" : "Folder recovery complete";
            pane.StatusText = warning is null ? status : $"{status}. {warning}";
        }
        catch (Exception exception)
        {
            pane.StatusText = $"Could not finish folder recovery. {exception.Message}";
        }
    }

    // Moves pane presentation out of the docked strip while retaining its view-model state.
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

    // Returns a detached pane to the visible strip if the current scope still includes it.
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
        var refreshScope = dataScope;
        bool CanShowRefreshStatus() => !pane.IsUnknown || dataScope == refreshScope;

        try
        {
            var discs = pane.IsUnknown ? [] : GetRefreshDiscIdentities(pane, selectedOnly);
            var rootKeys = selectedOnly
                ? pane.SelectedRows
                    .Select(row => row.DiscLocation?.RootKey)
                    .OfType<string>()
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray()
                : pane.RootKeys.ToArray();
            var scanScope = !selectedOnly
                ? AudioLocationScanScope.Root
                : AudioLocationScanScope.Selected;
            var progress = new Progress<AudioLocationScanProgress>(value =>
            {
                if (CanShowRefreshStatus())
                {
                    pane.StatusText = $"Scanning… {value.DiscLocationsFound} folders, {value.AudioFilesFound} audio files";
                }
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

            await ReloadRowsCoreAsync();
            if (CanShowRefreshStatus())
            {
                pane.StatusText = BuildRefreshCompletedStatus(pane, outcome);
            }
        }
        catch (OperationCanceledException)
        {
            if (CanShowRefreshStatus())
            {
                pane.StatusText = "Refresh cancelled. Committed results remain visible.";
            }
        }
        catch (Exception exception)
        {
            if (CanShowRefreshStatus())
            {
                pane.StatusText = $"Refresh failed: {exception.Message}";
            }
        }
        finally
        {
            pane.EndRefresh();
            if (!HasCurrentProjection)
            {
                // A snapshot can arrive while this pane is busy.
                HandleLocationsChanged(this, EventArgs.Empty);
            }
        }
    }

    private AudioCatalogDiscIdentity[] GetRefreshDiscIdentities(FolderTreePaneViewModel pane, bool selectedOnly)
    {
        var state = locations.Current;
        var membership = LibraryDataScopeClassifier.Classify(state, dataScope);
        var selectedDiscIds = selectedOnly ? pane.SelectedRows.Select(row => row.DiscId).OfType<int>().ToHashSet() : null;
        var physicalDiscIds = selectedOnly
            ? pane.SelectedRows.Select(row => row.DiscLocation?.CatalogDiscId).OfType<int>().ToHashSet()
            : [];
        return state.CatalogTracks.Where(track => selectedDiscIds is null || selectedDiscIds.Contains(track.DiscId))
            .Where(track => physicalDiscIds.Contains(track.DiscId)
                || (IsCatalogTrackInScope(track) && membership.IncludesCatalogDisc(track.DiscId)))
            .DistinctBy(track => track.DiscId)
            .Select(track => new AudioCatalogDiscIdentity(track.DiscId, track.DiscIndex))
            .ToArray();
    }

    private void EnsurePanes(AudioLocationSnapshotState state)
    {
        var rootsByKey = state.Roots.ToDictionary(root => root.Key, StringComparer.OrdinalIgnoreCase);
        var definitions = BuildPaneDefinitions(rootsByKey);
        if (canonicalPanes.Count > 0)
        {
            ReconcileLocationPanes(definitions);
            BindUnknownSources(state.Roots);
            return;
        }

        foreach (var definition in definitions)
        {
            AddLocationPane(definition, FolderTreePaneKind.Files);
            AddLocationPane(definition, FolderTreePaneKind.Missing);
        }

        canonicalPanes.Add(new FolderTreePaneViewModel(
            $"{workspaceKey}Errors", "ERRORS", "Catalog and audio filepath issues that need repair",
            null, RefreshAsync, RequestDetach, RequestReattach, SaveColumnWidth,
            "Catalog and filepath issues", useSourceOrdering: useDemandDrivenPublication,
            kind: FolderTreePaneKind.Errors, editCatalogEntryAsync: editCatalogEntryAsync));

        canonicalPanes.Add(new FolderTreePaneViewModel(
            "Unknown",
            "Unknown",
            "Audio paths without a matching catalog disc in this tier",
            null,
            RefreshAsync,
            RequestDetach,
            RequestReattach,
            SaveColumnWidth,
            "Audio without a matching catalog disc",
            pathRevealService: pathRevealService,
            externalAudioPlayerService: externalAudioPlayerService,
            useSourceOrdering: useDemandDrivenPublication,
            retryRecoveryAsync: RetryRecoveryAsync,
            kind: FolderTreePaneKind.Unknown));

        BindUnknownSources(state.Roots);
        MigrateStoredTabDefaults();
        LoadStoredState();
        pendingStoredPane = FindStoredSelectedPane();
        Volatile.Write(ref panesInitialized, 1);
    }

    private void BindUnknownSources(IReadOnlyCollection<AudioStorageRoot> roots)
    {
        var role = LibraryDataScopeClassifier.GetSelectedRootRole(dataScope);
        var rootKeys = roots.Where(root => role is null || root.Role == role).Select(root => root.Key).ToArray();
        var scopeName = tierLabels.For(dataScope);
        canonicalPanes.Single(pane => pane.IsUnknown).UpdateSources(null, rootKeys,
            $"Audio without a matching catalog disc in {scopeName}",
            "Audio paths without a matching catalog disc in this tier");
    }

    private void ReconcileLocationPanes(IReadOnlyCollection<PaneDefinition> definitions)
    {
        var keys = definitions.SelectMany(definition => new[] { definition.Key, definition.Key + "Missing" })
            .ToHashSet(StringComparer.Ordinal);
        foreach (var previous in canonicalPanes.Where(pane => !pane.IsErrors && !pane.IsUnknown && !keys.Contains(pane.Key)).ToArray())
        {
            if (previous.IsDetached)
            {
                ReattachRequested?.Invoke(this, previous);
            }
            canonicalPanes.Remove(previous);
            rolesByPane.Remove(previous);
        }

        foreach (var definition in definitions)
        {
            Bind(FolderTreePaneKind.Files, definition.Key, definition.ToolTip);
            Bind(FolderTreePaneKind.Missing, definition.Key + "Missing", "Missing files and last-known files from unavailable storage");
            void Bind(FolderTreePaneKind kind, string key, string tooltip)
            {
                var previous = canonicalPanes.FirstOrDefault(pane => pane.Key == key);
                if (previous is null)
                {
                    AddLocationPane(definition, kind);
                    return;
                }

                previous.UpdateSources(definition.RootKey, definition.RootKeys, definition.ScopeText, tooltip);
            }
        }
    }

    private void AddLocationPane(PaneDefinition definition, FolderTreePaneKind kind)
    {
        var isMissing = kind == FolderTreePaneKind.Missing;
        var pane = new FolderTreePaneViewModel(
            isMissing ? $"{definition.Key}Missing" : definition.Key,
            isMissing ? "MISSING" : "FILES",
            isMissing ? "Missing files and last-known files from unavailable storage" : definition.ToolTip,
            definition.RootKey,
            RefreshAsync,
            RequestDetach,
            RequestReattach,
            SaveColumnWidth,
            definition.ScopeText,
            previewTransformationAsync: isMissing ? null : PreviewTransformationAsync,
            pathRevealService: isMissing ? null : pathRevealService,
            externalAudioPlayerService: isMissing ? null : externalAudioPlayerService,
            previewManagedNotesAsync: isMissing ? null : PreviewManagedNotesAsync,
            forgetLocationsAsync: isMissing ? ForgetSelectedLocationsAsync : null,
            rootKeys: definition.RootKeys,
            useSourceOrdering: useDemandDrivenPublication,
            retryRecoveryAsync: RetryRecoveryAsync,
            kind: kind,
            editCatalogEntryAsync: editCatalogEntryAsync);
        canonicalPanes.Add(pane);
        if (definition.Role is AudioStorageRootRole role)
        {
            rolesByPane.Add(pane, role);
        }
    }

    private void ApplyVisiblePanes(FolderTreePaneViewModel? preferredPane = null)
    {
        if (canonicalPanes.Count == 0)
        {
            return;
        }

        var visiblePanes = canonicalPanes.Where(IsPaneInScope)
            .Where(pane => pane.Kind == FolderTreePaneKind.Files
                || latestProjections?.GetValueOrDefault(pane.Key)?.Rows.Count > 0)
            .OrderBy(pane => pane.Kind)
            .ToArray();
        var unknown = canonicalPanes.Single(pane => pane.IsUnknown);
        if (latestProjections is not null && !visiblePanes.Contains(unknown))
        {
            if (unknown.Rows.Count > 0)
            {
                unknown.SetPreparedRows([]);
            }
            if (unknown.IsDetached)
            {
                if (ReattachRequested is null)
                {
                    unknown.IsDetached = false;
                }
                else
                {
                    RequestReattach(unknown);
                }
            }
        }

        var docked = visiblePanes.Where(pane => !pane.IsDetached).ToArray();
        var selected = preferredPane is not null && docked.Contains(preferredPane)
            ? preferredPane
            : SelectedPane is not null && docked.Contains(SelectedPane)
                ? SelectedPane
                : docked.FirstOrDefault();

        foreach (var pane in canonicalPanes)
        {
            pane.CanDetach = dataScope == LibraryDataScope.New && !pane.IsMissing && !pane.IsErrors && visiblePanes.Contains(pane);
        }

        // Keep existing tabs and their visual state when a conditional tab appears or disappears.
        foreach (var removed in DockedPanes.Where(pane => !docked.Contains(pane)).ToArray())
        {
            DockedPanes.Remove(removed);
        }

        for (var index = 0; index < docked.Length; index++)
        {
            if (!DockedPanes.Contains(docked[index]))
            {
                DockedPanes.Insert(index, docked[index]);
            }
        }

        SelectedPane = selected;
    }

    private bool IsPaneInScope(FolderTreePaneViewModel pane)
    {
        if (pane.IsErrors || pane.IsUnknown)
        {
            return true;
        }

        return rolesByPane.TryGetValue(pane, out var role)
            ? role == LibraryDataScopeClassifier.GetSelectedRootRole(dataScope)
            : dataScope == LibraryDataScope.All;
    }

    private bool IsCombinedPane(FolderTreePaneViewModel pane) =>
        !pane.IsUnknown && !pane.IsErrors && !rolesByPane.ContainsKey(pane);

    private IReadOnlyCollection<PaneDefinition> BuildPaneDefinitions(
        IReadOnlyDictionary<string, AudioStorageRoot> rootsByKey)
    {
        var genreRoots = rootsByKey.Values.Where(root =>
                scope?.Includes(root) == true || AudioGenreStorageCatalog.IsSourceWithoutGenre(root))
            .ToLookup(root => root.Role);
        var rolePanes = IncludesAllGenres
            ? new[]
            {
                BuildAggregatePane(AudioStorageRootRole.Curated, "Music", rootsByKey),
                BuildAggregatePane(AudioStorageRootRole.Secondary, "LessGood", rootsByKey),
                BuildAggregatePane(AudioStorageRootRole.Staging, "CdRip", rootsByKey)
            }
            : rootsByKey.Values
                .GroupBy(root => root.Role)
                .OrderBy(group => group.Min(root => root.PreferencePriority))
                .Select(group => BuildGenreRolePane(group.Key, genreRoots[group.Key].ToArray()))
                .ToArray();

        var combinedRootKeys = rolePanes
            .SelectMany(pane => pane.RootKeys)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var combined = new PaneDefinition(
            $"{workspaceKey}AllLocations",
            "All known audio locations",
            null,
            combinedRootKeys,
            $"Category: {(IncludesAllGenres ? "ALL MUSIC" : scope!.FolderName)}    All known audio locations",
            Role: null);
        return [combined, .. rolePanes];
    }

    private PaneDefinition BuildAggregatePane(
        AudioStorageRootRole role,
        string keySuffix,
        IReadOnlyDictionary<string, AudioStorageRoot> rootsByKey)
    {
        var roots = rootsByKey.Values.Where(root => root.Role == role).ToArray();
        var rootKeys = roots.Select(root => root.Key).ToArray();
        var basePaths = roots
            .Select(root =>
            {
                return AudioGenreStorageCatalog.GetGenreBasePath(root) ?? root.RootPath;
            })
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var basePath = basePaths.Length switch
        {
            0 => "Configured audio roots",
            1 => basePaths[0],
            _ => string.Join("; ", basePaths)
        };
        return new PaneDefinition(
            $"{AllMusicWorkspaceKey}{keySuffix}",
            basePath,
            null,
            rootKeys,
            $"Root: {basePath}    Category: ALL MUSIC",
            role);
    }

    private PaneDefinition BuildGenreRolePane(AudioStorageRootRole role, AudioStorageRoot[] roots)
    {
        var key = scope!.Roots.FirstOrDefault(root => root.Role == role)?.Key ?? $"{workspaceKey}-{role}";
        if (roots.Length == 0)
        {
            var tier = tierLabels.For(role);
            return new PaneDefinition(key, tier, null, [], $"No configured sources for {scope.DisplayName} in {tier}", role);
        }
        if (roots.Length == 1)
        {
            var root = roots[0];
            return new PaneDefinition(key, root.RootPath, root.Key, [root.Key], BuildScopeText(root), role);
        }

        return new PaneDefinition(key, tierLabels.For(role), null,
            roots.Select(root => root.Key).ToArray(), $"Roots: {string.Join(", ", roots.Select(root => root.RootPath))}", role);
    }

    private static string BuildScopeText(AudioStorageRoot root)
    {
        var categoryPath = Path.TrimEndingDirectorySeparator(root.RootPath);
        var rootPath = Path.GetDirectoryName(categoryPath) ?? categoryPath;
        var category = Path.GetFileName(categoryPath);
        return $"Root: {rootPath}    Category: {category}";
    }

    private static string BuildRefreshCompletedStatus(
        FolderTreePaneViewModel pane,
        AudioLocationRefreshOutcome outcome)
    {
        var paneRoots = pane.RootKeys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var paneScans = outcome.Results.Where(result => paneRoots.Contains(result.RootKey)).ToArray();
        var status = outcome.Interruption ?? (pane.IsMissing || pane.IsUnknown
            ? pane.StatusText
            : $"Refresh complete: {paneScans.Sum(result => result.AudioFileLocations.Count + result.LooseAudioFilePaths.Count)} audio files");
        var paneIssueCount = paneScans.Sum(result => result.Issues.Count);
        if (paneIssueCount > 0)
        {
            var issueText = paneIssueCount == 1 ? "1 issue" : $"{paneIssueCount} issues";
            status = pane.IsMissing ? $"{status}. {issueText} in FILES" : $"{status}. {issueText}";
        }

        if (outcome.Results.Any(result => !paneRoots.Contains(result.RootKey) && !result.RootEnumerationSucceeded))
        {
            status += ". Some storage roots were unavailable during the move check";
        }

        if (outcome.UpdatedGenreDiscCount > 0)
        {
            status += $". Updated the genre for {outcome.UpdatedGenreDiscCount} disc(s)";
        }
        if (outcome.RepairGenreDiscCount > 0)
        {
            status += $". {outcome.RepairGenreDiscCount} disc(s) need genre repair";
        }

        return outcome.PublicationWarning is null ? status : $"{status}. {outcome.PublicationWarning}";
    }

    private bool IsCatalogTrackInScope(AudioCatalogTrack track) =>
        IncludesAllGenres
        || string.Equals(track.Genre, scope!.DisplayName, StringComparison.OrdinalIgnoreCase);

    // Builds a confirmation from retained observations before requesting their explicit removal.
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
            operationId => CreateReversePreviewAsync(pane, operationId),
            tierLabels);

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
            try
            {
                await locations.RefreshRecoveryIssuesAsync();
                pane.RecoveryMessage = BuildRecoveryMessage();
            }
            catch (Exception exception)
            {
                var warning = $"The folder recovery status could not be refreshed. {exception.Message}";
                result = result with { SnapshotWarning = result.SnapshotWarning is null
                    ? warning
                    : $"{result.SnapshotWarning} {warning}" };
            }

            pane.StatusText = result.SnapshotWarning is null
                ? result.Summary
                : $"{result.Summary}. {result.SnapshotWarning}";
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
        var running = locations.StartupScanState.IsRunning;
        foreach (var pane in canonicalPanes)
        {
            if (running)
            {
                pane.StatusText = BuildStartupAwareStatus(pane.StatusText);
            }
            else if (latestProjections?.TryGetValue(pane.Key, out var projection) == true)
            {
                pane.StatusText = BuildStartupAwareStatus(projection.StatusText);
            }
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

        if (startupState.Failures.Count < appliedStartupFailureCount)
        {
            appliedStartupFailureCount = 0;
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
        foreach (var failure in startupState.Failures.Skip(appliedStartupFailureCount))
        {
            foreach (var pane in canonicalPanes.Where(candidate =>
                         candidate.RootKeys.Contains(failure.RootKey, StringComparer.OrdinalIgnoreCase)))
            {
                pane.SetLastScanIssues(failure.RootKey,
                    [new AudioLocationScanIssue("StartupScanFailed", failure.RootKey, AudioLocationStatus.UnavailableRoot, failure.Message)]);
            }
        }

        appliedStartupFailureCount = startupState.Failures.Count;
    }

    private string BuildStartupAwareStatus(string baseStatus)
    {
        var startupState = locations.StartupScanState;
        var status = startupState.Phase switch
        {
            AudioLocationStartupScanPhase.Running =>
                $"Startup scan in progress — {startupState.CompletedRootCount} of "
                + $"{startupState.TotalRootCount} roots scanned; showing last-known SQL rows",
            AudioLocationStartupScanPhase.CompletedWithIssues when StartupIssueCount(startupState, locations.Current) is var issues && issues > 0 =>
                $"Startup scan completed with {issues} issue(s); {baseStatus}",
            AudioLocationStartupScanPhase.Cancelled =>
                $"Startup scan cancelled; {baseStatus}",
            AudioLocationStartupScanPhase.Failed =>
                $"Startup scan failed: {startupState.FailureMessage}; {baseStatus}",
            _ => baseStatus
        };
        if (startupState.UpdatedGenreDiscCount > 0)
        {
            status += $". Updated the genre for {startupState.UpdatedGenreDiscCount} disc(s)";
        }
        if (startupState.RepairGenreDiscCount > 0)
        {
            status += $". {startupState.RepairGenreDiscCount} disc(s) need genre repair";
        }
        if (startupState.GenreOutcomeWarning is not null)
        {
            status += $". {startupState.GenreOutcomeWarning}";
        }

        return startupState.SnapshotWarning is null ? status : $"{status}. {startupState.SnapshotWarning}";
    }

    private static int StartupIssueCount(AudioLocationStartupScanState state, AudioLocationSnapshotState snapshot) =>
        state.Failures.Count
        + state.RepairGenreDiscCount
        + (state.GenreOutcomeWarning is null ? 0 : 1)
        + state.Results.Sum(result => result.Issues.Count(issue => AudioStorageMessages.ShouldReportScanIssue(snapshot, result.RootKey, issue)))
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
        string? selectedKey;
        lock (tabStateLock)
        {
            var state = userSettingsStore.LoadUiState();
            selectedKey = state?.FolderTreeSelectedTabKeys is not null
                && state.FolderTreeSelectedTabKeys.TryGetValue(SelectionSettingsKey, out var genreSelectedKey)
                    ? genreSelectedKey
                    : dataScope == LibraryDataScope.New && string.Equals(workspaceKey, "Neoclassical", StringComparison.OrdinalIgnoreCase)
                        ? state?.FolderTreeSelectedTabKey
                        : null;
        }
        return canonicalPanes.FirstOrDefault(pane => string.Equals(
            pane.Key,
            selectedKey,
            StringComparison.OrdinalIgnoreCase));
    }

    // Upgrades old saved tab choices so the current default can be restored consistently.
    private void MigrateStoredTabDefaults()
    {
        if (IncludesAllGenres)
        {
            return;
        }

        lock (tabStateLock)
        {
            MigrateStoredTabDefaultsUnderLock();
        }
    }

    private void MigrateStoredTabDefaultsUnderLock()
    {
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
        if (SelectedPane is not { } pane || pendingStoredPane is not null)
        {
            return;
        }

        // Different genre workspaces share the same saved tab map.
        var selectionKey = SelectionSettingsKey;
        lock (tabStateLock)
        {
            var state = userSettingsStore.LoadUiState() ?? new StoredUiState();
            state.FolderTreeTabDefaultsVersion = CurrentTabDefaultsVersion;
            state.FolderTreeSelectedTabKeys ??= new Dictionary<string, string>(StringComparer.Ordinal);
            state.FolderTreeSelectedTabKeys[selectionKey] = pane.Key;
            if (string.Equals(selectionKey, "Neoclassical", StringComparison.OrdinalIgnoreCase))
            {
                state.FolderTreeSelectedTabKey = pane.Key;
            }
            userSettingsStore.SaveUiState(state);
        }
    }

    private string SelectionSettingsKey => dataScope == LibraryDataScope.New ? workspaceKey : $"{workspaceKey}/{dataScope}";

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

    // Describes one pane's stable key, backing roots, and role so workspace tabs can be reused.
    private sealed record PaneDefinition(
        string Key,
        string ToolTip,
        string? RootKey,
        IReadOnlyCollection<string> RootKeys,
        string ScopeText,
        AudioStorageRootRole? Role);
}
