using System.Windows.Controls;
using Cadenza.Application.Filesystem;

namespace Cadenza.Presentation.Services;

// Abstracts per-workstation preferences used by browse, Folder Tree, and editor view models.
public interface IUserSettingsStore
{
    // Loads remembered widths by persisted view key for a new column layout.
    Dictionary<string, Dictionary<string, DataGridLength>> LoadColumnWidths();

    // Persists the per-view widths supplied by the layout owner.
    void SaveColumnWidths(Dictionary<string, Dictionary<string, DataGridLength>> columnWidths);

    // Loads the saved workspace preferences when a valid profile state exists.
    StoredUiState? LoadUiState();

    // Persists the supplied workspace preferences for later launches.
    void SaveUiState(StoredUiState state);
}

// Carries serializable workstation UI preferences independently of the SQL catalog.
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
    public StoredWindowSize? ManageGenresWindowSize { get; set; }

    public string? FolderTreeSelectedTabKey { get; set; }

    public Dictionary<string, Dictionary<string, double>>? FolderTreeColumnWidths { get; set; }

    public Dictionary<string, string>? FolderTreeSelectedTabKeys { get; set; }

    public Dictionary<string, Dictionary<string, Dictionary<string, double>>>? FolderTreeColumnWidthsByGenre { get; set; }
}

// Converts between the persisted tier string and the workspace's selected scope.
public static class LibraryDataScopeSettings
{
    // Resolves a recognized setting and uses ALL for an absent or invalid scope value.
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

    // Stores the scope as its stable enum name for the next session.
    public static void Store(StoredUiState state, LibraryDataScope scope)
    {
        ArgumentNullException.ThrowIfNull(state);

        state.SelectedDataScope = scope.ToString();
    }
}

// Identifies the remembered navigation view using stable category, view, and optional genre keys.
public sealed record StoredSelectedView(string CategoryName, string Name, string? GenreFilter);

// Remembers the dimensions of a dialog whose position is determined by its owner.
public sealed record StoredWindowSize(double Width, double Height);

// Preserves restorable window geometry separately from the maximized state.
public sealed record StoredWindowBounds(
    double Left,
    double Top,
    double Width,
    double Height,
    bool IsMaximized);
