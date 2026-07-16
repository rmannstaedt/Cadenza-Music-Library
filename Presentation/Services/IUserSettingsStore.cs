using System.Windows.Controls;

namespace MusicLibrary.Presentation.Services;

public interface IUserSettingsStore
{
    Dictionary<string, Dictionary<string, DataGridLength>> LoadColumnWidths();

    void SaveColumnWidths(Dictionary<string, Dictionary<string, DataGridLength>> columnWidths);

    StoredUiState? LoadUiState();

    void SaveUiState(StoredUiState state);
}

public sealed class StoredUiState
{
    public int? TextSizeOffset { get; set; }

    public string? ResonicPlayerExecutablePath { get; set; }

    public StoredSelectedView? SelectedView { get; set; }

    public StoredWindowBounds? WindowBounds { get; set; }

    public StoredWindowBounds? EditorWindowBounds { get; set; }

    public string? FolderTreeSelectedTabKey { get; set; }

    public Dictionary<string, Dictionary<string, double>>? FolderTreeColumnWidths { get; set; }

    public Dictionary<string, string>? FolderTreeSelectedTabKeys { get; set; }

    public Dictionary<string, Dictionary<string, Dictionary<string, double>>>? FolderTreeColumnWidthsByGenre { get; set; }
}

public sealed record StoredSelectedView(string CategoryName, string Name, string? GenreFilter);

public sealed record StoredWindowBounds(
    double Left,
    double Top,
    double Width,
    double Height,
    bool IsMaximized);
