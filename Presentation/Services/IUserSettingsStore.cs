using System.Windows.Controls;
using MusicLibrary.Application.Filesystem;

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

    public int? FolderTreeTabDefaultsVersion { get; set; }

    public string? SelectedDataScope { get; set; }

    public string? DoubleClickAction { get; set; }

    public string? MediaKeyHandling { get; set; }

    public StoredSelectedView? SelectedView { get; set; }

    public StoredWindowBounds? WindowBounds { get; set; }

    public StoredWindowBounds? EditorWindowBounds { get; set; }

    public string? FolderTreeSelectedTabKey { get; set; }

    public Dictionary<string, Dictionary<string, double>>? FolderTreeColumnWidths { get; set; }

    public Dictionary<string, string>? FolderTreeSelectedTabKeys { get; set; }

    public Dictionary<string, Dictionary<string, Dictionary<string, double>>>? FolderTreeColumnWidthsByGenre { get; set; }
}

public static class LibraryDataScopeSettings
{
    public static LibraryDataScope Resolve(StoredUiState? state)
    {
        return Enum.TryParse<LibraryDataScope>(
                state?.SelectedDataScope,
                ignoreCase: true,
                out var scope)
            && Enum.IsDefined(scope)
                ? scope
                : LibraryDataScope.All;
    }

    public static void Store(StoredUiState state, LibraryDataScope scope)
    {
        ArgumentNullException.ThrowIfNull(state);

        state.SelectedDataScope = scope.ToString();
    }
}

public sealed record StoredSelectedView(string CategoryName, string Name, string? GenreFilter);

public sealed record StoredWindowBounds(
    double Left,
    double Top,
    double Width,
    double Height,
    bool IsMaximized);
