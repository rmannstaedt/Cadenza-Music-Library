using System.IO;
using MusicLibrary.Presentation.Commands;
using MusicLibrary.Presentation.Services;

namespace MusicLibrary.Presentation.ViewModels;

public sealed class ResonicPlayerSettingsViewModel : ObservableObject
{
    private readonly IUserSettingsStore userSettingsStore;
    private readonly IResonicPlayerPathPicker? pathPicker;
    private string? executablePath;

    public ResonicPlayerSettingsViewModel(
        IUserSettingsStore userSettingsStore,
        IResonicPlayerPathPicker? pathPicker)
    {
        this.userSettingsStore = userSettingsStore;
        this.pathPicker = pathPicker;
        executablePath = Normalize(userSettingsStore.LoadUiState()?.ResonicPlayerExecutablePath);
        SelectExecutableCommand = new AsyncRelayCommand(
            SelectExecutableAsync,
            () => this.pathPicker is not null);
        ClearExecutableCommand = new RelayCommand(
            () => SetExecutablePath(null),
            () => IsConfigured);
    }

    public string? ExecutablePath => executablePath;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(executablePath);

    public string MenuHeader => IsConfigured
        ? $"Resonic Player ({Path.GetFileName(executablePath)})"
        : "Resonic Player (not configured)";

    public AsyncRelayCommand SelectExecutableCommand { get; }

    public RelayCommand ClearExecutableCommand { get; }

    private async Task SelectExecutableAsync()
    {
        if (pathPicker is null)
        {
            return;
        }

        var selectedPath = await pathPicker.SelectExecutableAsync(executablePath);
        if (!string.IsNullOrWhiteSpace(selectedPath))
        {
            SetExecutablePath(selectedPath);
        }
    }

    private void SetExecutablePath(string? value)
    {
        value = Normalize(value);
        if (!SetProperty(ref executablePath, value, nameof(ExecutablePath)))
        {
            return;
        }

        var state = userSettingsStore.LoadUiState() ?? new StoredUiState();
        state.ResonicPlayerExecutablePath = executablePath;
        userSettingsStore.SaveUiState(state);
        OnPropertyChanged(nameof(IsConfigured));
        OnPropertyChanged(nameof(MenuHeader));
        ClearExecutableCommand.RaiseCanExecuteChanged();
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
