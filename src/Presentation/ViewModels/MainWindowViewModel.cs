using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Presentation.Commands;
using Cadenza.Presentation.Services;

namespace Cadenza.Presentation.ViewModels;

// Coordinates the browser, editor, and Folder Tree and publishes application-wide command and error state.
public sealed class MainWindowViewModel : ObservableObject
{
    private static readonly LibraryDataScope[] LimitingDataScopes =
    [
        LibraryDataScope.Prime,
        LibraryDataScope.New,
        LibraryDataScope.SecondSort
    ];

    public event EventHandler<EditorBrowserReloadRequest>? EditorBrowserReloadStarting;

    public event EventHandler<EditorBrowserReloadCompletedEventArgs>? EditorBrowserReloadCompleted;

    public event EventHandler? EditorActivationRequested;

    private bool isBusy;
    private string statusMessage = "Ready";
    private string? errorMessage;
    private string? persistentErrors;
    private readonly AudioSourceStartupState? storage;
    private readonly IEditorSelectionChangePrompt editorSelectionChangePrompt;
    private readonly IUserSettingsStore userSettingsStore;
    private readonly ILibraryBackupActions? backupActions;
    private readonly IWorkstationSettingsActions? workstationSettingsActions;
    private readonly IApplicationHelpActions? helpActions;
    private readonly Func<GenreCatalogSnapshot>? getGenres;
    private readonly IGenreManagementActions? genreManagement;
    private readonly AudioLocationPresentationService? audioLocations;
    private readonly IPathRevealService? pathRevealService;
    private readonly IExternalAudioPlayerService? externalAudioPlayerService;
    private readonly HashSet<LibraryDataScope> availableDataScopes;
    private LibraryViewRow? acceptedSelectedRow;
    private IReadOnlyCollection<LibraryViewRow> acceptedSelectedRows = Array.Empty<LibraryViewRow>();
    private int selectedRowChangeVersion;
    private int selectionRestoreDepth;
    private bool isSelectingEditorDiscForNavigation;
    private bool isSelectingSavedEditorRow;
    private bool isOpeningFolderTreeEditor;
    private LibraryDataScope selectedDataScope;
    private GenreCatalogSnapshot currentGenreCatalog;
    private readonly Dictionary<string, FolderTreeWorkspaceViewModel> folderTreeWorkspaces;
    private readonly MainWindowWorkspaceFactory workspaceFactory;
    private FolderTreeWorkspaceViewModel? folderTree;

    // Composes the shell and its workspace factories from individual service dependencies.
    public MainWindowViewModel(
        ICadenzaQueryService queryService,
        ICadenzaEditingService editingService,
        IUserSettingsStore userSettingsStore,
        IEditorSelectionChangePrompt? editorSelectionChangePrompt = null,
        IDeleteConfirmationPrompt? deleteConfirmationPrompt = null,
        IUiRenderScheduler? uiRenderScheduler = null,
        LibraryRowsLoader? rowsLoader = null,
        AudioLocationPresentationService? audioLocations = null,
        IAudioFolderTransformationPlanningService? audioFolderTransformationPlanningService = null,
        IAudioFolderTransformationExecutionService? audioFolderTransformationExecutionService = null,
        IPathRevealService? pathRevealService = null,
        IExternalAudioPlayerService? externalAudioPlayerService = null,
        IManagedNotesService? managedNotesService = null,
        IAudioLocationSnapshotPublisher? audioLocationSnapshotPublisher = null,
        IReadOnlyCollection<LibraryDataScope>? availableDataScopes = null,
        AudioSourceStartupState? storage = null)
        : this(
            queryService,
            userSettingsStore,
            new MainWindowWorkspaceFactory(
                new FolderTreeWorkspaceFactory(
                    userSettingsStore,
                    audioLocations,
                    audioFolderTransformationPlanningService,
                    audioFolderTransformationExecutionService,
                    pathRevealService,
                    externalAudioPlayerService,
                    managedNotesService),
                new DiscEditorWorkspaceFactory(
                    editingService,
                    deleteConfirmationPrompt,
                    audioLocations,
                    pathRevealService)),
            editorSelectionChangePrompt,
            uiRenderScheduler,
            rowsLoader,
            null,
            null,
            null,
            audioLocations,
            pathRevealService,
            externalAudioPlayerService,
            audioLocationSnapshotPublisher,
            availableDataScopes,
            storage)
    {
    }

    // Connects shell commands and shared state to the composed browser, editor, and Folder Tree workspaces.
    public MainWindowViewModel(
        ICadenzaQueryService queryService,
        IUserSettingsStore userSettingsStore,
        MainWindowWorkspaceFactory workspaceFactory,
        IEditorSelectionChangePrompt? editorSelectionChangePrompt = null,
        IUiRenderScheduler? uiRenderScheduler = null,
        LibraryRowsLoader? rowsLoader = null,
        ILibraryBackupActions? backupActions = null,
        IWorkstationSettingsActions? workstationSettingsActions = null,
        IApplicationHelpActions? helpActions = null,
        AudioLocationPresentationService? audioLocations = null,
        IPathRevealService? pathRevealService = null,
        IExternalAudioPlayerService? externalAudioPlayerService = null,
        IAudioLocationSnapshotPublisher? audioLocationSnapshotPublisher = null,
        IReadOnlyCollection<LibraryDataScope>? availableDataScopes = null,
        AudioSourceStartupState? storage = null,
        GenreCatalogSnapshot? catalog = null,
        Func<GenreCatalogSnapshot>? getGenres = null,
        IGenreManagementActions? genreManagement = null)
    {
        this.workspaceFactory = workspaceFactory;
        this.editorSelectionChangePrompt = editorSelectionChangePrompt ?? new DefaultEditorSelectionChangePrompt();
        this.userSettingsStore = userSettingsStore;
        this.backupActions = backupActions;
        this.workstationSettingsActions = workstationSettingsActions;
        this.helpActions = helpActions;
        this.getGenres = getGenres;
        currentGenreCatalog = catalog ?? GenreCatalogSnapshot.Default;
        this.genreManagement = genreManagement;
        this.audioLocations = audioLocations;
        this.storage = storage;
        this.pathRevealService = pathRevealService;
        this.externalAudioPlayerService = externalAudioPlayerService;
        this.availableDataScopes = availableDataScopes is null
            ? Enum.GetValues<LibraryDataScope>().ToHashSet()
            : availableDataScopes
                .Where(Enum.IsDefined)
                .ToHashSet();
        this.availableDataScopes.Add(LibraryDataScope.All);
        if (audioLocationSnapshotPublisher is not null)
        {
            var uiContext = SynchronizationContext.Current;
            audioLocationSnapshotPublisher.PublicationWarning += (_, args) =>
            {
                if (uiContext is not null && uiContext != SynchronizationContext.Current)
                {
                    uiContext.Post(_ => SetErrorMessage(args.Message), null);
                }
                else
                {
                    SetErrorMessage(args.Message);
                }
            };
        }
        TextSize = new TextSizeSettingsViewModel(userSettingsStore);
        InteractionSettings = new LibraryInteractionSettingsViewModel(userSettingsStore, SetErrorMessage);
        selectedDataScope = LoadSelectedDataScope(userSettingsStore);
        if (!this.availableDataScopes.Contains(selectedDataScope))
        {
            selectedDataScope = LibraryDataScope.All;
        }
        rowsLoader ??= new LibraryRowsLoader(
            queryService,
            uiRenderScheduler ?? ImmediateUiRenderScheduler.Instance,
            () => audioLocations?.Current ?? AudioLocationSnapshotState.Empty);
        Browser = new LibraryBrowserViewModel(
            rowsLoader,
            userSettingsStore,
            RunBusyAsync,
            CanRunCommand,
            SetStatusMessage,
            SetErrorMessage,
            selectedDataScope,
            catalog,
            storage?.EffectiveRoots);
        ColumnLayout = new LibraryColumnLayoutViewModel(Browser.SelectedView, userSettingsStore, SetErrorMessage);
        folderTreeWorkspaces = workspaceFactory.CreateFolderTreeWorkspaces(EditFolderTreeCatalogEntryAsync, catalog);
        foreach (var workspace in folderTreeWorkspaces.Values)
        {
            _ = workspace.SetDataScopeAsync(selectedDataScope);
        }
        folderTree = ResolveFolderTreeWorkspace(Browser.SelectedView);
        UpdateFolderTreeActivity(Browser.SelectedView, folderTree);
        Editor = workspaceFactory.CreateEditor(new DiscEditorWorkspaceInteractions(
            RunBusyAsync,
            CanRunCommand,
            Browser.ReloadRowsAsync,
            ReloadRowsAndSelectFromEditorAsync,
            SetStatusMessage,
            Browser.ReloadRowsAfterDeleteAsync,
            GoToCurrentEditorDiscAsync));
        if (catalog is not null)
        {
            Editor.ApplyGenreCatalog(catalog);
        }
        OpenSelectionEditorCommand = new AsyncRelayCommand(
            OpenEditorForSelectedRowsAsync,
            () => CanRunCommand() && !Editor.IsEditorOpen && acceptedSelectedRows.Count > 0);
        SelectPrimeDataScopeCommand = CreateDataScopeCommand(LibraryDataScope.Prime);
        SelectNewDataScopeCommand = CreateDataScopeCommand(LibraryDataScope.New);
        SelectSecondSortDataScopeCommand = CreateDataScopeCommand(LibraryDataScope.SecondSort);
        SelectAllDataScopeCommand = CreateDataScopeCommand(LibraryDataScope.All);
        PlayDiscCommand = new AsyncRelayCommand(PlayDiscAsync, CanPlayDisc);
        CatalogRowDoubleClickCommand = new RelayCommand(
            ExecuteConfiguredCatalogRowDoubleClick,
            CanExecuteConfiguredCatalogRowDoubleClick);
        ListDiscFilesCommand = new AsyncRelayCommand(ListDiscFilesAsync, CanListDiscFiles);
        OpenDiscFolderCommand = new AsyncRelayCommand(OpenDiscFolderAsync, CanOpenDiscFolder);
        ExportLibraryBackupCommand = new AsyncRelayCommand(
            ExportLibraryBackupAsync,
            () => CanRunCommand() && this.backupActions is not null);
        ReplaceLibraryFromBackupCommand = new AsyncRelayCommand(
            ReplaceLibraryFromBackupAsync,
            () => CanRunCommand() && this.backupActions is not null && !Editor.IsEditorOpen);
        ImportNewOrModifiedLibraryBackupCommand = new AsyncRelayCommand(
            ImportNewOrModifiedLibraryBackupAsync,
            () => CanRunCommand() && this.backupActions is not null && !Editor.IsEditorOpen);
        SelectSqlServerCommand = new AsyncRelayCommand(
            SelectSqlServerAsync,
            () => CanRunCommand() && this.workstationSettingsActions is not null);
        ManageGenresCommand = new AsyncRelayCommand(
            ManageGenresAsync,
            () => CanRunCommand() && this.genreManagement is not null,
            exception => SetErrorMessage(exception.Message));
        ShowQuickReferenceCommand = new AsyncRelayCommand(
            ShowQuickReferenceAsync,
            () => CanRunCommand() && this.helpActions is not null);
        OpenUserGuideCommand = new AsyncRelayCommand(
            () => this.helpActions?.OpenUserGuideAsync() ?? Task.CompletedTask,
            () => CanRunCommand() && this.helpActions is not null);
        ShowAboutCommand = new AsyncRelayCommand(
            ShowAboutAsync,
            () => CanRunCommand() && this.helpActions is not null);

        Browser.SelectedViewChanged += OnBrowserSelectedViewChanged;
        Browser.SelectedRowChanged += OnBrowserSelectedRowChanged;
        Editor.PropertyChanged += OnEditorPropertyChanged;
        if (this.audioLocations is not null)
        {
            this.audioLocations.LocationsChanged += OnAudioLocationsChanged;
            this.audioLocations.CatalogGenresChanged += OnCatalogGenresChanged;
        }

        UpdatePersistentErrors();
    }

    public LibraryBrowserViewModel Browser { get; }

    public LibraryDataScope SelectedDataScope
    {
        get => selectedDataScope;
        private set
        {
            if (!SetProperty(ref selectedDataScope, value))
            {
                return;
            }

            OnPropertyChanged(nameof(IsPrimeDataScopeSelected));
            OnPropertyChanged(nameof(IsNewDataScopeSelected));
            OnPropertyChanged(nameof(IsSecondSortDataScopeSelected));
            OnPropertyChanged(nameof(IsAllDataScopeSelected));
        }
    }

    public bool IsPrimeDataScopeSelected => SelectedDataScope == LibraryDataScope.Prime;

    public bool IsNewDataScopeSelected => SelectedDataScope == LibraryDataScope.New;

    public bool IsSecondSortDataScopeSelected => SelectedDataScope == LibraryDataScope.SecondSort;

    public bool IsAllDataScopeSelected => SelectedDataScope == LibraryDataScope.All;

    public AudioTierLabels TierLabels => currentGenreCatalog.TierLabels;

    public bool IsPrimeDataScopeAvailable => availableDataScopes.Contains(LibraryDataScope.Prime);

    public bool IsNewDataScopeAvailable => availableDataScopes.Contains(LibraryDataScope.New);

    public bool IsSecondSortDataScopeAvailable => availableDataScopes.Contains(LibraryDataScope.SecondSort);

    public string? PersistentErrors => persistentErrors;

    public bool HasPersistentErrors => persistentErrors is not null;

    public TextSizeSettingsViewModel TextSize { get; }

    public LibraryInteractionSettingsViewModel InteractionSettings { get; }

    public LibraryColumnLayoutViewModel ColumnLayout { get; }

    public FolderTreeWorkspaceViewModel? FolderTree
    {
        get => folderTree;
        private set => SetProperty(ref folderTree, value);
    }

    public IReadOnlyCollection<FolderTreeWorkspaceViewModel> FolderTreeWorkspaces =>
        folderTreeWorkspaces.Values;

    public event EventHandler? FolderTreeWorkspacesChanged;

    // Refreshes the browser and physical workspaces from the committed catalog and enabled sources.
    public async Task ApplyGenreCatalogAsync(GenreCatalogSnapshot catalog, bool catalogReplaced = false,
        IReadOnlyCollection<AudioStorageRoot>? enabledRoots = null)
    {
        var labelsChanged = catalog.TierLabels != TierLabels;
        var labelsOnly = labelsChanged && !catalogReplaced && catalog.HasSameDefinitions(currentGenreCatalog)
            && catalog.NavigationLayout.SequenceEqual(currentGenreCatalog.NavigationLayout)
            && (enabledRoots is null || Browser.HasSameSourceBindings(enabledRoots));
        currentGenreCatalog = catalog;
        if (labelsChanged)
        {
            OnPropertyChanged(nameof(TierLabels));
            Browser.UpdateTierLabels(TierLabels);
            UpdatePersistentErrors();
        }
        workspaceFactory.UpdateFolderTreeWorkspaces(folderTreeWorkspaces, catalog, EditFolderTreeCatalogEntryAsync);
        if (enabledRoots is not null)
        {
            var scopes = AudioGenreStorageCatalog.GetEnabledDataScopes(enabledRoots);
            if (!availableDataScopes.SetEquals(scopes))
            {
                availableDataScopes.Clear();
                availableDataScopes.UnionWith(scopes);
                OnPropertyChanged(nameof(IsPrimeDataScopeAvailable));
                OnPropertyChanged(nameof(IsNewDataScopeAvailable));
                OnPropertyChanged(nameof(IsSecondSortDataScopeAvailable));
                if (!availableDataScopes.Contains(selectedDataScope))
                {
                    await SelectDataScopeAsync(LibraryDataScope.All);
                }
            }
        }
        foreach (var workspace in folderTreeWorkspaces.Values)
        {
            await workspace.SetDataScopeAsync(selectedDataScope);
        }
        FolderTreeWorkspacesChanged?.Invoke(this, EventArgs.Empty);
        if (labelsOnly)
        {
            return;
        }
        Editor.ApplyGenreCatalog(catalog);
        await Browser.ApplyGenreCatalogAsync(catalog, catalogReplaced, enabledRoots);
        OnBrowserSelectedViewChanged(Browser, Browser.SelectedView);
    }

    public bool IsFolderTreeActive => Browser.IsFolderTreeView && FolderTree is not null;

    public bool IsCatalogViewActive => !IsFolderTreeActive;

    public DiscEditorWorkspaceViewModel Editor { get; }

    public AsyncRelayCommand OpenSelectionEditorCommand { get; }

    public AsyncRelayCommand SelectPrimeDataScopeCommand { get; }

    public AsyncRelayCommand SelectNewDataScopeCommand { get; }

    public AsyncRelayCommand SelectSecondSortDataScopeCommand { get; }

    public AsyncRelayCommand SelectAllDataScopeCommand { get; }

    public AsyncRelayCommand PlayDiscCommand { get; }

    public RelayCommand CatalogRowDoubleClickCommand { get; }

    public AsyncRelayCommand ListDiscFilesCommand { get; }

    public AsyncRelayCommand OpenDiscFolderCommand { get; }

    public AsyncRelayCommand ExportLibraryBackupCommand { get; }

    public AsyncRelayCommand ReplaceLibraryFromBackupCommand { get; }

    public AsyncRelayCommand ImportNewOrModifiedLibraryBackupCommand { get; }

    public AsyncRelayCommand SelectSqlServerCommand { get; }

    public AsyncRelayCommand ManageGenresCommand { get; }

    public AsyncRelayCommand ShowQuickReferenceCommand { get; }

    public AsyncRelayCommand OpenUserGuideCommand { get; }

    public AsyncRelayCommand ShowAboutCommand { get; }

    public bool IsBusy
    {
        get => isBusy;
        private set
        {
            if (SetProperty(ref isBusy, value))
            {
                Browser.RefreshCommands();
                Editor.RefreshCommands();
                OpenSelectionEditorCommand.RaiseCanExecuteChanged();
                SelectPrimeDataScopeCommand.RaiseCanExecuteChanged();
                SelectNewDataScopeCommand.RaiseCanExecuteChanged();
                SelectSecondSortDataScopeCommand.RaiseCanExecuteChanged();
                SelectAllDataScopeCommand.RaiseCanExecuteChanged();
                RefreshCatalogAudioCommands();
                ExportLibraryBackupCommand.RaiseCanExecuteChanged();
                ReplaceLibraryFromBackupCommand.RaiseCanExecuteChanged();
                ImportNewOrModifiedLibraryBackupCommand.RaiseCanExecuteChanged();
                SelectSqlServerCommand.RaiseCanExecuteChanged();
                ManageGenresCommand.RaiseCanExecuteChanged();
                ShowQuickReferenceCommand.RaiseCanExecuteChanged();
                OpenUserGuideCommand.RaiseCanExecuteChanged();
                ShowAboutCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string StatusMessage
    {
        get => statusMessage;
        private set => SetProperty(ref statusMessage, value);
    }

    public string? ErrorMessage
    {
        get => errorMessage;
        private set => SetProperty(ref errorMessage, value);
    }

    // Loads the restored browse view and starts the shared filepath preparation for the active workspace.
    public async Task InitializeAsync()
    {
        await Browser.InitializeAsync();
        if (FolderTree is null)
        {
            StartInitialDataScopeSnapshotLoad();
            return;
        }

        // Folder Tree preparation already publishes the initial snapshot for the catalog.
        StartFolderTreePreparation();
    }

    // Applies an available tier to the browser and Folder Tree while retaining the navigation context.
    public async Task SelectDataScopeAsync(LibraryDataScope scope)
    {
        if (!availableDataScopes.Contains(scope) || SelectedDataScope == scope)
        {
            return;
        }

        SelectedDataScope = scope;
        SaveSelectedDataScope();

        BeginSelectionRestore();
        try
        {
            var folderTreeTasks = folderTreeWorkspaces.Values
                .Select(workspace => workspace.SetDataScopeAsync(scope)).ToArray();
            await Task.WhenAll(
                folderTreeTasks.Append(Browser.SetDataScopeAsync(scope)));
        }
        finally
        {
            EndSelectionRestore();
        }

        acceptedSelectedRow = Browser.SelectedRow;
        SetAcceptedSelectedRows(
            Browser.SelectedRow is null
                ? Array.Empty<LibraryViewRow>()
                : [Browser.SelectedRow]);
        RefreshCatalogAudioCommands();
        UpdateCatalogSelectionStatus(Browser.SelectedRow);
    }

    private AsyncRelayCommand CreateDataScopeCommand(LibraryDataScope scope) =>
        new(
            () => SelectDataScopeAsync(scope),
            () => CanRunCommand() && availableDataScopes.Contains(scope),
            exception => SetErrorMessage($"Could not select the data set: {exception.Message}"));

    // Records the accepted browser selection and refreshes its editor and audio actions.
    public void SelectRows(IReadOnlyCollection<LibraryViewRow> rows)
    {
        SetAcceptedSelectedRows(rows);
        OpenSelectionEditorCommand.RaiseCanExecuteChanged();
        RefreshCatalogAudioCommands();
    }

    // Updates an open, clean selection editor after a deliberate browser selection.
    public async Task SelectRowsAndRefreshSelectionEditorAsync(IReadOnlyCollection<LibraryViewRow> rows)
    {
        if (Browser.IsPublishingScopeRows)
        {
            return;
        }

        SelectRows(rows);

        if (Editor.IsSelectionEditorOpen && !Editor.HasUnsavedChanges)
        {
            await OpenEditorForSelectedRowsAsync();
        }
    }

    // Chooses the editor workflow from the eligible single or multiple saved track rows.
    public Task OpenEditorForSelectedRowsAsync()
    {
        var rows = GetRowsForSelectionEditor(Browser.SelectedRow);

        if (rows.Count == 1)
        {
            Editor.SelectRow(rows.Single());
            return Editor.OpenEditTrackForCurrentSelectionAsync();
        }

        return Editor.OpenEditTrackSelectionAsync(rows);
    }

    // Opens or activates the resolved catalog track using the normal unsaved draft transition.
    private async Task EditFolderTreeCatalogEntryAsync(FolderTreeRowViewModel row)
    {
        if (!CanRunCommand() || isOpeningFolderTreeEditor || audioLocations is null)
        {
            return;
        }

        var resolution = FolderTreeEditorTargetResolver.Resolve(row, audioLocations.Current.CatalogTracks);
        if (resolution?.Track is not { } target)
        {
            if (resolution?.StatusMessage is { } message)
            {
                SetStatusMessage(message);
            }

            return;
        }

        if (Editor.IsEditorOpen && !Editor.IsSelectionEditorOpen
            && Editor.SelectedDisc?.Id == target.DiscId && Editor.SelectedTrack?.Id == target.TrackId)
        {
            EditorActivationRequested?.Invoke(this, EventArgs.Empty);
            return;
        }

        isOpeningFolderTreeEditor = true;
        try
        {
            if (await ResolveEditorSelectionChangeAsync() == EditorSelectionChangeChoice.Cancel)
            {
                return;
            }

            var editorAlreadyOpen = Editor.IsEditorOpen;
            if (await Editor.OpenEditTrackAsync(target.DiscId, target.TrackId))
            {
                if (resolution.StatusMessage is { } message)
                {
                    SetStatusMessage(message);
                }

                if (editorAlreadyOpen)
                {
                    EditorActivationRequested?.Invoke(this, EventArgs.Empty);
                }
            }
        }
        finally
        {
            isOpeningFolderTreeEditor = false;
        }
    }

    // Returns to the Music index at the editor's current disc after resolving pending edits.
    public async Task GoToCurrentEditorDiscAsync()
    {
        var discId = Editor.SelectedDisc?.Id ?? 0;

        if (discId <= 0)
        {
            return;
        }

        if (!await ConfirmEditorExternalCloseAsync())
        {
            return;
        }

        isSelectingEditorDiscForNavigation = true;
        try
        {
            await Browser.SelectFirstDiscRowInMusicIndexAsync(discId);
        }
        finally
        {
            isSelectingEditorDiscForNavigation = false;
        }

        Editor.CloseEditor();
        StatusMessage = Browser.SelectedRow is null
            ? "Disc not found in Music index"
            : $"Selected {Browser.SelectedRow.DiscTitle}";
    }

    private Task SelectSqlServerAsync()
    {
        return workstationSettingsActions?.SelectSqlServerAsync() ?? Task.CompletedTask;
    }

    private Task ShowQuickReferenceAsync()
    {
        return helpActions?.ShowQuickReferenceAsync() ?? Task.CompletedTask;
    }

    private Task ShowAboutAsync()
    {
        return helpActions?.ShowAboutAsync() ?? Task.CompletedTask;
    }

    private Task ExportLibraryBackupAsync()
    {
        return RunBusyAsync(() =>
            backupActions?.ExportLibraryBackupAsync() ?? Task.CompletedTask);
    }

    private Task ReplaceLibraryFromBackupAsync()
    {
        return RunBusyAsync(ReplaceLibraryFromBackupAndReloadAsync);
    }

    private Task ImportNewOrModifiedLibraryBackupAsync()
    {
        return RunBusyAsync(ImportNewOrModifiedLibraryBackupAndReloadAsync);
    }

    private async Task ReplaceLibraryFromBackupAndReloadAsync()
    {
        if (backupActions is null)
        {
            return;
        }

        var previousSnapshotVersion = audioLocations?.ChangeVersion ?? 0;
        if (await backupActions.ReplaceLibraryFromBackupAsync())
        {
            SelectRows(Array.Empty<LibraryViewRow>());
            if (getGenres is not null)
            {
                await ApplyGenreCatalogAsync(getGenres(), catalogReplaced: true,
                    enabledRoots: GetPublishedRootsSince(previousSnapshotVersion));
            }
            else
            {
                await Browser.ReloadRowsAfterCatalogReplacementAsync();
            }
            if (FolderTree is not null)
            {
                await FolderTree.ReloadRowsAsync();
            }
            StatusMessage = "Library replaced from backup";
        }
    }

    private async Task ImportNewOrModifiedLibraryBackupAndReloadAsync()
    {
        if (backupActions is null)
        {
            return;
        }

        var previousSnapshotVersion = audioLocations?.ChangeVersion ?? 0;
        var result = await backupActions.ImportNewOrModifiedLibraryBackupAsync();

        if (result is not null)
        {
            if (result.AddedGenreCount > 0 && getGenres is not null)
            {
                await ApplyGenreCatalogAsync(getGenres(), enabledRoots: GetPublishedRootsSince(previousSnapshotVersion));
            }
            else
            {
                await Browser.ReloadRowsAsync();
            }
            if (FolderTree is not null)
            {
                await FolderTree.ReloadRowsAsync();
            }
            StatusMessage = result.AppliedCount == 0
                ? "No new or modified library data imported"
                : "New or modified library data imported";
        }
    }

    // Resolves dirty editor state before a shell action closes or leaves the draft.
    public async Task<bool> ConfirmEditorExternalCloseAsync()
    {
        if (!Editor.HasUnsavedChanges)
        {
            return true;
        }

        var choice = await editorSelectionChangePrompt.ConfirmSelectionChangeAsync();

        if (choice == EditorSelectionChangeChoice.Cancel)
        {
            return false;
        }

        return choice != EditorSelectionChangeChoice.Save
            || await Editor.SaveCurrentWithoutBrowserReloadAsync();
    }

    // Handles the detached window's close request and preserves the draft if the user cancels or save fails.
    public async Task<bool> ConfirmEditorWindowCloseAsync()
    {
        if (!Editor.HasUnsavedChanges)
        {
            return true;
        }

        var choice = await editorSelectionChangePrompt.ConfirmSelectionChangeAsync();

        if (choice == EditorSelectionChangeChoice.Cancel)
        {
            return false;
        }

        return choice != EditorSelectionChangeChoice.Save
            || await Editor.SaveCurrentAndReloadBrowserSelectionAsync();
    }

    private bool CanRunCommand()
    {
        return !IsBusy;
    }

    private async Task ManageGenresAsync()
    {
        if (genreManagement is null || !await ConfirmEditorWindowCloseAsync())
        {
            return;
        }

        if (Editor.IsEditorOpen)
        {
            Editor.CloseEditor();
        }

        await RunBusyAsync(async () =>
        {
            var previousSnapshotVersion = audioLocations?.ChangeVersion ?? 0;
            if (await genreManagement.ShowManageGenresAsync() is { } saved)
            {
                await ApplyGenreCatalogAsync(saved.Catalog,
                    enabledRoots: saved.EnabledRoots ?? GetPublishedRootsSince(previousSnapshotVersion));
                StatusMessage = "Genre changes saved";
            }
        });
    }

    // A snapshot published before the operation may still describe the previous source configuration.
    private IReadOnlyCollection<AudioStorageRoot>? GetPublishedRootsSince(long version) =>
        audioLocations?.Current is { } current && current.Version > version ? current.Roots : null;

    private async Task PlayDiscAsync()
    {
        var target = ResolvePlayableDiscTarget();
        if (target?.SelectedFilePath is null || externalAudioPlayerService is null)
        {
            SetStatusMessage("Select one catalog row with retained physical files first");
            return;
        }

        try
        {
            var result = await externalAudioPlayerService.PlayFileAsync(target.SelectedFilePath);
            SetStatusMessage(result.Succeeded
                && target.Resolution == CatalogDiscAudioTargetResolution.FirstFileFallback
                    ? $"No confident file match was found; selected the first available file for this disc. {result.Message}"
                    : result.Message);
        }
        catch (Exception exception)
        {
            SetStatusMessage($"The Windows default music player could not be opened: {exception.Message}");
        }
    }

    private bool CanPlayDisc() =>
        IsCatalogViewActive
        && !IsBusy
        && externalAudioPlayerService is not null
        && ResolvePlayableDiscTarget() is not null;

    private bool CanExecuteConfiguredCatalogRowDoubleClick()
    {
        return ResolveConfiguredCatalogRowDoubleClickCommand().CanExecute(null);
    }

    private void ExecuteConfiguredCatalogRowDoubleClick()
    {
        var command = ResolveConfiguredCatalogRowDoubleClickCommand();

        if (command.CanExecute(null))
        {
            command.Execute(null);
        }
    }

    private AsyncRelayCommand ResolveConfiguredCatalogRowDoubleClickCommand()
    {
        return InteractionSettings.DoubleClickAction == CatalogRowDoubleClickAction.OpenInEditor
            ? OpenSelectionEditorCommand
            : PlayDiscCommand;
    }

    private async Task OpenDiscFolderAsync()
    {
        var target = ResolveDiscFolderTarget();
        if (target is null || pathRevealService is null)
        {
            SetStatusMessage("Select one catalog row with a retained disc folder first");
            return;
        }

        try
        {
            var result = await pathRevealService.RevealAsync(new PathRevealTarget(
                target.FolderPath,
                PathRevealTargetKind.Folder));
            SetStatusMessage(result.Message);
        }
        catch (Exception exception)
        {
            SetStatusMessage($"The file manager could not be opened: {exception.Message}");
        }
    }

    private bool CanOpenDiscFolder() =>
        IsCatalogViewActive
        && !IsBusy
        && pathRevealService is not null
        && ResolveDiscFolderTarget() is not null;

    private async Task ListDiscFilesAsync()
    {
        var target = ResolvePlayableDiscTarget(includeSourcesWithoutGenre: true);
        if (target is null)
        {
            SetStatusMessage("Select one catalog row with retained physical files first");
            return;
        }

        var folderTreeView = Browser.ViewOptions.SingleOrDefault(option =>
            string.Equals(option.GenreFilter, target.GenreFilter, StringComparison.OrdinalIgnoreCase)
            && LibraryViewCatalog.IsFolderTreeView(option))
            ?? Browser.ViewOptions.Single(option => option.GenreFilter is null && LibraryViewCatalog.IsFolderTreeView(option));
        if (ResolveFolderTreeWorkspace(folderTreeView) is not { } workspace)
        {
            return;
        }

        Browser.SelectedView = folderTreeView;
        SetStatusMessage($"Opening files for Disc ID {target.DiscIndex:D4}…");
        if (target.SelectedRelativeFilePath is null
            || !await workspace.SelectFileAsync(
                target.RootKey,
                target.DiscId,
                target.RelativeFolderPath,
                target.SelectedRelativeFilePath))
        {
            SetStatusMessage("The disc was found, but its physical file could not be positioned; select the disc and try again");
            return;
        }

        SetStatusMessage($"Showing files for Disc ID {target.DiscIndex:D4}");
    }

    private bool CanListDiscFiles() =>
        IsCatalogViewActive
        && !IsBusy
        && ResolvePlayableDiscTarget(includeSourcesWithoutGenre: true) is not null;

    private CatalogDiscAudioTarget? ResolveDiscFolderTarget() =>
        audioLocations is not null && GetSingleSelectedCatalogRow() is { } row
            ? CatalogDiscAudioTargetResolver.ResolveFolder(
                audioLocations.Current,
                row.DiscId,
                SelectedDataScope)
            : null;

    private CatalogDiscAudioTarget? ResolvePlayableDiscTarget(bool includeSourcesWithoutGenre = false) =>
        audioLocations is not null && GetSingleSelectedCatalogRow() is { } row
            ? CatalogDiscAudioTargetResolver.ResolvePlayable(
                audioLocations.Current,
                row.DiscId,
                row.TrackId,
                SelectedDataScope,
                includeSourcesWithoutGenre)
            : null;

    private LibraryViewRow? GetSingleSelectedCatalogRow() =>
        IsCatalogViewActive && acceptedSelectedRows.Count == 1
            ? acceptedSelectedRows.Single()
            : null;

    private void RefreshCatalogAudioCommands()
    {
        PlayDiscCommand.RaiseCanExecuteChanged();
        ListDiscFilesCommand.RaiseCanExecuteChanged();
        OpenDiscFolderCommand.RaiseCanExecuteChanged();
    }

    private void SetStatusMessage(string message)
    {
        StatusMessage = message;
    }

    private void SetErrorMessage(string message)
    {
        ErrorMessage = message;
    }

    private void OnBrowserSelectedViewChanged(object? sender, LibraryViewOption viewOption)
    {
        var workspace = ResolveFolderTreeWorkspace(viewOption);
        FolderTree = workspace;
        UpdateFolderTreeActivity(viewOption, workspace);
        if (!LibraryViewCatalog.IsFolderTreeView(viewOption))
        {
            ColumnLayout.SelectView(viewOption);
        }

        if (LibraryViewCatalog.IsFolderTreeView(viewOption))
        {
            StartFolderTreePreparation();
        }

        OnPropertyChanged(nameof(IsFolderTreeActive));
        OnPropertyChanged(nameof(IsCatalogViewActive));
        RefreshCatalogAudioCommands();
    }

    private static LibraryDataScope LoadSelectedDataScope(IUserSettingsStore userSettingsStore)
    {
        try
        {
            return LibraryDataScopeSettings.Resolve(userSettingsStore.LoadUiState());
        }
        catch (Exception)
        {
            return LibraryDataScope.All;
        }
    }

    private void SaveSelectedDataScope()
    {
        try
        {
            var state = userSettingsStore.LoadUiState() ?? new StoredUiState();
            LibraryDataScopeSettings.Store(state, SelectedDataScope);
            userSettingsStore.SaveUiState(state);
        }
        catch (Exception exception)
        {
            SetErrorMessage($"Could not save selected data scope: {exception.Message}");
        }
    }

    private async void OnAudioLocationsChanged(object? sender, EventArgs e)
    {
        UpdatePersistentErrors();
        await RefreshCatalogAfterAudioChangeAsync();
    }

    // Combines active storage and repair evidence into persistent application-wide messages.
    private void UpdatePersistentErrors()
    {
        var current = audioLocations?.Current;
        var messages = new List<string>();
        if (AudioStorageMessages.BuildPersistentErrors(storage, current is { Version: > 0 } ? current : null, TierLabels)
            is { } storageErrors)
        {
            messages.Add(storageErrors);
        }

        if (current is not null)
        {
            messages.AddRange(FolderTreeRepairIssueScopes.Summarize(current).Select(scope =>
            {
                var tier = scope.Role is { } role ? TierLabels.For(role) : "ALL";
                return $"File errors in {tier} {scope.Genre}.";
            }));
        }

        var errors = messages.Count == 0 ? null : string.Join(Environment.NewLine, messages);
        if (SetProperty(ref persistentErrors, errors, nameof(PersistentErrors)))
        {
            OnPropertyChanged(nameof(HasPersistentErrors));
        }
    }

    private async void OnCatalogGenresChanged(object? sender, EventArgs e) =>
        await RefreshCatalogAfterAudioChangeAsync(e as CatalogGenreProjectionChangedEventArgs
            ?? new CatalogGenreProjectionChangedEventArgs(null, true));

    // Updates only the views affected by the latest committed filepath or genre evidence.
    private async Task RefreshCatalogAfterAudioChangeAsync(CatalogGenreProjectionChangedEventArgs? genreChange = null)
    {
        RefreshCatalogAudioCommands();
        if (SelectedDataScope == LibraryDataScope.All && genreChange is null)
        {
            return;
        }

        try
        {
            if (genreChange is not null)
            {
                if (!await Browser.ApplyGenreProjectionChangeAsync(genreChange))
                {
                    return;
                }
            }
            else if (!await Browser.RefreshDataScopeMembershipAsync())
            {
                UpdateCatalogSelectionStatus(Browser.SelectedRow);
                return;
            }
        }
        catch (Exception exception)
        {
            SetErrorMessage($"Could not refresh the selected data scope: {exception.Message}");
            return;
        }
        acceptedSelectedRow = Browser.SelectedRow;
        var acceptedIdentities = acceptedSelectedRows
            .Select(row => (row.DiscId, row.TrackId))
            .ToHashSet();
        SetAcceptedSelectedRows(
            acceptedIdentities.Count == 0 && Browser.SelectedRow is not null
                ? [Browser.SelectedRow]
                : Browser.LibraryRows.Where(row => acceptedIdentities.Contains((row.DiscId, row.TrackId))).ToArray());
        OpenSelectionEditorCommand.RaiseCanExecuteChanged();
        UpdateCatalogSelectionStatus(Browser.SelectedRow);
    }

    private void StartFolderTreePreparation()
    {
        var workspace = FolderTree;
        if (workspace is not null)
        {
            _ = PrepareFolderTreeAsync(workspace);
        }
    }

    private void StartInitialDataScopeSnapshotLoad()
    {
        if (SelectedDataScope == LibraryDataScope.All
            || Browser.IsFolderTreeView
            || audioLocations is null
            || audioLocations.Current.LoadedAtUtc != DateTime.MinValue)
        {
            return;
        }

        _ = LoadInitialDataScopeSnapshotAsync();
    }

    private async Task LoadInitialDataScopeSnapshotAsync()
    {
        try
        {
            await Task.Run(() => audioLocations!.LoadSnapshotAsync());
        }
        catch (Exception exception)
        {
            SetErrorMessage($"Could not load filepath data for the selected data set: {exception.Message}");
        }
    }

    private async Task PrepareFolderTreeAsync(FolderTreeWorkspaceViewModel workspace)
    {
        try
        {
            await workspace.EnsurePreparedAsync();
        }
        catch (Exception exception)
        {
            SetErrorMessage($"Could not prepare Folder Tree: {exception.Message}");
        }
    }

    private FolderTreeWorkspaceViewModel? ResolveFolderTreeWorkspace(LibraryViewOption viewOption)
    {
        if (viewOption.GenreFilter is not null
            && folderTreeWorkspaces.TryGetValue(viewOption.GenreFilter, out var workspace))
        {
            return workspace;
        }

        return folderTreeWorkspaces.GetValueOrDefault(
            FolderTreeWorkspaceViewModel.AllMusicWorkspaceKey);
    }

    private void UpdateFolderTreeActivity(
        LibraryViewOption viewOption,
        FolderTreeWorkspaceViewModel? selectedWorkspace)
    {
        var isFolderTreeView = LibraryViewCatalog.IsFolderTreeView(viewOption);
        foreach (var workspace in folderTreeWorkspaces.Values)
        {
            workspace.SetIsActive(
                isFolderTreeView && ReferenceEquals(workspace, selectedWorkspace));
        }
    }

    private void OnEditorPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DiscEditorWorkspaceViewModel.IsEditorOpen))
        {
            OpenSelectionEditorCommand.RaiseCanExecuteChanged();
            ReplaceLibraryFromBackupCommand.RaiseCanExecuteChanged();
            ImportNewOrModifiedLibraryBackupCommand.RaiseCanExecuteChanged();
        }
    }

    private async void OnBrowserSelectedRowChanged(object? sender, LibraryViewRow? row)
    {
        if (IsRestoringSelection || Browser.IsPublishingScopeRows)
        {
            return;
        }

        var changeVersion = ++selectedRowChangeVersion;

        if (isSelectingSavedEditorRow)
        {
            acceptedSelectedRow = row;
            SetAcceptedSelectedRows(row is null ? Array.Empty<LibraryViewRow>() : new[] { row });
            Editor.SelectRow(row);
            OpenSelectionEditorCommand.RaiseCanExecuteChanged();
            return;
        }

        if (isSelectingEditorDiscForNavigation)
        {
            acceptedSelectedRow = row;
            SetAcceptedSelectedRows(row is null ? Array.Empty<LibraryViewRow>() : new[] { row });
            OpenSelectionEditorCommand.RaiseCanExecuteChanged();
            return;
        }

        if (Editor.IsEditorOpen && !HasSameRowIdentity(acceptedSelectedRow, row))
        {
            if (!await ConfirmEditorSelectionChangeAsync(row))
            {
                return;
            }

            if (changeVersion != selectedRowChangeVersion)
            {
                return;
            }
        }

        acceptedSelectedRow = row;
        Editor.SelectRow(row);

        if (!Editor.IsEditorOpen && row is not null)
        {
            UpdateCatalogSelectionStatus(row);
        }
    }

    // Uses retained matching confidence to explain which tier can supply a selected catalog track.
    private void UpdateCatalogSelectionStatus(LibraryViewRow? row)
    {
        if (row is null || Editor.IsEditorOpen)
        {
            return;
        }

        if (SelectedDataScope != LibraryDataScope.All
            && audioLocations is not null
            && row.TrackId is int trackId)
        {
            var snapshot = audioLocations.Current;
            var target = CatalogDiscAudioTargetResolver.ResolvePlayable(
                snapshot,
                row.DiscId,
                trackId,
                SelectedDataScope);
            var noConfidentSelectedTierMatch = target is null
                ? CatalogDiscAudioTargetResolver.DiscSpansActiveStorageRoles(snapshot, row.DiscId)
                : target is
                    {
                        Resolution: CatalogDiscAudioTargetResolution.FirstFileFallback,
                        DiscSpansActiveStorageRoles: true
                    };
            if (noConfidentSelectedTierMatch)
            {
                var otherMatchingTiers = LimitingDataScopes
                    .Where(scope => scope != SelectedDataScope)
                    .Where(scope => CatalogDiscAudioTargetResolver.ResolvePlayable(
                        snapshot,
                        row.DiscId,
                        trackId,
                        scope)?.Resolution == CatalogDiscAudioTargetResolution.CredibleFileMatch)
                    .Select(DataScopeDisplayName)
                    .ToArray();
                var otherTierMessage = otherMatchingTiers.Length switch
                {
                    0 => string.Empty,
                    1 => $". A confident match was found in {otherMatchingTiers[0]}",
                    _ => $". Confident matches were found in {string.Join(" and ", otherMatchingTiers)}"
                };
                StatusMessage = $"This disc spans several tiers; no confident file match for this entry was found in {DataScopeDisplayName(SelectedDataScope)}{otherTierMessage}";
                return;
            }
        }

        StatusMessage = $"Selected {row.DiscTitle}";
    }

    private string DataScopeDisplayName(LibraryDataScope scope) => TierLabels.For(scope);

    private async Task ReloadRowsAndSelectFromEditorAsync(EditorBrowserReloadRequest request)
    {
        isSelectingSavedEditorRow = true;
        EditorBrowserReloadStarting?.Invoke(this, request);
        var restoredTargetRow = false;

        try
        {
            await Browser.ReloadRowsAndSelectAsync(request.DiscId, request.TrackId);
            restoredTargetRow = Browser.SelectedRow is { } row
                && row.DiscId == request.DiscId
                && row.TrackId == request.TrackId;
        }
        finally
        {
            isSelectingSavedEditorRow = false;
            EditorBrowserReloadCompleted?.Invoke(
                this,
                new EditorBrowserReloadCompletedEventArgs(request, restoredTargetRow));
        }
    }

    private async Task<bool> ConfirmEditorSelectionChangeAsync(LibraryViewRow? requestedRow)
    {
        var choice = await ResolveEditorSelectionChangeAsync();
        if (choice == EditorSelectionChangeChoice.Cancel)
        {
            RestoreAcceptedSelection();
            return false;
        }

        await LoadEditorForAcceptedSelectionAsync(choice == EditorSelectionChangeChoice.Save ? Browser.SelectedRow : requestedRow);
        return true;
    }

    private async Task<EditorSelectionChangeChoice> ResolveEditorSelectionChangeAsync()
    {
        if (!Editor.HasUnsavedChanges)
        {
            return EditorSelectionChangeChoice.Discard;
        }

        var choice = await editorSelectionChangePrompt.ConfirmSelectionChangeAsync();
        if (choice == EditorSelectionChangeChoice.Save)
        {
            if (!await Editor.SaveCurrentWithoutBrowserReloadAsync())
            {
                return EditorSelectionChangeChoice.Cancel;
            }

            await Browser.ReloadRowsAsync();
        }

        return choice;
    }

    private async Task LoadEditorForAcceptedSelectionAsync(LibraryViewRow? row)
    {
        if (row is null)
        {
            Editor.SelectRow(null);
            return;
        }

        Editor.SelectRow(row);

        if (row.TrackId is not null)
        {
            if (Editor.IsSelectionEditorOpen)
            {
                await Editor.OpenEditTrackSelectionAsync(GetRowsForSelectionEditor(row));
            }
            else
            {
                await Editor.OpenEditTrackForCurrentSelectionAsync();
            }
        }
    }

    private void RestoreAcceptedSelection()
    {
        BeginSelectionRestore();

        try
        {
            Browser.RestoreSelectedRow(acceptedSelectedRow);
            Editor.SelectRow(acceptedSelectedRow);
        }
        finally
        {
            EndSelectionRestore();
        }
    }

    private bool IsRestoringSelection => selectionRestoreDepth > 0;

    private void BeginSelectionRestore() => selectionRestoreDepth++;

    private void EndSelectionRestore()
    {
        if (selectionRestoreDepth > 0)
        {
            selectionRestoreDepth--;
        }
    }

    private void SetAcceptedSelectedRows(IReadOnlyCollection<LibraryViewRow> rows)
    {
        acceptedSelectedRows = rows
            .Where(row => row.TrackId is not null)
            .DistinctBy(row => row.TrackId!.Value)
            .ToArray();
        RefreshCatalogAudioCommands();
    }

    private IReadOnlyCollection<LibraryViewRow> GetRowsForSelectionEditor(LibraryViewRow? requestedRow)
    {
        if (acceptedSelectedRows.Count == 0)
        {
            return requestedRow is null ? Array.Empty<LibraryViewRow>() : new[] { requestedRow };
        }

        if (requestedRow is null || acceptedSelectedRows.Any(row => HasSameRowIdentity(row, requestedRow)))
        {
            return acceptedSelectedRows;
        }

        return requestedRow.TrackId is null
            ? acceptedSelectedRows
            : new[] { requestedRow };
    }

    private static bool HasSameRowIdentity(LibraryViewRow? left, LibraryViewRow? right)
    {
        if (left is null || right is null)
        {
            return left is null && right is null;
        }

        return left.DiscId == right.DiscId
            && left.TrackId == right.TrackId;
    }

    private async Task RunBusyAsync(Func<Task> action)
    {
        IsBusy = true;
        ErrorMessage = null;

        try
        {
            await action();
        }
        catch (CadenzaValidationException exception)
        {
            ErrorMessage = string.Join(Environment.NewLine, exception.Errors);
        }
        catch (Exception exception)
        {
            ErrorMessage = exception.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
