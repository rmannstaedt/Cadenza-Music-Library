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
    private readonly Action<string> setStatusMessage;
    private LibraryViewRow? selectedRow;
    private DiscEditViewModel? selectedDisc;
    private bool isEditorOpen;

    public DiscEditorWorkspaceViewModel(
        IMusicLibraryEditingService editingService,
        Func<Func<Task>, Task> runBusyAsync,
        Func<bool> canRunCommand,
        Func<Task> reloadRowsAsync,
        Action<string> setStatusMessage)
    {
        this.editingService = editingService;
        this.runBusyAsync = runBusyAsync;
        this.canRunCommand = canRunCommand;
        this.reloadRowsAsync = reloadRowsAsync;
        this.setStatusMessage = setStatusMessage;

        DiscQualities = new[] { string.Empty }
            .Concat(Enum.GetNames<DiscQuality>().Where(name => name != nameof(DiscQuality.Unknown)))
            .ToArray();
        TrackGenres = new[] { string.Empty }
            .Concat(Enum.GetNames<TrackGenre>().Where(name => name != nameof(TrackGenre.Unknown)))
            .ToArray();

        EditSelectionCommand = new AsyncRelayCommand(OpenEditorAsync, () => canRunCommand() && selectedRow is not null);
        SaveCommand = new AsyncRelayCommand(SaveAsync, () => canRunCommand() && IsEditorOpen && SelectedDisc is not null);
        CancelCommand = new AsyncRelayCommand(CancelEditingAsync, () => canRunCommand() && IsEditorOpen);
    }

    public IReadOnlyCollection<string> DiscQualities { get; }

    public IReadOnlyCollection<string> TrackGenres { get; }

    public AsyncRelayCommand EditSelectionCommand { get; }

    public AsyncRelayCommand SaveCommand { get; }

    public AsyncRelayCommand CancelCommand { get; }

    public DiscEditViewModel? SelectedDisc
    {
        get => selectedDisc;
        private set
        {
            if (SetProperty(ref selectedDisc, value))
            {
                SaveCommand.RaiseCanExecuteChanged();
                CancelCommand.RaiseCanExecuteChanged();
                EditSelectionCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsEditorOpen
    {
        get => isEditorOpen;
        private set
        {
            if (SetProperty(ref isEditorOpen, value))
            {
                SaveCommand.RaiseCanExecuteChanged();
                CancelCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public void SelectRow(LibraryViewRow? row)
    {
        selectedRow = row;
        EditSelectionCommand.RaiseCanExecuteChanged();

        if (IsEditorOpen)
        {
            _ = LoadSelectedDiscAsync();
        }
    }

    public void CloseEditor()
    {
        IsEditorOpen = false;
        SelectedDisc = null;
    }

    public void RefreshCommands()
    {
        EditSelectionCommand.RaiseCanExecuteChanged();
        SaveCommand.RaiseCanExecuteChanged();
        CancelCommand.RaiseCanExecuteChanged();
    }

    private async Task LoadSelectedDiscAsync()
    {
        var row = selectedRow;

        if (row is null)
        {
            SelectedDisc = null;
            return;
        }

        var discId = row.DiscId;
        var displayTitle = row.DiscTitle;

        await runBusyAsync(async () =>
        {
            var disc = await editingService.GetDiscForEditingAsync(discId);

            if (!IsEditorOpen || selectedRow?.DiscId != discId)
            {
                return;
            }

            SelectedDisc = disc is null ? null : new DiscEditViewModel(disc);
            setStatusMessage(SelectedDisc is null ? "Disc not found" : $"Editing {displayTitle}");
        });
    }

    private async Task OpenEditorAsync()
    {
        if (selectedRow is null)
        {
            return;
        }

        IsEditorOpen = true;
        await LoadSelectedDiscAsync();
    }

    private async Task CancelEditingAsync()
    {
        await LoadSelectedDiscAsync();
        CloseEditor();
        setStatusMessage(selectedRow is null
            ? "Editing cancelled"
            : $"Editing cancelled for {selectedRow.DiscTitle}");
    }

    private async Task SaveAsync()
    {
        if (SelectedDisc is null)
        {
            return;
        }

        await runBusyAsync(async () =>
        {
            await editingService.SaveDiscAsync(SelectedDisc.ToModel());
            setStatusMessage($"Saved {SelectedDisc.Title}");
            await reloadRowsAsync();
        });
    }
}
