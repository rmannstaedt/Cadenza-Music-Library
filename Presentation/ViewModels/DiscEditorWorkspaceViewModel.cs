using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Application.Models;
using MusicLibrary.Application.Services;
using MusicLibrary.Domain.Enums;
using MusicLibrary.Presentation.Commands;
using MusicLibrary.Presentation.Services;

namespace MusicLibrary.Presentation.ViewModels;

public sealed class DiscEditorWorkspaceViewModel : ObservableObject
{
    private readonly IMusicLibraryEditingService editingService;
    private readonly Func<Func<Task>, Task> runBusyAsync;
    private readonly Func<bool> canRunCommand;
    private readonly Func<Task> reloadRowsAsync;
    private readonly Func<int, int, Task> reloadRowsAndSelectAsync;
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
    private IReadOnlyCollection<int> selectedTrackIds = Array.Empty<int>();
    private IReadOnlyCollection<int> selectedDiscIds = Array.Empty<int>();
    private IReadOnlyCollection<EditorLookupValue> composerLookupValues = Array.Empty<EditorLookupValue>();
    private IReadOnlyCollection<string> conductorLookupValues = Array.Empty<string>();
    private IReadOnlyCollection<string> orchestraLookupValues = Array.Empty<string>();
    private IReadOnlyCollection<string> performerLookupValues = Array.Empty<string>();
    private IReadOnlyCollection<string> labelLookupValues = Array.Empty<string>();
    private IReadOnlyCollection<EditorLookupValue> filedUnderSuggestions = Array.Empty<EditorLookupValue>();
    private IReadOnlyCollection<EditorLookupValue> composerSuggestions = Array.Empty<EditorLookupValue>();
    private IReadOnlyCollection<string> labelSuggestions = Array.Empty<string>();
    private IReadOnlyCollection<string> soundQualitySuggestions = Array.Empty<string>();
    private IReadOnlyCollection<string> fileSampleRateSuggestions = Array.Empty<string>();
    private IReadOnlyCollection<string> fileBitDepthSuggestions = Array.Empty<string>();
    private IReadOnlyCollection<string> fileCodecSuggestions = Array.Empty<string>();
    private IReadOnlyCollection<string> fileBitRateSuggestions = Array.Empty<string>();
    private IReadOnlyCollection<string> conductorSuggestions = Array.Empty<string>();
    private IReadOnlyCollection<string> orchestraSuggestions = Array.Empty<string>();
    private HashSet<string> saveValidationFields = new(StringComparer.Ordinal);
    private EditorMode editorMode = EditorMode.NewDisc;
    private int singleTrackLoadVersion;
    private int selectionEditLoadVersion;
    private int editorCloseVersion;
    private bool isDiscEditingEnabled = true;
    private bool isDiscIndexEditingEnabled;
    private bool isEditorOpen;
    private string discFilePaths = "unknown";
    private string fileLocationStatus = "unknown";
    private IReadOnlyCollection<DiscFileLocationViewModel> discFileLocations = [];

    public DiscEditorWorkspaceViewModel(
        IMusicLibraryEditingService editingService,
        Func<Func<Task>, Task> runBusyAsync,
        Func<bool> canRunCommand,
        Func<Task> reloadRowsAsync,
        Func<int, int, Task> reloadRowsAndSelectAsync,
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
        DiscFileFormats = ["Lossless", "Lossy"];
        FileSampleRates = MusicLibraryFieldRules.FileSampleRates;
        FileBitDepths = MusicLibraryFieldRules.FileBitDepths;
        FileCodecs = MusicLibraryFieldRules.FileCodecs;
        FileBitRates = MusicLibraryFieldRules.FileBitRates;
        TrackGenres = EnumDisplay.TrackGenreDisplayNames();
        ResetStaticLookupSuggestions();

        StartNewDiscCommand = new AsyncRelayCommand(OpenNewDiscAsync, () => canRunCommand() && !IsEditorOpen);
        StartNewTrackCommand = new AsyncRelayCommand(
            OpenNewTrackAsync,
            () => canRunCommand() && !IsEditorOpen && selectedRow is not null);
        EditSelectionCommand = new AsyncRelayCommand(
            OpenEditTrackAsync,
            () => canRunCommand() && !IsEditorOpen && selectedRow?.TrackId is not null);
        SaveCommand = new AsyncRelayCommand(SaveAndCloseAsync, CanSave);
        NewMusicCommand = new AsyncRelayCommand(SaveAndStartNextTrackAsync, CanSave);
        NewDiscCommand = new AsyncRelayCommand(SaveAndStartNewDiscAsync, CanSave);
        EditDiscCommand = new AsyncRelayCommand(EnableDiscEditingAsync, () => CanSave() && !IsDiscEditable);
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
        }
    }

    public IReadOnlyCollection<string> DiscQualities { get; }

    public IReadOnlyCollection<string> DiscMediaValues { get; }

    public IReadOnlyCollection<string> DiscFileFormats { get; }

    public IReadOnlyCollection<string> FileSampleRates { get; }

    public IReadOnlyCollection<string> FileBitDepths { get; }

    public IReadOnlyCollection<string> FileCodecs { get; }

    public IReadOnlyCollection<string> FileBitRates { get; }

    public IReadOnlyCollection<string> TrackGenres { get; }

    public IReadOnlyCollection<EditorLookupValue> ComposerLookupValues
    {
        get => composerLookupValues;
        private set => SetProperty(ref composerLookupValues, value);
    }

    public IReadOnlyCollection<string> ConductorLookupValues
    {
        get => conductorLookupValues;
        private set => SetProperty(ref conductorLookupValues, value);
    }

    public IReadOnlyCollection<string> OrchestraLookupValues
    {
        get => orchestraLookupValues;
        private set => SetProperty(ref orchestraLookupValues, value);
    }

    public IReadOnlyCollection<string> PerformerLookupValues
    {
        get => performerLookupValues;
        private set => SetProperty(ref performerLookupValues, value);
    }

    public IReadOnlyCollection<string> LabelLookupValues
    {
        get => labelLookupValues;
        private set => SetProperty(ref labelLookupValues, value);
    }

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

    public IReadOnlyCollection<EditorLookupValue> FiledUnderSuggestions
    {
        get => filedUnderSuggestions;
        private set => SetProperty(ref filedUnderSuggestions, value);
    }

    public IReadOnlyCollection<EditorLookupValue> ComposerSuggestions
    {
        get => composerSuggestions;
        private set => SetProperty(ref composerSuggestions, value);
    }

    public IReadOnlyCollection<string> LabelSuggestions
    {
        get => labelSuggestions;
        private set => SetProperty(ref labelSuggestions, value);
    }

    public IReadOnlyCollection<string> SoundQualitySuggestions
    {
        get => soundQualitySuggestions;
        private set => SetProperty(ref soundQualitySuggestions, value);
    }

    public IReadOnlyCollection<string> FileSampleRateSuggestions
    {
        get => fileSampleRateSuggestions;
        private set => SetProperty(ref fileSampleRateSuggestions, value);
    }

    public IReadOnlyCollection<string> FileBitDepthSuggestions
    {
        get => fileBitDepthSuggestions;
        private set => SetProperty(ref fileBitDepthSuggestions, value);
    }

    public IReadOnlyCollection<string> FileCodecSuggestions
    {
        get => fileCodecSuggestions;
        private set => SetProperty(ref fileCodecSuggestions, value);
    }

    public IReadOnlyCollection<string> FileBitRateSuggestions
    {
        get => fileBitRateSuggestions;
        private set => SetProperty(ref fileBitRateSuggestions, value);
    }

    public IReadOnlyCollection<string> ConductorSuggestions
    {
        get => conductorSuggestions;
        private set => SetProperty(ref conductorSuggestions, value);
    }

    public IReadOnlyCollection<string> OrchestraSuggestions
    {
        get => orchestraSuggestions;
        private set => SetProperty(ref orchestraSuggestions, value);
    }

    public int UpdateLookupSuggestions(EditorLookupField field, string typedText)
    {
        switch (field)
        {
            case EditorLookupField.FiledUnder:
                FiledUnderSuggestions = EditorLookupTypeAhead.FindMatches(ComposerLookupValues, typedText);
                return FiledUnderSuggestions.Count;
            case EditorLookupField.Label:
                LabelSuggestions = EditorLookupTypeAhead.FindMatches(LabelLookupValues, typedText);
                return LabelSuggestions.Count;
            case EditorLookupField.SoundQuality:
                SoundQualitySuggestions = EditorLookupTypeAhead.FindMatches(DiscQualities, typedText);
                return SoundQualitySuggestions.Count;
            case EditorLookupField.FileSampleRate:
                FileSampleRateSuggestions = EditorLookupTypeAhead.FindMatches(FileSampleRates, typedText);
                return FileSampleRateSuggestions.Count;
            case EditorLookupField.FileBitDepth:
                FileBitDepthSuggestions = EditorLookupTypeAhead.FindMatches(FileBitDepths, typedText);
                return FileBitDepthSuggestions.Count;
            case EditorLookupField.FileCodec:
                FileCodecSuggestions = EditorLookupTypeAhead.FindMatches(FileCodecs, typedText);
                return FileCodecSuggestions.Count;
            case EditorLookupField.FileBitRate:
                FileBitRateSuggestions = EditorLookupTypeAhead.FindMatches(FileBitRates, typedText);
                return FileBitRateSuggestions.Count;
            case EditorLookupField.Composer:
                ComposerSuggestions = EditorLookupTypeAhead.FindMatches(ComposerLookupValues, typedText);
                return ComposerSuggestions.Count;
            case EditorLookupField.Conductor:
                ConductorSuggestions = EditorLookupTypeAhead.FindMatches(ConductorLookupValues, typedText);
                return ConductorSuggestions.Count;
            case EditorLookupField.Orchestra:
                OrchestraSuggestions = EditorLookupTypeAhead.FindMatches(OrchestraLookupValues, typedText);
                return OrchestraSuggestions.Count;
            default:
                throw new ArgumentOutOfRangeException(nameof(field), field, null);
        }
    }

    public void ResetLookupSuggestions(EditorLookupField field)
    {
        UpdateLookupSuggestions(field, string.Empty);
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
        EditorMode.NewDisc => "New disc (unsaved)",
        EditorMode.NewTrack => "New track (unsaved)",
        EditorMode.EditTrack => "Editing track",
        EditorMode.EditSelection when selectedTrackIds.Count == 1 => "Editing track",
        EditorMode.EditSelection when selectedDiscIds.Count == 1 => $"Editing {selectedTrackIds.Count} tracks on 1 disc",
        EditorMode.EditSelection => $"Editing {selectedTrackIds.Count} tracks across {selectedDiscIds.Count} discs",
        _ => string.Empty
    };

    public bool IsEditorStatusWarning => editorMode is EditorMode.NewDisc or EditorMode.NewTrack;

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

    public bool CanRefreshFilepaths => IsEditorOpen
        && audioLocations is not null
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
        && (editorMode == EditorMode.EditSelection
            ? HasSelectionEditChanges()
            : !DiscEquals(SelectedDisc.ToModel(), baselineDisc)
                || !TrackEquals(SelectedTrack.ToModel(), baselineTrack));

    public void SelectRow(LibraryViewRow? row)
    {
        selectedRow = row;
        singleTrackLoadVersion++;
        StartNewTrackCommand.RaiseCanExecuteChanged();
        EditSelectionCommand.RaiseCanExecuteChanged();
    }

    public void CloseEditor()
    {
        editorCloseVersion++;
        singleTrackLoadVersion++;
        selectionEditLoadVersion++;
        ClearSaveValidationFields();
        IsEditorOpen = false;
        SelectedDisc = null;
        SelectedTrack = null;
        baselineDisc = null;
        baselineTrack = null;
        selectedTrackIds = Array.Empty<int>();
        selectedDiscIds = Array.Empty<int>();
        ApplyAudioLocationDisplay(AudioDiscLocationDisplay.Unknown());
    }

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

    public Task OpenEditTrackForCurrentSelectionAsync()
    {
        return OpenEditTrackAsync();
    }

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

    public async Task<bool> SaveCurrentWithoutBrowserReloadAsync()
    {
        return await SaveCurrentAsync() is not null;
    }

    public async Task<bool> SaveCurrentAndReloadBrowserSelectionAsync()
    {
        var identity = await SaveCurrentAsync();

        if (identity is null)
        {
            return false;
        }

        await reloadRowsAndSelectAsync(identity.DiscId, identity.TrackId);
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
            CreateNewTrack(templateTrack, discId: 0, clearTitle: false, clearOpus: true));
    }

    private async Task OpenNewTrackAsync()
    {
        if (selectedRow is null)
        {
            return;
        }

        await OpenNewTrackForDiscAsync(selectedRow.DiscId, selectedRow.TrackId, clearTitle: false, clearOpus: true);
    }

    private async Task OpenEditTrackAsync()
    {
        var requestedRow = selectedRow;

        if (requestedRow?.TrackId is null)
        {
            return;
        }

        var loadVersion = ++singleTrackLoadVersion;
        var disc = await LoadDiscTemplateAsync(requestedRow.DiscId);
        var track = FindTemplateTrack(disc, requestedRow.TrackId);

        if (disc is null || track is null)
        {
            return;
        }

        if (loadVersion != singleTrackLoadVersion)
        {
            return;
        }

        SetEditorState(EditorMode.EditTrack, disc, new TrackEditViewModel(track.ToModel()));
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
            CreateNewTrack(templateTrack, disc.Id, clearTitle, clearOpus));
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

    private void SetEditorState(EditorMode mode, DiscEditViewModel disc, TrackEditViewModel track)
    {
        editorMode = mode;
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
        _ = LoadEditorLookupsAsync(track.Genre);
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
            setStatusMessage(
                $"Filepath refresh complete: {result.AudioFilesFound} audio files, {result.IssueCount} issues");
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
        }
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

    private static DiscEditViewModel CreateNewDisc(DiscEditViewModel? template, TrackEditViewModel? templateTrack)
    {
        var model = new DiscEditorModel
        {
            Title = string.Empty,
            Media = template?.Media ?? "CD",
            Label = template?.Label ?? string.Empty,
            Quality = template?.Quality ?? string.Empty,
            FiledUnder = template?.FiledUnder,
            FileFormat = template?.FileFormat ?? string.Empty,
            FileSampleRate = template?.FileSampleRate,
            FileBitDepth = template?.FileBitDepth,
            FileCodec = template?.FileCodec,
            FileBitRate = template?.FileBitRate,
            NotesMarkdown = template?.NotesMarkdown ?? string.Empty
        };
        model.Tracks.Add(CreateNewTrack(templateTrack, discId: 0, clearTitle: false, clearOpus: true).ToModel());
        return new DiscEditViewModel(model);
    }

    private static TrackEditViewModel CreateNewTrack(
        TrackEditViewModel? template,
        int discId,
        bool clearTitle,
        bool clearOpus)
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
            NotesMarkdown = template?.NotesMarkdown ?? string.Empty
        });
    }

    private async Task SaveAndCloseAsync()
    {
        var closeVersion = editorCloseVersion;
        var identity = await SaveCurrentAsync();

        if (identity is null)
        {
            return;
        }

        if (IsEditorOpen && editorCloseVersion == closeVersion)
        {
            CloseEditor();
        }

        await reloadRowsAndSelectAsync(identity.DiscId, identity.TrackId);
    }

    private async Task SaveAndStartNextTrackAsync()
    {
        var closeVersion = editorCloseVersion;
        var identity = await SaveCurrentAsync();

        if (identity is null)
        {
            return;
        }

        await reloadRowsAndSelectAsync(identity.DiscId, identity.TrackId);

        if (!IsEditorOpen || editorCloseVersion != closeVersion)
        {
            return;
        }

        await OpenNewTrackForDiscAsync(identity.DiscId, identity.TrackId, clearTitle: false, clearOpus: true);
    }

    private async Task SaveAndStartNewDiscAsync()
    {
        var closeVersion = editorCloseVersion;
        var identity = await SaveCurrentAsync();

        if (identity is null)
        {
            return;
        }

        await reloadRowsAndSelectAsync(identity.DiscId, identity.TrackId);

        if (!IsEditorOpen || editorCloseVersion != closeVersion)
        {
            return;
        }

        await OpenNewDiscAsync();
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

    private async Task<SavedTrackIdentity?> SaveCurrentAsync()
    {
        if (SelectedDisc is null || SelectedTrack is null)
        {
            return null;
        }

        var mode = editorMode;
        var disc = SelectedDisc.ToModel();
        var track = SelectedTrack.ToModel();
        var isDiscEditable = IsDiscEditable;
        var discIndexChanged = baselineDisc is not null
            && SelectedDisc.DiscIndexText != DiscIndexToText(baselineDisc.DiscIndex);
        var closeVersion = editorCloseVersion;
        var selectionEdit = mode switch
        {
            EditorMode.EditSelection => CreateSelectionEditModel(selectedTrackIds, includeTrackTitleAndOpus: false),
            EditorMode.EditTrack when discIndexChanged && track.Id > 0 =>
                CreateSelectionEditModel(new[] { track.Id }, includeTrackTitleAndOpus: true),
            _ => null
        };
        SavedTrackIdentity? identity = null;

        await runBusyAsync(async () =>
        {
            ClearSaveValidationFields();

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
            catch (MusicLibraryValidationException exception)
            {
                if (IsEditorOpen && editorCloseVersion == closeVersion)
                {
                    SetSaveValidationFields(exception.Errors);
                }

                return;
            }

            if (identity is not null)
            {
                if (mode != EditorMode.EditSelection)
                {
                    setStatusMessage($"Saved {track.Title}");
                }

                if (IsEditorOpen && editorCloseVersion == closeVersion)
                {
                    baselineDisc = disc;
                    baselineTrack = track;
                }
            }
        });

        return identity;
    }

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

    private async Task LoadEditorLookupsAsync(string? genre)
    {
        try
        {
            var lookups = await editingService.GetEditorLookupsAsync(genre);
            ComposerLookupValues = lookups.Composers
                .Select(composer => new EditorLookupValue(composer, FormatComposerListValue(composer)))
                .OrderBy(composer => composer.ListValue, StringComparer.CurrentCultureIgnoreCase)
                .ToArray();
            ConductorLookupValues = lookups.Conductors.ToArray();
            OrchestraLookupValues = lookups.Orchestras.ToArray();
            PerformerLookupValues = lookups.Performers.ToArray();
            LabelLookupValues = lookups.Labels.ToArray();
            ResetLoadedLookupSuggestions();
        }
        catch
        {
            ComposerLookupValues = Array.Empty<EditorLookupValue>();
            ConductorLookupValues = Array.Empty<string>();
            OrchestraLookupValues = Array.Empty<string>();
            PerformerLookupValues = Array.Empty<string>();
            LabelLookupValues = Array.Empty<string>();
            ResetLoadedLookupSuggestions();
        }
    }

    private void ResetStaticLookupSuggestions()
    {
        ResetLookupSuggestions(EditorLookupField.SoundQuality);
        ResetLookupSuggestions(EditorLookupField.FileSampleRate);
        ResetLookupSuggestions(EditorLookupField.FileBitDepth);
        ResetLookupSuggestions(EditorLookupField.FileCodec);
        ResetLookupSuggestions(EditorLookupField.FileBitRate);
    }

    private void ResetLoadedLookupSuggestions()
    {
        ResetLookupSuggestions(EditorLookupField.FiledUnder);
        ResetLookupSuggestions(EditorLookupField.Composer);
        ResetLookupSuggestions(EditorLookupField.Label);
        ResetLookupSuggestions(EditorLookupField.Conductor);
        ResetLookupSuggestions(EditorLookupField.Orchestra);
    }

    private async void OnSelectedTrackPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TrackEditViewModel.Genre))
        {
            ClearSaveValidationField(DiscEditorValidationFields.TrackGenre);
            await LoadEditorLookupsAsync(SelectedTrack?.Genre);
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

    private static string FormatComposerListValue(string composer)
    {
        var trimmedComposer = composer.Trim();

        if (trimmedComposer.StartsWith('<') && trimmedComposer.EndsWith('>'))
        {
            return trimmedComposer;
        }

        if (trimmedComposer.Contains(',', StringComparison.Ordinal))
        {
            return trimmedComposer;
        }

        var parts = trimmedComposer.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length < 2
            ? trimmedComposer
            : $"{parts[^1]}, {string.Join(' ', parts.Take(parts.Length - 1))}";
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

    private enum EditorMode
    {
        NewDisc,
        NewTrack,
        EditTrack,
        EditSelection
    }
}
