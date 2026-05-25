using MusicLibrary.Application.Abstractions;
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
    private HashSet<string> saveValidationFields = new(StringComparer.Ordinal);
    private EditorMode editorMode = EditorMode.NewDisc;
    private int selectionEditLoadVersion;
    private bool isDiscEditingEnabled = true;
    private bool isEditorOpen;

    private const string DiscTitleValidationField = "DiscTitle";
    private const string DiscIndexValidationField = "DiscIndex";
    private const string DiscMediaValidationField = "DiscMedia";
    private const string DiscLabelValidationField = "DiscLabel";
    private const string DiscQualityValidationField = "DiscQuality";
    private const string DiscFiledUnderValidationField = "DiscFiledUnder";
    private const string DiscFileFormatValidationField = "DiscFileFormat";
    private const string DiscFileSampleRateValidationField = "DiscFileSampleRate";
    private const string DiscFileBitDepthValidationField = "DiscFileBitDepth";
    private const string DiscFileCodecValidationField = "DiscFileCodec";
    private const string DiscFileBitRateValidationField = "DiscFileBitRate";
    private const string TrackGenreValidationField = "TrackGenre";
    private const string TrackComposerValidationField = "TrackComposer";
    private const string TrackTitleValidationField = "TrackTitle";
    private const string TrackOpusValidationField = "TrackOpus";
    private const string TrackConductorValidationField = "TrackConductor";
    private const string TrackOrchestraValidationField = "TrackOrchestra";
    private const string TrackPerformedByValidationField = "TrackPerformedBy";

    public DiscEditorWorkspaceViewModel(
        IMusicLibraryEditingService editingService,
        Func<Func<Task>, Task> runBusyAsync,
        Func<bool> canRunCommand,
        Func<Task> reloadRowsAsync,
        Func<int, int, Task> reloadRowsAndSelectAsync,
        Action<string> setStatusMessage,
        IDeleteConfirmationPrompt? deleteConfirmationPrompt = null,
        Func<DeletePlanModel, Task>? reloadRowsAfterDeleteAsync = null)
    {
        this.editingService = editingService;
        this.runBusyAsync = runBusyAsync;
        this.canRunCommand = canRunCommand;
        this.reloadRowsAsync = reloadRowsAsync;
        this.reloadRowsAndSelectAsync = reloadRowsAndSelectAsync;
        this.reloadRowsAfterDeleteAsync = reloadRowsAfterDeleteAsync ?? (_ => reloadRowsAsync());
        this.setStatusMessage = setStatusMessage;
        this.deleteConfirmationPrompt = deleteConfirmationPrompt ?? new DefaultDeleteConfirmationPrompt();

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
        DeleteTrackCommand = new AsyncRelayCommand(DeleteCurrentTracksAsync, CanDeleteTrack);
        DeleteDiscCommand = new AsyncRelayCommand(DeleteCurrentDiscAsync, CanDeleteDisc);
        CancelCommand = new AsyncRelayCommand(CancelEditingAsync, () => canRunCommand() && IsEditorOpen);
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

    public AsyncRelayCommand DeleteTrackCommand { get; }

    public AsyncRelayCommand DeleteDiscCommand { get; }

    public AsyncRelayCommand CancelCommand { get; }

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
                return;
            }

            if (previousDisc is not null)
            {
                previousDisc.PropertyChanged += OnSelectedDiscPropertyChanged;
            }
        }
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

    public bool HasDiscTitleValidationError => saveValidationFields.Contains(DiscTitleValidationField);

    public bool HasDiscIndexValidationError => saveValidationFields.Contains(DiscIndexValidationField);

    public bool HasDiscMediaValidationError => saveValidationFields.Contains(DiscMediaValidationField);

    public bool HasDiscLabelValidationError => saveValidationFields.Contains(DiscLabelValidationField);

    public bool HasDiscQualityValidationError => saveValidationFields.Contains(DiscQualityValidationField);

    public bool HasTrackGenreValidationError => saveValidationFields.Contains(TrackGenreValidationField);

    public bool HasTrackComposerValidationError => saveValidationFields.Contains(TrackComposerValidationField);

    public bool HasTrackTitleValidationError => saveValidationFields.Contains(TrackTitleValidationField);

    public bool HasTrackOpusValidationError => saveValidationFields.Contains(TrackOpusValidationField);

    public bool HasTrackConductorValidationError => saveValidationFields.Contains(TrackConductorValidationField);

    public bool HasTrackOrchestraValidationError => saveValidationFields.Contains(TrackOrchestraValidationField);

    public bool HasDiscFiledUnderValidationError => saveValidationFields.Contains(DiscFiledUnderValidationField);

    public bool HasDiscFileFormatValidationError => saveValidationFields.Contains(DiscFileFormatValidationField);

    public bool HasDiscFileSampleRateValidationError => saveValidationFields.Contains(DiscFileSampleRateValidationField);

    public bool HasDiscFileBitDepthValidationError => saveValidationFields.Contains(DiscFileBitDepthValidationField);

    public bool HasDiscFileCodecValidationError => saveValidationFields.Contains(DiscFileCodecValidationField);

    public bool HasDiscFileBitRateValidationError => saveValidationFields.Contains(DiscFileBitRateValidationField);

    public bool HasTrackPerformedByValidationError => saveValidationFields.Contains(TrackPerformedByValidationField);

    public bool IsDiscEditable => isDiscEditingEnabled;

    public bool IsDiscIndexVisible => editorMode != EditorMode.NewDisc;

    public bool IsDiscIndexEditable => editorMode == EditorMode.EditSelection;

    public bool IsDiscIndexReadOnly => IsDiscIndexVisible && !IsDiscIndexEditable;

    public bool IsTrackTitleVisible => editorMode != EditorMode.EditSelection;

    public bool IsOpusVisible => editorMode != EditorMode.EditSelection;

    public bool ShouldFocusDiscTitle => editorMode == EditorMode.NewDisc
        || editorMode == EditorMode.EditTrack && IsDiscEditable;

    public bool ShouldFocusTrackTitle => editorMode != EditorMode.NewDisc
        && editorMode != EditorMode.EditSelection
        && !IsDiscEditable;

    public bool IsSelectionEditorOpen => IsEditorOpen && editorMode == EditorMode.EditSelection;

    public bool IsEditorOpen
    {
        get => isEditorOpen;
        private set
        {
            if (SetProperty(ref isEditorOpen, value))
            {
                OnPropertyChanged(nameof(IsSelectionEditorOpen));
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
        StartNewTrackCommand.RaiseCanExecuteChanged();
        EditSelectionCommand.RaiseCanExecuteChanged();
    }

    public void CloseEditor()
    {
        selectionEditLoadVersion++;
        ClearSaveValidationFields();
        IsEditorOpen = false;
        SelectedDisc = null;
        SelectedTrack = null;
        baselineDisc = null;
        baselineTrack = null;
        selectedTrackIds = Array.Empty<int>();
        selectedDiscIds = Array.Empty<int>();
    }

    public void CancelEditing()
    {
        CloseEditor();
        setStatusMessage("Editing cancelled");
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
        DeleteTrackCommand.RaiseCanExecuteChanged();
        DeleteDiscCommand.RaiseCanExecuteChanged();
        CancelCommand.RaiseCanExecuteChanged();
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

    private bool CanDeleteDisc()
    {
        return canRunCommand()
            && IsEditorOpen
            && GetDiscIdForDeletion() > 0;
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
        if (selectedRow?.TrackId is null)
        {
            return;
        }

        var disc = await LoadDiscTemplateAsync(selectedRow.DiscId);
        var track = FindTemplateTrack(disc, selectedRow.TrackId);

        if (disc is null || track is null)
        {
            return;
        }

        SetEditorState(EditorMode.EditTrack, disc, new TrackEditViewModel(track.ToModel()));
    }

    private async Task OpenNewTrackForDiscAsync(int discId, int? trackId, bool clearTitle, bool clearOpus)
    {
        var disc = await LoadDiscTemplateAsync(discId);
        var templateTrack = FindTemplateTrack(disc, trackId);

        if (disc is null)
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
        OnPropertyChanged(nameof(ModeTitle));
        OnPropertyChanged(nameof(IsDiscEditable));
        OnPropertyChanged(nameof(IsDiscIndexVisible));
        OnPropertyChanged(nameof(IsDiscIndexEditable));
        OnPropertyChanged(nameof(IsDiscIndexReadOnly));
        OnPropertyChanged(nameof(IsTrackTitleVisible));
        OnPropertyChanged(nameof(IsOpusVisible));
        OnPropertyChanged(nameof(ShouldFocusDiscTitle));
        OnPropertyChanged(nameof(ShouldFocusTrackTitle));
        OnPropertyChanged(nameof(IsSelectionEditorOpen));
        OnPropertyChanged(nameof(EditorStatusText));
        OnPropertyChanged(nameof(IsEditorStatusWarning));
        SelectedDisc = disc;
        SelectedTrack = track;
        baselineDisc = disc.ToModel();
        baselineTrack = track.ToModel();
        ClearSaveValidationFields();
        IsEditorOpen = true;
        setStatusMessage($"{ModeTitle}: {disc.Title}");
        _ = LoadEditorLookupsAsync(track.Genre);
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
        if (!await SaveCurrentAndReloadBrowserSelectionAsync())
        {
            return;
        }

        CloseEditor();
    }

    private async Task SaveAndStartNextTrackAsync()
    {
        var identity = await SaveCurrentAsync();

        if (identity is null)
        {
            return;
        }

        await reloadRowsAndSelectAsync(identity.DiscId, identity.TrackId);
        await OpenNewTrackForDiscAsync(identity.DiscId, identity.TrackId, clearTitle: false, clearOpus: true);
    }

    private async Task SaveAndStartNewDiscAsync()
    {
        var identity = await SaveCurrentAsync();

        if (identity is null)
        {
            return;
        }

        await reloadRowsAndSelectAsync(identity.DiscId, identity.TrackId);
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

    private async Task DeleteCurrentDiscAsync()
    {
        var discId = GetDiscIdForDeletion();

        if (discId is not > 0)
        {
            return;
        }

        DeletePlanModel? plan = null;

        await runBusyAsync(async () =>
        {
            plan = await editingService.PreviewDeleteDiscAsync(discId.Value);
        });

        if (plan is null || !await deleteConfirmationPrompt.ConfirmDeleteAsync(plan))
        {
            return;
        }

        DeleteResultModel? result = null;

        await runBusyAsync(async () =>
        {
            result = await editingService.DeleteDiscAsync(discId.Value);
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

        SavedTrackIdentity? identity = null;

        await runBusyAsync(async () =>
        {
            ClearSaveValidationFields();

            try
            {
                identity = editorMode switch
                {
                    EditorMode.NewDisc => await editingService.CreateDiscWithTrackAsync(CreateDiscWithSelectedTrack()),
                    EditorMode.NewTrack when IsDiscEditable => await editingService.UpdateDiscAndAddTrackAsync(
                        SelectedDisc.ToModel(),
                        SelectedTrack.ToModel()),
                    EditorMode.NewTrack => await editingService.AddTrackAsync(SelectedDisc.Id, SelectedTrack.ToModel()),
                    EditorMode.EditTrack when IsDiscEditable => await editingService.UpdateDiscAndTrackAsync(
                        SelectedDisc.ToModel(),
                        SelectedTrack.ToModel()),
                    EditorMode.EditTrack => await editingService.UpdateTrackAsync(SelectedDisc.Id, SelectedTrack.ToModel()),
                    EditorMode.EditSelection => await SaveTrackSelectionAsync(),
                    _ => null
                };
            }
            catch (MusicLibraryValidationException exception)
            {
                SetSaveValidationFields(exception.Errors);
                return;
            }

            if (identity is not null)
            {
                if (editorMode != EditorMode.EditSelection)
                {
                    setStatusMessage($"Saved {SelectedTrack.Title}");
                }

                baselineDisc = SelectedDisc.ToModel();
                baselineTrack = SelectedTrack.ToModel();
            }
        });

        return identity;
    }

    private void SetSaveValidationFields(IEnumerable<string> errors)
    {
        saveValidationFields = errors
            .SelectMany(GetValidationFields)
            .ToHashSet(StringComparer.Ordinal);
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

    private static IEnumerable<string> GetValidationFields(string error)
    {
        if (error.StartsWith("Disc title", StringComparison.OrdinalIgnoreCase))
        {
            yield return DiscTitleValidationField;
        }

        if (error.StartsWith("Disc media", StringComparison.OrdinalIgnoreCase))
        {
            yield return DiscMediaValidationField;
        }

        if (error.StartsWith("Disc label", StringComparison.OrdinalIgnoreCase))
        {
            yield return DiscLabelValidationField;
        }

        if (error.StartsWith("Disc quality", StringComparison.OrdinalIgnoreCase))
        {
            yield return DiscQualityValidationField;
        }

        if (error.StartsWith("Disc filed under", StringComparison.OrdinalIgnoreCase))
        {
            yield return DiscFiledUnderValidationField;
        }

        if (error.StartsWith("Disc file format", StringComparison.OrdinalIgnoreCase))
        {
            yield return DiscFileFormatValidationField;
        }

        if (error.StartsWith("Disc file sample rate", StringComparison.OrdinalIgnoreCase))
        {
            yield return DiscFileSampleRateValidationField;
        }

        if (error.StartsWith("Disc file bit depth", StringComparison.OrdinalIgnoreCase))
        {
            yield return DiscFileBitDepthValidationField;
        }

        if (error.StartsWith("Disc file codec", StringComparison.OrdinalIgnoreCase))
        {
            yield return DiscFileCodecValidationField;
        }

        if (error.StartsWith("Disc file bit rate", StringComparison.OrdinalIgnoreCase))
        {
            yield return DiscFileBitRateValidationField;
        }

        if (error.Contains("CD index", StringComparison.OrdinalIgnoreCase)
            || error.Contains("Disc id", StringComparison.OrdinalIgnoreCase))
        {
            yield return DiscIndexValidationField;
        }

        if (!error.StartsWith("Track ", StringComparison.OrdinalIgnoreCase))
        {
            yield break;
        }

        if (error.Contains("composer or performed by", StringComparison.OrdinalIgnoreCase))
        {
            yield return TrackComposerValidationField;
            yield return TrackPerformedByValidationField;
            yield break;
        }

        if (error.Contains("genre", StringComparison.OrdinalIgnoreCase))
        {
            yield return TrackGenreValidationField;
        }

        if (error.Contains("composer", StringComparison.OrdinalIgnoreCase))
        {
            yield return TrackComposerValidationField;
        }

        if (error.Contains("title", StringComparison.OrdinalIgnoreCase))
        {
            yield return TrackTitleValidationField;
        }

        if (error.Contains("opus", StringComparison.OrdinalIgnoreCase))
        {
            yield return TrackOpusValidationField;
        }

        if (error.Contains("conductor", StringComparison.OrdinalIgnoreCase))
        {
            yield return TrackConductorValidationField;
        }

        if (error.Contains("orchestra", StringComparison.OrdinalIgnoreCase))
        {
            yield return TrackOrchestraValidationField;
        }

        if (error.Contains("performed by", StringComparison.OrdinalIgnoreCase))
        {
            yield return TrackPerformedByValidationField;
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

    private async Task<SavedTrackIdentity?> SaveTrackSelectionAsync()
    {
        var result = await editingService.UpdateTrackSelectionAsync(CreateSelectionEditModel());

        if (result.UpdatedTrackCount > 0)
        {
            setStatusMessage($"Saved selection ({result.UpdatedTrackCount} tracks)");
        }

        return result.FirstDiscId.HasValue && result.FirstTrackId.HasValue
            ? new SavedTrackIdentity(result.FirstDiscId.Value, result.FirstTrackId.Value)
            : null;
    }

    private TrackSelectionEditModel CreateSelectionEditModel()
    {
        var disc = SelectedDisc!.ToModel();
        var track = SelectedTrack!.ToModel();

        return new TrackSelectionEditModel
        {
            TrackIds = selectedTrackIds,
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

    private DiscEditorModel CreateDiscWithSelectedTrack()
    {
        var disc = SelectedDisc!.ToModel();
        disc.Tracks.Clear();
        disc.Tracks.Add(SelectedTrack!.ToModel());
        return disc;
    }

    private Task CancelEditingAsync()
    {
        CancelEditing();
        return Task.CompletedTask;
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
        }
        catch
        {
            ComposerLookupValues = Array.Empty<EditorLookupValue>();
            ConductorLookupValues = Array.Empty<string>();
            OrchestraLookupValues = Array.Empty<string>();
            PerformerLookupValues = Array.Empty<string>();
            LabelLookupValues = Array.Empty<string>();
        }
    }

    private async void OnSelectedTrackPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TrackEditViewModel.Genre))
        {
            ClearSaveValidationField(TrackGenreValidationField);
            await LoadEditorLookupsAsync(SelectedTrack?.Genre);
            return;
        }

        switch (e.PropertyName)
        {
            case nameof(TrackEditViewModel.Composer):
                ClearSaveValidationField(TrackComposerValidationField);
                break;
            case nameof(TrackEditViewModel.Title):
                ClearSaveValidationField(TrackTitleValidationField);
                break;
            case nameof(TrackEditViewModel.Opus):
                ClearSaveValidationField(TrackOpusValidationField);
                break;
            case nameof(TrackEditViewModel.Conductor):
                ClearSaveValidationField(TrackConductorValidationField);
                break;
            case nameof(TrackEditViewModel.Orchestra):
                ClearSaveValidationField(TrackOrchestraValidationField);
                break;
            case nameof(TrackEditViewModel.PerformedBy):
                ClearSaveValidationField(TrackPerformedByValidationField);
                break;
        }
    }

    private void OnSelectedDiscPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(DiscEditViewModel.Title):
                ClearSaveValidationField(DiscTitleValidationField);
                break;
            case nameof(DiscEditViewModel.Media):
                ClearSaveValidationField(DiscMediaValidationField);
                ClearSaveValidationField(DiscFileFormatValidationField);
                ClearSaveValidationField(DiscFileSampleRateValidationField);
                ClearSaveValidationField(DiscFileBitDepthValidationField);
                ClearSaveValidationField(DiscFileCodecValidationField);
                ClearSaveValidationField(DiscFileBitRateValidationField);
                break;
            case nameof(DiscEditViewModel.DiscIndex):
            case nameof(DiscEditViewModel.DiscIndexText):
                ClearSaveValidationField(DiscIndexValidationField);
                break;
            case nameof(DiscEditViewModel.Label):
                ClearSaveValidationField(DiscLabelValidationField);
                break;
            case nameof(DiscEditViewModel.Quality):
                ClearSaveValidationField(DiscQualityValidationField);
                break;
            case nameof(DiscEditViewModel.FiledUnder):
                ClearSaveValidationField(DiscFiledUnderValidationField);
                break;
            case nameof(DiscEditViewModel.FileFormat):
                ClearSaveValidationField(DiscFileFormatValidationField);
                break;
            case nameof(DiscEditViewModel.FileSampleRate):
                ClearSaveValidationField(DiscFileSampleRateValidationField);
                break;
            case nameof(DiscEditViewModel.FileBitDepth):
                ClearSaveValidationField(DiscFileBitDepthValidationField);
                break;
            case nameof(DiscEditViewModel.FileCodec):
                ClearSaveValidationField(DiscFileCodecValidationField);
                break;
            case nameof(DiscEditViewModel.FileBitRate):
                ClearSaveValidationField(DiscFileBitRateValidationField);
                break;
        }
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

    private int? GetDiscIdForDeletion()
    {
        if (editorMode == EditorMode.EditTrack)
        {
            return SelectedDisc?.Id > 0 ? SelectedDisc.Id : null;
        }

        if (editorMode == EditorMode.EditSelection && selectedDiscIds.Count == 1)
        {
            return selectedDiscIds.Single();
        }

        return null;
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
