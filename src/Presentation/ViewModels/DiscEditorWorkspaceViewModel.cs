using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Domain.Enums;
using Cadenza.Presentation.Commands;
using Cadenza.Presentation.Services;

namespace Cadenza.Presentation.ViewModels;

// Owns the detached editor's working drafts, modes, save and delete commands, and browser reload requests.
public sealed class DiscEditorWorkspaceViewModel : ObservableObject
{
    private readonly ICadenzaEditingService editingService;
    private readonly Func<Func<Task>, Task> runBusyAsync;
    private readonly Func<bool> canRunCommand;
    private readonly Func<Task> reloadRowsAsync;
    private readonly Func<EditorBrowserReloadRequest, Task> reloadRowsAndSelectAsync;
    private readonly Func<DeletePlanModel, Task> reloadRowsAfterDeleteAsync;
    private readonly Action<string> setStatusMessage;
    private readonly IDeleteConfirmationPrompt deleteConfirmationPrompt;
    private readonly Func<Task>? goToDiscAsync;
    private readonly AudioLocationPresentationService? audioLocations;
    private readonly IPathRevealService? pathRevealService;
    private LibraryViewRow? selectedRow;
    private DiscEditViewModel? selectedDisc;
    private TrackEditViewModel? selectedTrack;
    private DiscEditorModel? baselineDisc;
    private TrackEditorModel? baselineTrack;
    private Guid? newDiscPortableId;
    private Guid? newTrackPortableId;
    private PendingEditorInsert? pendingInsert;
    private bool isSubmittingInsert;
    private IReadOnlyCollection<int> selectedTrackIds = Array.Empty<int>();
    private IReadOnlyCollection<int> selectedDiscIds = Array.Empty<int>();
    private readonly EditorLookupSuggestionsViewModel lookupSuggestions;
    private HashSet<string> saveValidationFields = new(StringComparer.Ordinal);
    private EditorMode editorMode = EditorMode.NewDisc;
    private int singleTrackLoadVersion;
    private int selectionEditLoadVersion;
    private int editorCloseVersion;
    private int editorLookupLoadVersion;
    private CancellationTokenSource? editorLookupCancellation;
    private bool isDiscEditingEnabled = true;
    private bool isDiscIndexEditingEnabled;
    private bool isEditorOpen;
    private string discFilePaths = "unknown";
    private string fileLocationStatus = "unknown";
    private IReadOnlyCollection<DiscFileLocationViewModel> discFileLocations = [];

    // Connects editor workflows to application editing, confirmation, and the shell's busy and selection services.
    public DiscEditorWorkspaceViewModel(
        ICadenzaEditingService editingService,
        Func<Func<Task>, Task> runBusyAsync,
        Func<bool> canRunCommand,
        Func<Task> reloadRowsAsync,
        Func<EditorBrowserReloadRequest, Task> reloadRowsAndSelectAsync,
        Action<string> setStatusMessage,
        IDeleteConfirmationPrompt? deleteConfirmationPrompt = null,
        Func<DeletePlanModel, Task>? reloadRowsAfterDeleteAsync = null,
        Func<Task>? goToDiscAsync = null,
        AudioLocationPresentationService? audioLocations = null,
        IPathRevealService? pathRevealService = null)
    {
        this.editingService = editingService;
        this.runBusyAsync = runBusyAsync;
        this.canRunCommand = canRunCommand;
        this.reloadRowsAsync = reloadRowsAsync;
        this.reloadRowsAndSelectAsync = reloadRowsAndSelectAsync;
        this.reloadRowsAfterDeleteAsync = reloadRowsAfterDeleteAsync ?? (_ => reloadRowsAsync());
        this.setStatusMessage = setStatusMessage;
        this.deleteConfirmationPrompt = deleteConfirmationPrompt ?? new DefaultDeleteConfirmationPrompt();
        this.goToDiscAsync = goToDiscAsync;
        this.audioLocations = audioLocations;
        this.pathRevealService = pathRevealService;

        DiscQualities = new[] { string.Empty }
            .Concat(Enum.GetNames<DiscQuality>().Where(name => name != nameof(DiscQuality.Unknown)))
            .ToArray();
        DiscMediaValues = ["CD", "blu-ray", "file"];
        DiscFileFormats = [string.Empty, "Lossless", "Lossy"];
        FileSampleRates = CadenzaFieldRules.FileSampleRates;
        FileBitDepths = CadenzaFieldRules.FileBitDepths;
        FileCodecs = CadenzaFieldRules.FileCodecs;
        FileBitRates = CadenzaFieldRules.FileBitRates;
        TrackGenres = EnumDisplay.TrackGenreDisplayNames();
        lookupSuggestions = new EditorLookupSuggestionsViewModel(
            DiscQualities,
            FileSampleRates,
            FileBitDepths,
            FileCodecs,
            FileBitRates);
        lookupSuggestions.PropertyChanged += (_, args) => OnPropertyChanged(args.PropertyName);

        StartNewDiscCommand = new AsyncRelayCommand(OpenNewDiscAsync, () => canRunCommand() && !IsEditorOpen);
        StartNewTrackCommand = new AsyncRelayCommand(
            OpenNewTrackAsync,
            () => canRunCommand() && !IsEditorOpen && selectedRow is not null);
        EditSelectionCommand = new AsyncRelayCommand(
            OpenEditTrackForCurrentSelectionAsync,
            () => canRunCommand() && !IsEditorOpen && selectedRow?.TrackId is not null);
        SaveCommand = new AsyncRelayCommand(SaveAndCloseAsync, CanSave);
        NewMusicCommand = new AsyncRelayCommand(SaveAndStartNextTrackAsync, CanSave);
        NewDiscCommand = new AsyncRelayCommand(SaveAndStartNewDiscAsync, CanSave);
        EditDiscCommand = new AsyncRelayCommand(
            EnableDiscEditingAsync, () => CanSave() && CanEditFields && !IsDiscEditable);
        EditDiscIndexCommand = new AsyncRelayCommand(
            EnableDiscIndexEditingAsync,
            () => CanSave()
                && editorMode is EditorMode.EditTrack or EditorMode.EditSelection
                && !IsDiscIndexEditable);
        DeleteTrackCommand = new AsyncRelayCommand(DeleteCurrentTracksAsync, CanDeleteTrack);
        GoToDiscCommand = new AsyncRelayCommand(
            () => this.goToDiscAsync?.Invoke() ?? Task.CompletedTask,
            () => canRunCommand() && CanGoToDisc);
        RefreshFilepathsCommand = new AsyncRelayCommand(
            RefreshFilepathsAsync,
            () => canRunCommand() && CanRefreshFilepaths);

        if (audioLocations is not null)
        {
            audioLocations.LocationsChanged += HandleAudioLocationsChanged;
            audioLocations.StartupScanStateChanged += HandleAudioLocationStartupScanStateChanged;
        }
    }

    public IReadOnlyCollection<string> DiscQualities { get; }

    public IReadOnlyCollection<string> DiscMediaValues { get; }

    public IReadOnlyCollection<string> DiscFileFormats { get; }

    public IReadOnlyCollection<string> FileSampleRates { get; }

    public IReadOnlyCollection<string> FileBitDepths { get; }

    public IReadOnlyCollection<string> FileCodecs { get; }

    public IReadOnlyCollection<string> FileBitRates { get; }

    public IReadOnlyCollection<string> TrackGenres { get; private set; }

    // Replaces choices before a new draft is opened, so WPF cannot write a removed selection back to the old draft.
    public void ApplyGenreCatalog(GenreCatalogSnapshot catalog)
    {
        if (IsEditorOpen)
        {
            return;
        }

        TrackGenres = catalog.Active.Select(genre => genre.Name).Order(StringComparer.CurrentCultureIgnoreCase).ToArray();
        OnPropertyChanged(nameof(TrackGenres));
    }

    public IReadOnlyCollection<EditorLookupValue> ComposerLookupValues => lookupSuggestions.ComposerLookupValues;

    public IReadOnlyCollection<string> ConductorLookupValues => lookupSuggestions.ConductorLookupValues;

    public IReadOnlyCollection<string> OrchestraLookupValues => lookupSuggestions.OrchestraLookupValues;

    public IReadOnlyCollection<string> PerformerLookupValues => lookupSuggestions.PerformerLookupValues;

    public IReadOnlyCollection<string> LabelLookupValues => lookupSuggestions.LabelLookupValues;

    public AsyncRelayCommand StartNewDiscCommand { get; }

    public AsyncRelayCommand StartNewTrackCommand { get; }

    public AsyncRelayCommand EditSelectionCommand { get; }

    public AsyncRelayCommand SaveCommand { get; }

    public AsyncRelayCommand NewMusicCommand { get; }

    public AsyncRelayCommand NewDiscCommand { get; }

    public AsyncRelayCommand EditDiscCommand { get; }

    public AsyncRelayCommand EditDiscIndexCommand { get; }

    public AsyncRelayCommand DeleteTrackCommand { get; }

    public AsyncRelayCommand GoToDiscCommand { get; }

    public AsyncRelayCommand RefreshFilepathsCommand { get; }

    public string DiscFilePaths
    {
        get => discFilePaths;
        private set => SetProperty(ref discFilePaths, value);
    }

    public string FileLocationStatus
    {
        get => fileLocationStatus;
        private set => SetProperty(ref fileLocationStatus, value);
    }

    public DiscEditViewModel? SelectedDisc
    {
        get => selectedDisc;
        private set
        {
            var previousDisc = selectedDisc;

            if (previousDisc is not null)
            {
                previousDisc.PropertyChanged -= OnSelectedDiscPropertyChanged;
            }

            if (SetProperty(ref selectedDisc, value))
            {
                if (selectedDisc is not null)
                {
                    selectedDisc.PropertyChanged += OnSelectedDiscPropertyChanged;
                }

                RefreshCommands();
                OnPropertyChanged(nameof(CanGoToDisc));
                return;
            }

            if (previousDisc is not null)
            {
                previousDisc.PropertyChanged += OnSelectedDiscPropertyChanged;
            }
        }
    }

    public IReadOnlyCollection<EditorLookupValue> FiledUnderSuggestions => lookupSuggestions.FiledUnderSuggestions;

    public IReadOnlyCollection<EditorLookupValue> ComposerSuggestions => lookupSuggestions.ComposerSuggestions;

    public IReadOnlyCollection<string> LabelSuggestions => lookupSuggestions.LabelSuggestions;

    public IReadOnlyCollection<string> SoundQualitySuggestions => lookupSuggestions.SoundQualitySuggestions;

    public IReadOnlyCollection<string> FileSampleRateSuggestions => lookupSuggestions.FileSampleRateSuggestions;

    public IReadOnlyCollection<string> FileBitDepthSuggestions => lookupSuggestions.FileBitDepthSuggestions;

    public IReadOnlyCollection<string> FileCodecSuggestions => lookupSuggestions.FileCodecSuggestions;

    public IReadOnlyCollection<string> FileBitRateSuggestions => lookupSuggestions.FileBitRateSuggestions;

    public IReadOnlyCollection<string> ConductorSuggestions => lookupSuggestions.ConductorSuggestions;

    public IReadOnlyCollection<string> OrchestraSuggestions => lookupSuggestions.OrchestraSuggestions;

    // Updates only the active field's suggestions for the editor's typed input.
    public int UpdateLookupSuggestions(EditorLookupField field, string typedText)
    {
        return lookupSuggestions.Update(field, typedText);
    }

    // Restores the full suggestions for the field when its typed filter ends.
    public void ResetLookupSuggestions(EditorLookupField field)
    {
        lookupSuggestions.Reset(field);
    }

    public TrackEditViewModel? SelectedTrack
    {
        get => selectedTrack;
        private set
        {
            var previousTrack = selectedTrack;

            if (previousTrack is not null)
            {
                previousTrack.PropertyChanged -= OnSelectedTrackPropertyChanged;
            }

            if (SetProperty(ref selectedTrack, value))
            {
                if (selectedTrack is not null)
                {
                    selectedTrack.PropertyChanged += OnSelectedTrackPropertyChanged;
                }

                RefreshCommands();
                return;
            }

            if (previousTrack is not null)
            {
                previousTrack.PropertyChanged += OnSelectedTrackPropertyChanged;
            }
        }
    }

    public string ModeTitle => editorMode switch
    {
        EditorMode.NewDisc => "New disc",
        EditorMode.NewTrack => "New Music",
        EditorMode.EditTrack => "Edit Music",
        EditorMode.EditSelection => "Edit Selection",
        _ => "Music"
    };

    public string EditorStatusText => editorMode switch
    {
        _ when pendingInsert is not null => "Save unconfirmed. Save again to check the same entry.",
        EditorMode.NewDisc => "New disc (unsaved)",
        EditorMode.NewTrack => "New track (unsaved)",
        EditorMode.EditTrack => "Editing track",
        EditorMode.EditSelection when selectedTrackIds.Count == 1 => "Editing track",
        EditorMode.EditSelection when selectedDiscIds.Count == 1 => $"Editing {selectedTrackIds.Count} tracks on 1 disc",
        EditorMode.EditSelection => $"Editing {selectedTrackIds.Count} tracks across {selectedDiscIds.Count} discs",
        _ => string.Empty
    };

    public bool IsEditorStatusWarning => editorMode is EditorMode.NewDisc or EditorMode.NewTrack;

    public bool CanEditFields => pendingInsert is null && !isSubmittingInsert;

    public bool HasDiscTitleValidationError => saveValidationFields.Contains(DiscEditorValidationFields.DiscTitle);

    public bool HasDiscIndexValidationError => saveValidationFields.Contains(DiscEditorValidationFields.DiscIndex);

    public bool HasDiscMediaValidationError => saveValidationFields.Contains(DiscEditorValidationFields.DiscMedia);

    public bool HasDiscLabelValidationError => saveValidationFields.Contains(DiscEditorValidationFields.DiscLabel);

    public bool HasDiscQualityValidationError => saveValidationFields.Contains(DiscEditorValidationFields.DiscQuality);

    public bool HasTrackGenreValidationError => saveValidationFields.Contains(DiscEditorValidationFields.TrackGenre);

    public bool HasTrackComposerValidationError => saveValidationFields.Contains(DiscEditorValidationFields.TrackComposer);

    public bool HasTrackTitleValidationError => saveValidationFields.Contains(DiscEditorValidationFields.TrackTitle);

    public bool HasTrackOpusValidationError => saveValidationFields.Contains(DiscEditorValidationFields.TrackOpus);

    public bool HasTrackConductorValidationError => saveValidationFields.Contains(DiscEditorValidationFields.TrackConductor);

    public bool HasTrackOrchestraValidationError => saveValidationFields.Contains(DiscEditorValidationFields.TrackOrchestra);

    public bool HasDiscFiledUnderValidationError => saveValidationFields.Contains(DiscEditorValidationFields.DiscFiledUnder);

    public bool HasDiscFileFormatValidationError => saveValidationFields.Contains(DiscEditorValidationFields.DiscFileFormat);

    public bool HasDiscFileSampleRateValidationError => saveValidationFields.Contains(DiscEditorValidationFields.DiscFileSampleRate);

    public bool HasDiscFileBitDepthValidationError => saveValidationFields.Contains(DiscEditorValidationFields.DiscFileBitDepth);

    public bool HasDiscFileCodecValidationError => saveValidationFields.Contains(DiscEditorValidationFields.DiscFileCodec);

    public bool HasDiscFileBitRateValidationError => saveValidationFields.Contains(DiscEditorValidationFields.DiscFileBitRate);

    public bool HasTrackPerformedByValidationError => saveValidationFields.Contains(DiscEditorValidationFields.TrackPerformedBy);

    public bool IsDiscEditable => isDiscEditingEnabled;

    public bool IsDiscIndexVisible => editorMode != EditorMode.NewDisc;

    public bool IsDiscIndexEditable => IsDiscIndexVisible && isDiscIndexEditingEnabled;

    public bool IsDiscIndexReadOnly => IsDiscIndexVisible && !IsDiscIndexEditable;

    public bool IsTrackTitleVisible => editorMode != EditorMode.EditSelection;

    public bool IsOpusVisible => editorMode != EditorMode.EditSelection;

    public bool ShouldFocusDiscTitle => editorMode == EditorMode.NewDisc
        || editorMode == EditorMode.EditTrack && IsDiscEditable;

    public bool ShouldFocusTrackTitle => editorMode != EditorMode.NewDisc
        && editorMode != EditorMode.EditSelection
        && !IsDiscEditable;

    public bool ShouldFocusDiscIndex => IsDiscIndexEditable;

    public bool IsSelectionEditorOpen => IsEditorOpen && editorMode == EditorMode.EditSelection;

    public bool CanGoToDisc => IsEditorOpen
        && SelectedDisc?.Id > 0
        && goToDiscAsync is not null;

    public int EditorSessionVersion => editorCloseVersion;

    public int? ViewportFollowSourceDiscId
    {
        get
        {
            if (!IsEditorOpen)
            {
                return null;
            }

            if (editorMode == EditorMode.EditSelection)
            {
                return selectedDiscIds.Distinct().Take(2).ToArray() is [var discId]
                    ? discId
                    : null;
            }

            return editorMode == EditorMode.NewDisc
                ? selectedRow?.DiscId
                : SelectedDisc?.Id;
        }
    }

    public bool CanRefreshFilepaths => IsEditorOpen
        && audioLocations is not null
        && !audioLocations.StartupScanState.IsRunning
        && GetDisplayedDiscIds().Count == 1
        && baselineDisc is not null
        && SelectedDisc?.DiscIndexText == DiscIndexToText(baselineDisc.DiscIndex);

    public bool IsEditorOpen
    {
        get => isEditorOpen;
        private set
        {
            if (SetProperty(ref isEditorOpen, value))
            {
                OnPropertyChanged(nameof(IsSelectionEditorOpen));
                OnPropertyChanged(nameof(CanGoToDisc));
                OnPropertyChanged(nameof(CanRefreshFilepaths));
                RefreshCommands();
            }
        }
    }

    public bool HasUnsavedChanges => IsEditorOpen
        && SelectedDisc is not null
        && SelectedTrack is not null
        && (pendingInsert is not null
            || (editorMode == EditorMode.EditSelection
                ? HasSelectionEditChanges()
                : !DiscEquals(SelectedDisc.ToModel(), baselineDisc)
                    || !TrackEquals(SelectedTrack.ToModel(), baselineTrack)));

    // Remembers the browser row used by editor commands and invalidates loads for the previous selection.
    public void SelectRow(LibraryViewRow? row)
    {
        selectedRow = row;
        singleTrackLoadVersion++;
        StartNewTrackCommand.RaiseCanExecuteChanged();
        EditSelectionCommand.RaiseCanExecuteChanged();
    }

    // Ends the editor session and invalidates any lookup or selection load still pending.
    public void CloseEditor()
    {
        editorCloseVersion++;
        singleTrackLoadVersion++;
        selectionEditLoadVersion++;
        CancelEditorLookupLoad();
        ClearSaveValidationFields();
        IsEditorOpen = false;
        SelectedDisc = null;
        SelectedTrack = null;
        baselineDisc = null;
        baselineTrack = null;
        SetInsertState(submitting: false, pending: null);
        selectedTrackIds = Array.Empty<int>();
        selectedDiscIds = Array.Empty<int>();
        ApplyAudioLocationDisplay(AudioDiscLocationDisplay.Unknown());
    }

    // Rechecks editor actions after the shell's working or selection state changes.
    public void RefreshCommands()
    {
        StartNewDiscCommand.RaiseCanExecuteChanged();
        StartNewTrackCommand.RaiseCanExecuteChanged();
        EditSelectionCommand.RaiseCanExecuteChanged();
        SaveCommand.RaiseCanExecuteChanged();
        NewMusicCommand.RaiseCanExecuteChanged();
        NewDiscCommand.RaiseCanExecuteChanged();
        EditDiscCommand.RaiseCanExecuteChanged();
        EditDiscIndexCommand.RaiseCanExecuteChanged();
        DeleteTrackCommand.RaiseCanExecuteChanged();
        GoToDiscCommand.RaiseCanExecuteChanged();
        RefreshFilepathsCommand.RaiseCanExecuteChanged();
    }

    // Opens the saved track from the current browser selection when it represents a track row.
    public Task OpenEditTrackForCurrentSelectionAsync()
    {
        return selectedRow?.TrackId is int trackId
            ? OpenEditTrackAsync(selectedRow.DiscId, trackId)
            : Task.CompletedTask;
    }

    // Builds a draft for the editable fields common to the selected tracks and their discs.
    public async Task OpenEditTrackSelectionAsync(IReadOnlyCollection<LibraryViewRow> rows)
    {
        var loadVersion = ++selectionEditLoadVersion;
        var selectedRows = rows
            .Where(row => row.TrackId is not null)
            .DistinctBy(row => row.TrackId!.Value)
            .ToArray();

        if (selectedRows.Length == 0)
        {
            return;
        }

        IReadOnlyCollection<DiscEditViewModel> discs = Array.Empty<DiscEditViewModel>();

        await runBusyAsync(async () =>
        {
            var loadedDiscs = new List<DiscEditViewModel>();

            foreach (var discId in selectedRows.Select(row => row.DiscId).Distinct())
            {
                var disc = await editingService.GetDiscForEditingAsync(discId);

                if (disc is not null)
                {
                    loadedDiscs.Add(new DiscEditViewModel(disc));
                }
            }

            discs = loadedDiscs;
        });

        var selectedTracks = selectedRows
            .Select(row => discs
                .SelectMany(disc => disc.Tracks)
                .SingleOrDefault(track => track.Id == row.TrackId))
            .Where(track => track is not null)
            .Cast<TrackEditViewModel>()
            .ToArray();

        if (selectedTracks.Length == 0)
        {
            return;
        }

        if (loadVersion != selectionEditLoadVersion)
        {
            return;
        }

        selectedTrackIds = selectedTracks.Select(track => track.Id).ToArray();
        selectedDiscIds = selectedTracks.Select(track => track.DiscId).Distinct().ToArray();
        SetEditorState(
            EditorMode.EditSelection,
            CreateSelectionDisc(discs),
            CreateSelectionTrack(selectedTracks));
    }

    // Saves a draft during a selection transition while the caller owns subsequent browser navigation.
    public async Task<bool> SaveCurrentWithoutBrowserReloadAsync()
    {
        return await SaveCurrentAsync() is not null;
    }

    // Saves and sends the final row identity back to the browser only for the active editor session.
    public async Task<bool> SaveCurrentAndReloadBrowserSelectionAsync()
    {
        var savedMode = editorMode;
        var savedSessionVersion = editorCloseVersion;
        var identity = await SaveCurrentAsync();

        if (identity is null)
        {
            return false;
        }

        await reloadRowsAndSelectAsync(CreateBrowserReloadRequest(
            identity,
            savedMode,
            savedSessionVersion));
        return true;
    }

    private bool CanSave()
    {
        return canRunCommand() && IsEditorOpen && SelectedDisc is not null && SelectedTrack is not null;
    }

    private bool CanDeleteTrack()
    {
        return canRunCommand()
            && IsEditorOpen
            && (editorMode == EditorMode.EditTrack || editorMode == EditorMode.EditSelection)
            && GetTrackIdsForDeletion().Count > 0;
    }

    private async Task OpenNewDiscAsync()
    {
        var template = selectedRow is null
            ? null
            : await LoadDiscTemplateAsync(selectedRow.DiscId);
        var templateTrack = FindTemplateTrack(template, selectedRow?.TrackId);

        SetEditorState(
            EditorMode.NewDisc,
            CreateNewDisc(template, templateTrack),
            CreateNewTrack(
                templateTrack,
                discId: 0,
                clearTitle: false,
                clearOpus: true,
                clearNotes: true));
    }

    private async Task OpenNewTrackAsync()
    {
        if (selectedRow is null)
        {
            return;
        }

        await OpenNewTrackForDiscAsync(selectedRow.DiscId, selectedRow.TrackId, clearTitle: false, clearOpus: true);
    }

    // Loads edit data for a saved track and publishes the result only if that request is still current.
    internal async Task<bool> OpenEditTrackAsync(int discId, int trackId)
    {
        var loadVersion = ++singleTrackLoadVersion;
        var disc = await LoadDiscTemplateAsync(discId);
        var track = FindTemplateTrack(disc, trackId);

        if (disc is null || track is null || loadVersion != singleTrackLoadVersion)
        {
            return false;
        }

        SetEditorState(EditorMode.EditTrack, disc, new TrackEditViewModel(track.ToModel()));
        return true;
    }

    private async Task OpenNewTrackForDiscAsync(int discId, int? trackId, bool clearTitle, bool clearOpus)
    {
        var loadVersion = ++singleTrackLoadVersion;
        var disc = await LoadDiscTemplateAsync(discId);
        var templateTrack = FindTemplateTrack(disc, trackId);

        if (disc is null || loadVersion != singleTrackLoadVersion)
        {
            return;
        }

        SetEditorState(
            EditorMode.NewTrack,
            disc,
            CreateNewTrack(templateTrack, disc.Id, clearTitle, clearOpus, clearNotes: false));
    }

    private async Task<DiscEditViewModel?> LoadDiscTemplateAsync(int discId)
    {
        DiscEditViewModel? result = null;

        await runBusyAsync(async () =>
        {
            var disc = await editingService.GetDiscForEditingAsync(discId);
            result = disc is null ? null : new DiscEditViewModel(disc);
        });

        return result;
    }

    private static TrackEditViewModel? FindTemplateTrack(DiscEditViewModel? disc, int? trackId)
    {
        if (disc is null)
        {
            return null;
        }

        return trackId is null
            ? disc.Tracks.FirstOrDefault()
            : disc.Tracks.FirstOrDefault(track => track.Id == trackId) ?? disc.Tracks.FirstOrDefault();
    }

    // Changes the active draft and subscriptions as one context transition before loading new suggestions.
    private void SetEditorState(EditorMode mode, DiscEditViewModel disc, TrackEditViewModel track)
    {
        editorMode = mode;
        newDiscPortableId = mode == EditorMode.NewDisc ? Guid.NewGuid() : null;
        newTrackPortableId = mode is EditorMode.NewDisc or EditorMode.NewTrack ? Guid.NewGuid() : null;
        SetInsertState(submitting: false, pending: null);
        isDiscEditingEnabled = mode is EditorMode.NewDisc or EditorMode.EditSelection;
        isDiscIndexEditingEnabled = false;
        OnPropertyChanged(nameof(ModeTitle));
        OnPropertyChanged(nameof(IsDiscEditable));
        OnPropertyChanged(nameof(IsDiscIndexVisible));
        OnPropertyChanged(nameof(IsDiscIndexEditable));
        OnPropertyChanged(nameof(IsDiscIndexReadOnly));
        OnPropertyChanged(nameof(IsTrackTitleVisible));
        OnPropertyChanged(nameof(IsOpusVisible));
        OnPropertyChanged(nameof(ShouldFocusDiscTitle));
        OnPropertyChanged(nameof(ShouldFocusTrackTitle));
        OnPropertyChanged(nameof(ShouldFocusDiscIndex));
        OnPropertyChanged(nameof(IsSelectionEditorOpen));
        OnPropertyChanged(nameof(EditorStatusText));
        OnPropertyChanged(nameof(IsEditorStatusWarning));
        SelectedDisc = disc;
        SelectedTrack = track;
        baselineDisc = disc.ToModel();
        baselineTrack = track.ToModel();
        UpdateAudioLocationDisplay();
        OnPropertyChanged(nameof(CanRefreshFilepaths));
        ClearSaveValidationFields();
        IsEditorOpen = true;
        RefreshCommands();
        setStatusMessage($"{ModeTitle}: {disc.Title}");
        StartEditorLookupLoad(track.Genre);
    }

    private async Task RefreshFilepathsAsync()
    {
        if (audioLocations is null)
        {
            return;
        }

        var discIds = GetDisplayedDiscIds();
        var discs = audioLocations.Current.CatalogTracks
            .Where(track => discIds.Contains(track.DiscId))
            .DistinctBy(track => track.DiscId)
            .Select(track => new AudioCatalogDiscIdentity(track.DiscId, track.DiscIndex))
            .ToArray();
        if (discs.Length == 0)
        {
            return;
        }

        await runBusyAsync(async () =>
        {
            setStatusMessage("Refreshing filepaths…");
            var result = await audioLocations.RefreshAsync(
                discs,
                rootKeys: null,
                AudioLocationScanScope.Selected);
            UpdateAudioLocationDisplay();
            var status = result.Interruption
                ?? $"Filepath refresh complete: {result.AudioFilesFound} audio files, {result.IssueCount} issues";
            if (result.UpdatedGenreDiscCount > 0)
            {
                status += $". Updated the genre for {result.UpdatedGenreDiscCount} disc(s)";
            }
            if (result.RepairGenreDiscCount > 0)
            {
                status += $". {result.RepairGenreDiscCount} disc(s) need genre repair";
            }

            setStatusMessage(result.PublicationWarning is null ? status : $"{status}. {result.PublicationWarning}");
        });
    }

    public IReadOnlyCollection<DiscFileLocationViewModel> DiscFileLocations
    {
        get => discFileLocations;
        private set => SetProperty(ref discFileLocations, value);
    }

    private IReadOnlyCollection<int> GetDisplayedDiscIds()
    {
        if (editorMode == EditorMode.EditSelection)
        {
            return selectedDiscIds.Where(discId => discId > 0).Distinct().ToArray();
        }

        return SelectedDisc?.Id > 0 ? [SelectedDisc.Id] : [];
    }

    private IReadOnlyCollection<int> GetDisplayedTrackIds()
    {
        if (editorMode == EditorMode.EditSelection)
        {
            return selectedTrackIds.Where(trackId => trackId > 0).Distinct().ToArray();
        }

        return SelectedTrack?.Id > 0 ? [SelectedTrack.Id] : [];
    }

    private void UpdateAudioLocationDisplay()
    {
        var display = audioLocations?.ResolveDiscLocations(GetDisplayedDiscIds())
            ?? AudioDiscLocationDisplay.Unknown();
        ApplyAudioLocationDisplay(display);
    }

    private void ApplyAudioLocationDisplay(AudioDiscLocationDisplay display)
    {
        DiscFilePaths = display.DiscFilePaths;
        FileLocationStatus = display.Status;
        if (DiscFileLocations.Select(location => location.DisplayItem).SequenceEqual(display.Locations))
        {
            return;
        }

        DiscFileLocations = display.Locations
            .Select(location => new DiscFileLocationViewModel(
                location,
                pathRevealService,
                result =>
                {
                    FileLocationStatus = result.Message;
                    setStatusMessage(result.Message);
                }))
            .ToArray();
    }

    private void HandleAudioLocationsChanged(object? sender, EventArgs e)
    {
        if (IsEditorOpen)
        {
            UpdateAudioLocationDisplay();
            RebaseCatalogGenre();
        }
    }

    private void RebaseCatalogGenre()
    {
        if (audioLocations is null || SelectedTrack is null || baselineTrack is null
            || editorMode is not (EditorMode.EditTrack or EditorMode.EditSelection))
        {
            return;
        }

        var trackIds = GetDisplayedTrackIds().ToHashSet();
        var catalogTracks = audioLocations.Current.CatalogTracks.Where(track => trackIds.Contains(track.TrackId)).ToArray();
        if (catalogTracks.Length == 0 || catalogTracks.Length != trackIds.Count)
        {
            return;
        }

        var genre = CommonText(catalogTracks.Select(track => track.Genre));
        var wasEdited = SelectedTrack.Genre != baselineTrack.Genre;
        baselineTrack.Genre = genre;
        if (!wasEdited)
        {
            SelectedTrack.Genre = genre;
        }
    }

    private void HandleAudioLocationStartupScanStateChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(CanRefreshFilepaths));
        RefreshFilepathsCommand.RaiseCanExecuteChanged();
    }

    private static DiscEditViewModel CreateSelectionDisc(IReadOnlyCollection<DiscEditViewModel> discs)
    {
        var model = new DiscEditorModel
        {
            DiscIndex = CommonValue(discs.Select(disc => disc.DiscIndex)),
            Media = CommonText(discs.Select(disc => disc.Media)),
            Title = CommonText(discs.Select(disc => disc.Title)),
            Label = CommonText(discs.Select(disc => disc.Label)),
            Quality = CommonText(discs.Select(disc => disc.Quality)),
            FiledUnder = CommonNullableText(discs.Select(disc => disc.FiledUnder)),
            FileFormat = CommonText(discs.Select(disc => disc.FileFormat)),
            FileSampleRate = CommonNullableText(discs.Select(disc => disc.FileSampleRate)),
            FileBitDepth = CommonNullableText(discs.Select(disc => disc.FileBitDepth)),
            FileCodec = CommonNullableText(discs.Select(disc => disc.FileCodec)),
            FileBitRate = CommonNullableText(discs.Select(disc => disc.FileBitRate)),
            NotesMarkdown = CommonText(discs.Select(disc => disc.NotesMarkdown))
        };

        return new DiscEditViewModel(model);
    }

    private static TrackEditViewModel CreateSelectionTrack(IReadOnlyCollection<TrackEditViewModel> tracks)
    {
        return new TrackEditViewModel(new TrackEditorModel
        {
            Genre = CommonText(tracks.Select(track => track.Genre)),
            Composer = CommonText(tracks.Select(track => track.Composer)),
            Title = string.Empty,
            Conductor = CommonNullableText(tracks.Select(track => track.Conductor)),
            Orchestra = CommonNullableText(tracks.Select(track => track.Orchestra)),
            PerformedBy = CommonNullableText(tracks.Select(track => track.ToModel().PerformedBy)),
            NotesMarkdown = CommonText(tracks.Select(track => track.NotesMarkdown))
        });
    }

    // Copies intentional new-disc defaults and clears fields that belong to the preceding disc.
    private static DiscEditViewModel CreateNewDisc(DiscEditViewModel? template, TrackEditViewModel? templateTrack)
    {
        var model = new DiscEditorModel
        {
            Title = string.Empty,
            Media = template?.Media ?? "CD",
            Label = string.Empty,
            Quality = string.Empty,
            FiledUnder = null,
            FileFormat = template?.FileFormat ?? string.Empty,
            FileSampleRate = template?.FileSampleRate,
            FileBitDepth = template?.FileBitDepth,
            FileCodec = template?.FileCodec,
            FileBitRate = template?.FileBitRate,
            NotesMarkdown = string.Empty
        };
        model.Tracks.Add(CreateNewTrack(
            templateTrack,
            discId: 0,
            clearTitle: false,
            clearOpus: true,
            clearNotes: true).ToModel());
        return new DiscEditViewModel(model);
    }

    // Builds an unsaved track from the chosen template and applies the calling workflow's field-reset choices.
    private static TrackEditViewModel CreateNewTrack(
        TrackEditViewModel? template,
        int discId,
        bool clearTitle,
        bool clearOpus,
        bool clearNotes)
    {
        return new TrackEditViewModel(new TrackEditorModel
        {
            DiscId = discId,
            Genre = template?.Genre ?? string.Empty,
            Composer = template?.Composer ?? string.Empty,
            Opus = clearOpus ? null : template?.Opus,
            Title = clearTitle ? string.Empty : template?.Title ?? string.Empty,
            Conductor = template?.Conductor,
            Orchestra = template?.Orchestra,
            PerformedBy = template?.ToModel().PerformedBy,
            NotesMarkdown = clearNotes ? string.Empty : template?.NotesMarkdown ?? string.Empty
        });
    }

    private async Task SaveAndCloseAsync()
    {
        var closeVersion = editorCloseVersion;
        var savedMode = editorMode;
        var identity = await SaveCurrentAsync();

        if (identity is null)
        {
            return;
        }

        try
        {
            await reloadRowsAndSelectAsync(CreateBrowserReloadRequest(identity, savedMode, closeVersion));
        }
        finally
        {
            if (IsEditorOpen && editorCloseVersion == closeVersion)
            {
                CloseEditor();
            }
        }
    }

    private async Task SaveAndStartNextTrackAsync()
    {
        var closeVersion = editorCloseVersion;
        var savedMode = editorMode;
        var identity = await SaveCurrentAsync();

        if (identity is null)
        {
            return;
        }

        await reloadRowsAndSelectAsync(CreateBrowserReloadRequest(identity, savedMode, closeVersion));

        if (!IsEditorOpen || editorCloseVersion != closeVersion)
        {
            return;
        }

        await OpenNewTrackForDiscAsync(identity.DiscId, identity.TrackId, clearTitle: false, clearOpus: true);
    }

    private async Task SaveAndStartNewDiscAsync()
    {
        var closeVersion = editorCloseVersion;
        var savedMode = editorMode;
        var identity = await SaveCurrentAsync();

        if (identity is null)
        {
            return;
        }

        await reloadRowsAndSelectAsync(CreateBrowserReloadRequest(identity, savedMode, closeVersion));

        if (!IsEditorOpen || editorCloseVersion != closeVersion)
        {
            return;
        }

        await OpenNewDiscAsync();
    }

    private static EditorBrowserReloadRequest CreateBrowserReloadRequest(
        SavedTrackIdentity identity,
        EditorMode savedMode,
        int editorSessionVersion)
    {
        return new EditorBrowserReloadRequest(
            identity.DiscId,
            identity.TrackId,
            savedMode == EditorMode.NewDisc,
            editorSessionVersion);
    }

    private Task EnableDiscEditingAsync()
    {
        isDiscEditingEnabled = true;
        OnPropertyChanged(nameof(IsDiscEditable));
        OnPropertyChanged(nameof(ShouldFocusDiscTitle));
        OnPropertyChanged(nameof(ShouldFocusTrackTitle));
        RefreshCommands();
        return Task.CompletedTask;
    }

    private Task EnableDiscIndexEditingAsync()
    {
        isDiscIndexEditingEnabled = true;
        OnPropertyChanged(nameof(IsDiscIndexEditable));
        OnPropertyChanged(nameof(IsDiscIndexReadOnly));
        OnPropertyChanged(nameof(ShouldFocusDiscIndex));
        RefreshCommands();
        return Task.CompletedTask;
    }

    private async Task DeleteCurrentTracksAsync()
    {
        var trackIds = GetTrackIdsForDeletion();

        if (trackIds.Count == 0)
        {
            return;
        }

        DeletePlanModel? plan = null;

        await runBusyAsync(async () =>
        {
            plan = await editingService.PreviewDeleteTracksAsync(trackIds);
        });

        if (plan is null || !await deleteConfirmationPrompt.ConfirmDeleteAsync(plan))
        {
            return;
        }

        DeleteResultModel? result = null;

        await runBusyAsync(async () =>
        {
            result = await editingService.DeleteTracksAsync(trackIds);
        });

        if (result is null)
        {
            return;
        }

        CloseEditor();
        await reloadRowsAfterDeleteAsync(plan);
        setStatusMessage(CreateDeleteStatusMessage(result));
    }

    // Submits the correct draft for the active mode and preserves an unconfirmed insert for the next retry.
    private async Task<SavedTrackIdentity?> SaveCurrentAsync()
    {
        if (SelectedDisc is not { } activeDisc || SelectedTrack is not { } activeTrack)
        {
            return null;
        }

        var mode = editorMode;
        var disc = pendingInsert?.Disc ?? activeDisc.ToModel();
        var track = pendingInsert?.Track ?? activeTrack.ToModel();
        disc.InsertPortableId = newDiscPortableId;
        track.InsertPortableId = newTrackPortableId;
        if (mode == EditorMode.EditTrack)
        {
            track.ApplyGenre = baselineTrack is null || track.Genre != baselineTrack.Genre;
        }

        var isDiscEditable = pendingInsert?.IsDiscEditable ?? IsDiscEditable;
        var discIndexChanged = baselineDisc is not null
            && activeDisc.DiscIndexText != DiscIndexToText(baselineDisc.DiscIndex);
        var closeVersion = editorCloseVersion;
        var selectionEdit = mode switch
        {
            EditorMode.EditSelection => CreateSelectionEditModel(selectedTrackIds, includeTrackTitleAndOpus: false),
            EditorMode.EditTrack when discIndexChanged && track.Id > 0 =>
                CreateSelectionEditModel(new[] { track.Id }, includeTrackTitleAndOpus: true),
            _ => null
        };
        SavedTrackIdentity? identity = null;
        var isInsert = mode is EditorMode.NewDisc or EditorMode.NewTrack;

        await runBusyAsync(async () =>
        {
            ClearSaveValidationFields();
            if (isInsert)
            {
                SetInsertState(submitting: true, pendingInsert);
            }

            try
            {
                identity = mode switch
                {
                    EditorMode.NewDisc => await editingService.CreateDiscWithTrackAsync(
                        CreateDiscWithSelectedTrack(disc, track)),
                    EditorMode.NewTrack when isDiscEditable => await editingService.UpdateDiscAndAddTrackAsync(disc, track),
                    EditorMode.NewTrack => await editingService.AddTrackAsync(disc.Id, track),
                    EditorMode.EditTrack when selectionEdit is not null => await SaveTrackSelectionAsync(selectionEdit),
                    EditorMode.EditTrack when isDiscEditable => await editingService.UpdateDiscAndTrackAsync(disc, track),
                    EditorMode.EditTrack => await editingService.UpdateTrackAsync(disc.Id, track),
                    EditorMode.EditSelection => await SaveTrackSelectionAsync(selectionEdit!),
                    _ => null
                };
            }
            catch (CadenzaValidationException exception)
            {
                if (IsEditorOpen && editorCloseVersion == closeVersion)
                {
                    SetSaveValidationFields(exception.Errors);
                }

                return;
            }
            catch (CadenzaEditorInsertUnconfirmedException)
            {
                if (IsCurrentDraft())
                {
                    SetInsertState(submitting: false, new PendingEditorInsert(disc, track, isDiscEditable));
                }

                throw;
            }
            finally
            {
                if (isInsert && IsCurrentDraft())
                {
                    SetInsertState(submitting: false, identity is null ? pendingInsert : null);
                }
            }

            if (identity is not null)
            {
                if (mode != EditorMode.EditSelection)
                {
                    setStatusMessage($"Saved {track.Title}");
                }

                if (IsCurrentDraft())
                {
                    if (track.ApplyGenre == false && baselineTrack is not null)
                    {
                        // A scan publication may have rebased this field while the save was in progress.
                        track.Genre = baselineTrack.Genre;
                    }

                    baselineDisc = disc;
                    baselineTrack = track;
                }
            }
        });

        return identity;

        bool IsCurrentDraft() => IsEditorOpen && editorCloseVersion == closeVersion
            && ReferenceEquals(SelectedDisc, activeDisc) && ReferenceEquals(SelectedTrack, activeTrack);
    }

    private void SetInsertState(bool submitting, PendingEditorInsert? pending)
    {
        if (isSubmittingInsert == submitting && pendingInsert == pending)
        {
            return;
        }

        isSubmittingInsert = submitting;
        pendingInsert = pending;
        OnPropertyChanged(nameof(CanEditFields));
        OnPropertyChanged(nameof(EditorStatusText));
        OnPropertyChanged(nameof(HasUnsavedChanges));
        EditDiscCommand.RaiseCanExecuteChanged();
    }

    // Retains a submitted new-entry draft and portable identities while the outcome is unconfirmed.
    private sealed record PendingEditorInsert(DiscEditorModel Disc, TrackEditorModel Track, bool IsDiscEditable);

    private void SetSaveValidationFields(IEnumerable<string> errors)
    {
        saveValidationFields = DiscEditorValidationFields.FromErrors(errors);
        NotifySaveValidationFieldsChanged();
    }

    private void ClearSaveValidationFields()
    {
        if (saveValidationFields.Count == 0)
        {
            return;
        }

        saveValidationFields.Clear();
        NotifySaveValidationFieldsChanged();
    }

    private void ClearSaveValidationField(string fieldName)
    {
        if (saveValidationFields.Remove(fieldName))
        {
            NotifySaveValidationFieldsChanged();
        }
    }

    private void NotifySaveValidationFieldsChanged()
    {
        OnPropertyChanged(nameof(HasDiscTitleValidationError));
        OnPropertyChanged(nameof(HasDiscIndexValidationError));
        OnPropertyChanged(nameof(HasDiscMediaValidationError));
        OnPropertyChanged(nameof(HasDiscLabelValidationError));
        OnPropertyChanged(nameof(HasDiscQualityValidationError));
        OnPropertyChanged(nameof(HasDiscFiledUnderValidationError));
        OnPropertyChanged(nameof(HasDiscFileFormatValidationError));
        OnPropertyChanged(nameof(HasDiscFileSampleRateValidationError));
        OnPropertyChanged(nameof(HasDiscFileBitDepthValidationError));
        OnPropertyChanged(nameof(HasDiscFileCodecValidationError));
        OnPropertyChanged(nameof(HasDiscFileBitRateValidationError));
        OnPropertyChanged(nameof(HasTrackGenreValidationError));
        OnPropertyChanged(nameof(HasTrackComposerValidationError));
        OnPropertyChanged(nameof(HasTrackTitleValidationError));
        OnPropertyChanged(nameof(HasTrackOpusValidationError));
        OnPropertyChanged(nameof(HasTrackConductorValidationError));
        OnPropertyChanged(nameof(HasTrackOrchestraValidationError));
        OnPropertyChanged(nameof(HasTrackPerformedByValidationError));
    }

    private async Task<SavedTrackIdentity?> SaveTrackSelectionAsync(TrackSelectionEditModel edit)
    {
        var result = await editingService.UpdateTrackSelectionAsync(edit);

        if (result.UpdatedTrackCount > 0)
        {
            setStatusMessage($"Saved selection ({result.UpdatedTrackCount} tracks)");
        }

        return result.FirstDiscId.HasValue && result.FirstTrackId.HasValue
            ? new SavedTrackIdentity(result.FirstDiscId.Value, result.FirstTrackId.Value)
            : null;
    }

    // Copies observable fields and explicit apply choices into the Application batch-edit request.
    private TrackSelectionEditModel CreateSelectionEditModel(
        IReadOnlyCollection<int> trackIds,
        bool includeTrackTitleAndOpus)
    {
        var disc = SelectedDisc!.ToModel();
        var track = SelectedTrack!.ToModel();

        return new TrackSelectionEditModel
        {
            TrackIds = trackIds,
            ApplyDiscIndex = baselineDisc is not null
                && SelectedDisc.DiscIndexText != DiscIndexToText(baselineDisc.DiscIndex),
            DiscIndex = disc.DiscIndex,
            ApplyDiscTitle = baselineDisc is not null && disc.Title != baselineDisc.Title,
            DiscTitle = disc.Title,
            ApplyDiscMedia = baselineDisc is not null && disc.Media != baselineDisc.Media,
            DiscMedia = disc.Media,
            ApplyDiscLabel = baselineDisc is not null && disc.Label != baselineDisc.Label,
            DiscLabel = disc.Label,
            ApplyDiscQuality = baselineDisc is not null && disc.Quality != baselineDisc.Quality,
            DiscQuality = disc.Quality,
            ApplyDiscFiledUnder = baselineDisc is not null && disc.FiledUnder != baselineDisc.FiledUnder,
            DiscFiledUnder = disc.FiledUnder,
            ApplyDiscFileFormat = baselineDisc is not null && disc.FileFormat != baselineDisc.FileFormat,
            DiscFileFormat = disc.FileFormat,
            ApplyDiscFileSampleRate = baselineDisc is not null && disc.FileSampleRate != baselineDisc.FileSampleRate,
            DiscFileSampleRate = disc.FileSampleRate,
            ApplyDiscFileBitDepth = baselineDisc is not null && disc.FileBitDepth != baselineDisc.FileBitDepth,
            DiscFileBitDepth = disc.FileBitDepth,
            ApplyDiscFileCodec = baselineDisc is not null && disc.FileCodec != baselineDisc.FileCodec,
            DiscFileCodec = disc.FileCodec,
            ApplyDiscFileBitRate = baselineDisc is not null && disc.FileBitRate != baselineDisc.FileBitRate,
            DiscFileBitRate = disc.FileBitRate,
            ApplyDiscNotes = baselineDisc is not null && disc.NotesMarkdown != baselineDisc.NotesMarkdown,
            DiscNotesMarkdown = disc.NotesMarkdown,
            ApplyGenre = baselineTrack is not null && track.Genre != baselineTrack.Genre,
            Genre = track.Genre,
            ApplyComposer = baselineTrack is not null && track.Composer != baselineTrack.Composer,
            Composer = track.Composer,
            ApplyTrackTitle = includeTrackTitleAndOpus
                && baselineTrack is not null
                && track.Title != baselineTrack.Title,
            TrackTitle = track.Title,
            ApplyTrackOpus = includeTrackTitleAndOpus
                && baselineTrack is not null
                && track.Opus != baselineTrack.Opus,
            TrackOpus = track.Opus,
            ApplyConductor = baselineTrack is not null && track.Conductor != baselineTrack.Conductor,
            Conductor = track.Conductor,
            ApplyOrchestra = baselineTrack is not null && track.Orchestra != baselineTrack.Orchestra,
            Orchestra = track.Orchestra,
            ApplyPerformedBy = baselineTrack is not null && track.PerformedBy != baselineTrack.PerformedBy,
            PerformedBy = track.PerformedBy,
            ApplyTrackNotes = baselineTrack is not null && track.NotesMarkdown != baselineTrack.NotesMarkdown,
            TrackNotesMarkdown = track.NotesMarkdown
        };
    }

    private bool HasSelectionEditChanges()
    {
        return baselineDisc is not null
            && baselineTrack is not null
            && (SelectedDisc!.DiscIndexText != DiscIndexToText(baselineDisc.DiscIndex)
                || SelectedDisc.Title != baselineDisc.Title
                || SelectedDisc.Media != baselineDisc.Media
                || SelectedDisc.Label != baselineDisc.Label
                || SelectedDisc.Quality != baselineDisc.Quality
                || SelectedDisc.FiledUnder != baselineDisc.FiledUnder
                || SelectedDisc.FileFormat != baselineDisc.FileFormat
                || SelectedDisc.FileSampleRate != baselineDisc.FileSampleRate
                || SelectedDisc.FileBitDepth != baselineDisc.FileBitDepth
                || SelectedDisc.FileCodec != baselineDisc.FileCodec
                || SelectedDisc.FileBitRate != baselineDisc.FileBitRate
                || SelectedDisc.NotesMarkdown != baselineDisc.NotesMarkdown
                || SelectedTrack!.Genre != baselineTrack.Genre
                || SelectedTrack.Composer != baselineTrack.Composer
                || SelectedTrack.Conductor != baselineTrack.Conductor
                || SelectedTrack.Orchestra != baselineTrack.Orchestra
                || SelectedTrack.ToModel().PerformedBy != baselineTrack.PerformedBy
                || SelectedTrack.NotesMarkdown != baselineTrack.NotesMarkdown);
    }

    private static DiscEditorModel CreateDiscWithSelectedTrack(DiscEditorModel disc, TrackEditorModel track)
    {
        disc.Tracks.Clear();
        disc.Tracks.Add(track);
        return disc;
    }

    private void StartEditorLookupLoad(string? genre)
    {
        var cancellation = new CancellationTokenSource();
        var previousCancellation = Interlocked.Exchange(ref editorLookupCancellation, cancellation);
        TryCancelEditorLookupLoad(previousCancellation);
        var loadVersion = Interlocked.Increment(ref editorLookupLoadVersion);
        _ = LoadEditorLookupsAsync(genre, loadVersion, cancellation);
    }

    private void CancelEditorLookupLoad()
    {
        Interlocked.Increment(ref editorLookupLoadVersion);
        TryCancelEditorLookupLoad(Interlocked.Exchange(ref editorLookupCancellation, null));
    }

    private static void TryCancelEditorLookupLoad(CancellationTokenSource? cancellation)
    {
        try
        {
            cancellation?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    // Publishes lookups only if the editor still owns the request and its cancellation source.
    private async Task LoadEditorLookupsAsync(
        string? genre,
        int loadVersion,
        CancellationTokenSource cancellation)
    {
        try
        {
            var lookups = await editingService.GetEditorLookupsAsync(genre, cancellation.Token);

            if (IsCurrentEditorLookupLoad(loadVersion, cancellation))
            {
                lookupSuggestions.Load(lookups);
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        catch
        {
            if (IsCurrentEditorLookupLoad(loadVersion, cancellation))
            {
                lookupSuggestions.ClearLoadedValues();
            }
        }
        finally
        {
            Interlocked.CompareExchange(ref editorLookupCancellation, null, cancellation);
            cancellation.Dispose();
        }
    }

    private bool IsCurrentEditorLookupLoad(
        int loadVersion,
        CancellationTokenSource cancellation)
    {
        return IsEditorOpen
            && loadVersion == Volatile.Read(ref editorLookupLoadVersion)
            && ReferenceEquals(Volatile.Read(ref editorLookupCancellation), cancellation);
    }

    private void OnSelectedTrackPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TrackEditViewModel.Genre))
        {
            ClearSaveValidationField(DiscEditorValidationFields.TrackGenre);
            StartEditorLookupLoad(SelectedTrack?.Genre);
            return;
        }

        switch (e.PropertyName)
        {
            case nameof(TrackEditViewModel.Composer):
                ClearSaveValidationField(DiscEditorValidationFields.TrackComposer);
                break;
            case nameof(TrackEditViewModel.Title):
                ClearSaveValidationField(DiscEditorValidationFields.TrackTitle);
                break;
            case nameof(TrackEditViewModel.Opus):
                ClearSaveValidationField(DiscEditorValidationFields.TrackOpus);
                break;
            case nameof(TrackEditViewModel.Conductor):
                ClearSaveValidationField(DiscEditorValidationFields.TrackConductor);
                break;
            case nameof(TrackEditViewModel.Orchestra):
                ClearSaveValidationField(DiscEditorValidationFields.TrackOrchestra);
                break;
            case nameof(TrackEditViewModel.PerformedBy):
                ClearSaveValidationField(DiscEditorValidationFields.TrackPerformedBy);
                break;
        }
    }

    private void OnSelectedDiscPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(DiscEditViewModel.Title):
                ClearSaveValidationField(DiscEditorValidationFields.DiscTitle);
                break;
            case nameof(DiscEditViewModel.Media):
                ClearSaveValidationField(DiscEditorValidationFields.DiscMedia);
                ClearSaveValidationField(DiscEditorValidationFields.DiscFileFormat);
                ClearSaveValidationField(DiscEditorValidationFields.DiscFileSampleRate);
                ClearSaveValidationField(DiscEditorValidationFields.DiscFileBitDepth);
                ClearSaveValidationField(DiscEditorValidationFields.DiscFileCodec);
                ClearSaveValidationField(DiscEditorValidationFields.DiscFileBitRate);
                break;
            case nameof(DiscEditViewModel.DiscIndex):
            case nameof(DiscEditViewModel.DiscIndexText):
                ClearSaveValidationField(DiscEditorValidationFields.DiscIndex);
                break;
            case nameof(DiscEditViewModel.Label):
                ClearSaveValidationField(DiscEditorValidationFields.DiscLabel);
                break;
            case nameof(DiscEditViewModel.Quality):
                ClearSaveValidationField(DiscEditorValidationFields.DiscQuality);
                break;
            case nameof(DiscEditViewModel.FiledUnder):
                ClearSaveValidationField(DiscEditorValidationFields.DiscFiledUnder);
                break;
            case nameof(DiscEditViewModel.FileFormat):
                ClearSaveValidationField(DiscEditorValidationFields.DiscFileFormat);
                break;
            case nameof(DiscEditViewModel.FileSampleRate):
                ClearSaveValidationField(DiscEditorValidationFields.DiscFileSampleRate);
                break;
            case nameof(DiscEditViewModel.FileBitDepth):
                ClearSaveValidationField(DiscEditorValidationFields.DiscFileBitDepth);
                break;
            case nameof(DiscEditViewModel.FileCodec):
                ClearSaveValidationField(DiscEditorValidationFields.DiscFileCodec);
                break;
            case nameof(DiscEditViewModel.FileBitRate):
                ClearSaveValidationField(DiscEditorValidationFields.DiscFileBitRate);
                break;
        }

        OnPropertyChanged(nameof(CanRefreshFilepaths));
        RefreshFilepathsCommand.RaiseCanExecuteChanged();
    }

    private static bool DiscEquals(DiscEditorModel? left, DiscEditorModel? right)
    {
        return left is null && right is null
            || left is not null
            && right is not null
            && left.Id == right.Id
            && left.DiscIndex == right.DiscIndex
            && left.Media == right.Media
            && left.Title == right.Title
            && left.Label == right.Label
            && left.Quality == right.Quality
            && left.FiledUnder == right.FiledUnder
            && left.FileFormat == right.FileFormat
            && left.FileSampleRate == right.FileSampleRate
            && left.FileBitDepth == right.FileBitDepth
            && left.FileCodec == right.FileCodec
            && left.FileBitRate == right.FileBitRate
            && left.NotesMarkdown == right.NotesMarkdown;
    }

    private static bool TrackEquals(TrackEditorModel? left, TrackEditorModel? right)
    {
        return left is null && right is null
            || left is not null
            && right is not null
            && left.Id == right.Id
            && left.DiscId == right.DiscId
            && left.Genre == right.Genre
            && left.Composer == right.Composer
            && left.Opus == right.Opus
            && left.Title == right.Title
            && left.Conductor == right.Conductor
            && left.Orchestra == right.Orchestra
            && left.PerformedBy == right.PerformedBy
            && left.NotesMarkdown == right.NotesMarkdown;
    }

    private static string CommonText(IEnumerable<string> values)
    {
        return CommonNullableText(values) ?? string.Empty;
    }

    private static string? CommonNullableText(IEnumerable<string?> values)
    {
        var distinctValues = values
            .Distinct(StringComparer.CurrentCulture)
            .Take(2)
            .ToArray();

        return distinctValues.Length == 1 ? distinctValues[0] : string.Empty;
    }

    private static int CommonValue(IEnumerable<int> values)
    {
        var distinctValues = values
            .Distinct()
            .Take(2)
            .ToArray();

        return distinctValues.Length == 1 ? distinctValues[0] : 0;
    }

    private static string DiscIndexToText(int discIndex)
    {
        return discIndex > 0 ? discIndex.ToString() : string.Empty;
    }

    private IReadOnlyCollection<int> GetTrackIdsForDeletion()
    {
        if (editorMode == EditorMode.EditSelection)
        {
            return selectedTrackIds;
        }

        return SelectedTrack?.Id > 0
            ? new[] { SelectedTrack.Id }
            : Array.Empty<int>();
    }

    private static string CreateDeleteStatusMessage(DeleteResultModel result)
    {
        if (result.DiscCount > 0)
        {
            return result.DiscCount == 1
                ? $"Deleted disc and {result.TrackCount} track(s)"
                : $"Deleted {result.DiscCount} discs and {result.TrackCount} tracks";
        }

        return result.TrackCount == 1
            ? "Deleted track"
            : $"Deleted {result.TrackCount} tracks";
    }

    // Distinguishes draft modes so the editor can expose the appropriate fields, commands, and save operation.
    private enum EditorMode
    {
        NewDisc,
        NewTrack,
        EditTrack,
        EditSelection
    }
}
