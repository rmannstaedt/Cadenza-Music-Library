using Cadenza.Presentation.Commands;
using Cadenza.Presentation.Services;

namespace Cadenza.Presentation.ViewModels;

// Owns the bounded text-size offset and the commands that persist the user's choice.
public sealed class TextSizeSettingsViewModel : ObservableObject
{
    public const int MinimumOffset = -2;
    public const int MaximumOffset = 4;

    private readonly IUserSettingsStore userSettingsStore;
    private int offset;

    // Restores the remembered offset and binds the configured text-size actions.
    public TextSizeSettingsViewModel(IUserSettingsStore userSettingsStore)
    {
        this.userSettingsStore = userSettingsStore;
        offset = Math.Clamp(
            userSettingsStore.LoadUiState()?.TextSizeOffset ?? 0,
            MinimumOffset,
            MaximumOffset);

        DecreaseCommand = new RelayCommand(() => SetOffset(offset - 1), () => offset > MinimumOffset);
        ResetCommand = new RelayCommand(() => SetOffset(0), () => offset != 0);
        IncreaseCommand = new RelayCommand(() => SetOffset(offset + 1), () => offset < MaximumOffset);
    }

    public int Offset => offset;

    public string DisplayText => offset == 0 ? "default" : $"{offset:+#;-#}";

    public string MenuHeader => $"Text size ({DisplayText})";

    public RelayCommand DecreaseCommand { get; }

    public RelayCommand ResetCommand { get; }

    public RelayCommand IncreaseCommand { get; }

    private void SetOffset(int value)
    {
        value = Math.Clamp(value, MinimumOffset, MaximumOffset);

        if (!SetProperty(ref offset, value, nameof(Offset)))
        {
            return;
        }

        var state = userSettingsStore.LoadUiState() ?? new StoredUiState();
        state.TextSizeOffset = offset;
        userSettingsStore.SaveUiState(state);

        OnPropertyChanged(nameof(DisplayText));
        OnPropertyChanged(nameof(MenuHeader));
        DecreaseCommand.RaiseCanExecuteChanged();
        ResetCommand.RaiseCanExecuteChanged();
        IncreaseCommand.RaiseCanExecuteChanged();
    }
}
