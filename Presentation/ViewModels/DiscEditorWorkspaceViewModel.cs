using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Models;
using MusicLibrary.Domain.Enums;
using MusicLibrary.Presentation.Commands;

namespace MusicLibrary.Presentation.ViewModels;

public sealed class DiscEditorWorkspaceViewModel : ObservableObject
{
    private readonly IMusicLibraryEditingService editingService;
    private readonly Func<Func<Task>, Task> runBusyAsync;
    private readonly Func<bool> canRunCommand;
    private readonly Func<Task> reloadRowsAsync;
    private readonly Func<int, int, Task> reloadRowsAndSelectAsync;
    private readonly Action<string> setStatusMessage;
    private LibraryViewRow? selectedRow;
    private DiscEditViewModel? selectedDisc;
    private TrackEditViewModel? selectedTrack;
    private DiscEditorModel? baselineDisc;
    private TrackEditorModel? baselineTrack;
    private IReadOnlyCollection<EditorLookupValue> composerLookupValues = Array.Empty<EditorLookupValue>();
    private IReadOnlyCollection<string> conductorLookupValues = Array.Empty<string>();
    private IReadOnlyCollection<string> orchestraLookupValues = Array.Empty<string>();
    private IReadOnlyCollection<string> performerLookupValues = Array.Empty<string>();
    private IReadOnlyCollection<string> labelLookupValues = Array.Empty<string>();
    private EditorMode editorMode = EditorMode.NewDisc;
    private bool isDiscEditingEnabled = true;
    private bool isEditorOpen;

    public DiscEditorWorkspaceViewModel(
        IMusicLibraryEditingService editingService,
        Func<Func<Task>, Task> runBusyAsync,
        Func<bool> canRunCommand,
        Func<Task> reloadRowsAsync,
        Func<int, int, Task> reloadRowsAndSelectAsync,
        Action<string> setStatusMessage)
    {
        this.editingService = editingService;
        this.runBusyAsync = runBusyAsync;
        this.canRunCommand = canRunCommand;
        this.reloadRowsAsync = reloadRowsAsync;
        this.reloadRowsAndSelectAsync = reloadRowsAndSelectAsync;
        this.setStatusMessage = setStatusMessage;

        DiscQualities = new[] { string.Empty }
            .Concat(Enum.GetNames<DiscQuality>().Where(name => name != nameof(DiscQuality.Unknown)))
            .ToArray();
        TrackGenres = new[] { string.Empty }
            .Concat(Enum.GetNames<TrackGenre>().Where(name => name != nameof(TrackGenre.Unknown)))
            .ToArray();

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
        CancelCommand = new AsyncRelayCommand(CancelEditingAsync, () => canRunCommand() && IsEditorOpen);
    }

    public IReadOnlyCollection<string> DiscQualities { get; }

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

    public AsyncRelayCommand CancelCommand { get; }

    public DiscEditViewModel? SelectedDisc
    {
        get => selectedDisc;
        private set
        {
            if (SetProperty(ref selectedDisc, value))
            {
                RefreshCommands();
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
        EditorMode.NewDisc => "New CD",
        EditorMode.NewTrack => "New Music",
        EditorMode.EditTrack => "Edit Music",
        _ => "Music"
    };

    public bool IsDiscEditable => isDiscEditingEnabled;

    public bool IsDiscIndexVisible => editorMode != EditorMode.NewDisc;

    public bool ShouldFocusDiscTitle => editorMode == EditorMode.NewDisc;

    public bool ShouldFocusTrackTitle => editorMode != EditorMode.NewDisc;

    public bool IsEditorOpen
    {
        get => isEditorOpen;
        private set
        {
            if (SetProperty(ref isEditorOpen, value))
            {
                RefreshCommands();
            }
        }
    }

    public bool HasUnsavedChanges => IsEditorOpen
        && SelectedDisc is not null
        && SelectedTrack is not null
        && (!DiscEquals(SelectedDisc.ToModel(), baselineDisc)
            || !TrackEquals(SelectedTrack.ToModel(), baselineTrack));

    public void SelectRow(LibraryViewRow? row)
    {
        selectedRow = row;
        StartNewTrackCommand.RaiseCanExecuteChanged();
        EditSelectionCommand.RaiseCanExecuteChanged();
    }

    public void CloseEditor()
    {
        IsEditorOpen = false;
        SelectedDisc = null;
        SelectedTrack = null;
        baselineDisc = null;
        baselineTrack = null;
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
        CancelCommand.RaiseCanExecuteChanged();
    }

    public Task OpenEditTrackForCurrentSelectionAsync()
    {
        return OpenEditTrackAsync();
    }

    public async Task<bool> SaveCurrentForSelectionChangeAsync()
    {
        return await SaveCurrentAsync() is not null;
    }

    private bool CanSave()
    {
        return canRunCommand() && IsEditorOpen && SelectedDisc is not null && SelectedTrack is not null;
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
            CreateNewTrack(templateTrack, discId: 0, clearOpus: false));
    }

    private async Task OpenNewTrackAsync()
    {
        if (selectedRow is null)
        {
            return;
        }

        await OpenNewTrackForDiscAsync(selectedRow.DiscId, selectedRow.TrackId, clearOpus: false);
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

    private async Task OpenNewTrackForDiscAsync(int discId, int? trackId, bool clearOpus)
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
            CreateNewTrack(templateTrack, disc.Id, clearOpus));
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
        isDiscEditingEnabled = mode == EditorMode.NewDisc;
        OnPropertyChanged(nameof(ModeTitle));
        OnPropertyChanged(nameof(IsDiscEditable));
        OnPropertyChanged(nameof(IsDiscIndexVisible));
        OnPropertyChanged(nameof(ShouldFocusDiscTitle));
        OnPropertyChanged(nameof(ShouldFocusTrackTitle));
        SelectedDisc = disc;
        SelectedTrack = track;
        baselineDisc = disc.ToModel();
        baselineTrack = track.ToModel();
        IsEditorOpen = true;
        setStatusMessage($"{ModeTitle}: {disc.Title}");
        _ = LoadEditorLookupsAsync(track.Genre);
    }

    private static DiscEditViewModel CreateNewDisc(DiscEditViewModel? template, TrackEditViewModel? templateTrack)
    {
        var model = new DiscEditorModel
        {
            Title = template?.Title ?? string.Empty,
            Label = template?.Label ?? string.Empty,
            Quality = template?.Quality ?? string.Empty,
            NotesMarkdown = template?.NotesMarkdown ?? string.Empty
        };
        model.Tracks.Add(CreateNewTrack(templateTrack, discId: 0, clearOpus: false).ToModel());
        return new DiscEditViewModel(model);
    }

    private static TrackEditViewModel CreateNewTrack(TrackEditViewModel? template, int discId, bool clearOpus)
    {
        return new TrackEditViewModel(new TrackEditorModel
        {
            DiscId = discId,
            Genre = template?.Genre ?? string.Empty,
            Composer = template?.Composer ?? string.Empty,
            Opus = clearOpus ? null : template?.Opus,
            Title = template?.Title ?? string.Empty,
            Conductor = template?.Conductor,
            Orchestra = template?.Orchestra,
            FiledUnder = template?.FiledUnder,
            PerformedBy = template?.ToModel().PerformedBy,
            NotesMarkdown = template?.NotesMarkdown ?? string.Empty
        });
    }

    private async Task SaveAndCloseAsync()
    {
        var identity = await SaveCurrentAsync();

        if (identity is null)
        {
            return;
        }

        await reloadRowsAndSelectAsync(identity.DiscId, identity.TrackId);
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
        await OpenNewTrackForDiscAsync(identity.DiscId, identity.TrackId, clearOpus: true);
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
        RefreshCommands();
        return Task.CompletedTask;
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
                _ => null
            };

            if (identity is not null)
            {
                setStatusMessage($"Saved {SelectedTrack.Title}");
                baselineDisc = SelectedDisc.ToModel();
                baselineTrack = SelectedTrack.ToModel();
            }
        });

        return identity;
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
            await LoadEditorLookupsAsync(SelectedTrack?.Genre);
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
            && left.Title == right.Title
            && left.Label == right.Label
            && left.Quality == right.Quality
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
            && left.FiledUnder == right.FiledUnder
            && left.PerformedBy == right.PerformedBy
            && left.NotesMarkdown == right.NotesMarkdown;
    }

    private enum EditorMode
    {
        NewDisc,
        NewTrack,
        EditTrack
    }
}
