using Cadenza.Presentation.Commands;
using Cadenza.Presentation.Services;

namespace Cadenza.Presentation.ViewModels;

// Owns the remembered catalog double-click and media-key preferences exposed in Settings.
public sealed class LibraryInteractionSettingsViewModel : ObservableObject
{
    private readonly IUserSettingsStore userSettingsStore;
    private readonly Action<string> reportError;
    private CatalogRowDoubleClickAction doubleClickAction;
    private MediaKeyHandlingMode mediaKeyHandling;

    // Restores interaction commands from local state and reports persistence errors through the shell.
    public LibraryInteractionSettingsViewModel(
        IUserSettingsStore userSettingsStore,
        Action<string>? reportError = null)
    {
        this.userSettingsStore = userSettingsStore;
        this.reportError = reportError ?? (_ => { });

        var state = LoadUiState();
        doubleClickAction = UserInteractionSettings.ResolveDoubleClickAction(state);
        mediaKeyHandling = UserInteractionSettings.ResolveMediaKeyHandling(state);

        SelectOpenInEditorCommand = new RelayCommand(
            () => SetDoubleClickAction(CatalogRowDoubleClickAction.OpenInEditor));
        SelectPlayDiscCommand = new RelayCommand(
            () => SetDoubleClickAction(CatalogRowDoubleClickAction.PlayDisc));
        ToggleAlternateMediaKeyHandlingCommand = new RelayCommand(ToggleAlternateMediaKeyHandling);
    }

    public CatalogRowDoubleClickAction DoubleClickAction => doubleClickAction;

    public bool IsOpenInEditorSelected =>
        DoubleClickAction == CatalogRowDoubleClickAction.OpenInEditor;

    public bool IsPlayDiscSelected =>
        DoubleClickAction == CatalogRowDoubleClickAction.PlayDisc;

    public bool UseAlternateMediaKeyHandling =>
        mediaKeyHandling == MediaKeyHandlingMode.Alternate;

    public RelayCommand SelectOpenInEditorCommand { get; }

    public RelayCommand SelectPlayDiscCommand { get; }

    public RelayCommand ToggleAlternateMediaKeyHandlingCommand { get; }

    private void SetDoubleClickAction(CatalogRowDoubleClickAction value)
    {
        if (!SetProperty(ref doubleClickAction, value, nameof(DoubleClickAction)))
        {
            return;
        }

        OnPropertyChanged(nameof(IsOpenInEditorSelected));
        OnPropertyChanged(nameof(IsPlayDiscSelected));
        Save();
    }

    private void ToggleAlternateMediaKeyHandling()
    {
        var value = UseAlternateMediaKeyHandling
            ? MediaKeyHandlingMode.Standard
            : MediaKeyHandlingMode.Alternate;

        if (!SetProperty(ref mediaKeyHandling, value, nameof(UseAlternateMediaKeyHandling)))
        {
            return;
        }

        Save();
    }

    private StoredUiState? LoadUiState()
    {
        try
        {
            return userSettingsStore.LoadUiState();
        }
        catch (Exception exception)
        {
            reportError($"Could not load interaction settings: {exception.Message}");
            return null;
        }
    }

    private void Save()
    {
        try
        {
            var state = userSettingsStore.LoadUiState() ?? new StoredUiState();
            UserInteractionSettings.Store(state, doubleClickAction, mediaKeyHandling);
            userSettingsStore.SaveUiState(state);
        }
        catch (Exception exception)
        {
            reportError($"Could not save interaction settings: {exception.Message}");
        }
    }
}
