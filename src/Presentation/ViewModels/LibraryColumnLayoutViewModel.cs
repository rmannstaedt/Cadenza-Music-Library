using System.Windows;
using System.Windows.Controls;
using Cadenza.Presentation.Services;
using static Cadenza.Presentation.ViewModels.LibraryGridLayout;

namespace Cadenza.Presentation.ViewModels;

// Owns each catalog view's columns, layout, and remembered widths for WPF to apply.
public sealed class LibraryColumnLayoutViewModel : ObservableObject
{
    private readonly IUserSettingsStore userSettingsStore;
    private readonly Action<string> reportError;
    private readonly Dictionary<string, Dictionary<string, DataGridLength>> columnWidths = new();
    private LibraryViewOption selectedView;

    // Loads width preferences and exposes the selected view's layout before the grid builds its columns.
    public LibraryColumnLayoutViewModel(
        LibraryViewOption selectedView,
        IUserSettingsStore userSettingsStore,
        Action<string> reportError)
    {
        this.selectedView = selectedView;
        this.userSettingsStore = userSettingsStore;
        this.reportError = reportError;
        LoadColumnWidths();
    }

    public bool ShowDiscIndexColumn => CurrentColumnOrder.Contains(DiscIndexColumnName);

    public bool ShowTitleColumn => CurrentColumnOrder.Contains(TitleColumnName);

    public string TitleColumnHeader => LibraryGridLayout.IsModernView(selectedView) ? "disc title" : "track title";

    public bool ShowPerformedByColumn => CurrentColumnOrder.Contains(PerformedByColumnName);

    public bool ShowConductorColumn => CurrentColumnOrder.Contains(ConductorColumnName);

    public bool ShowOrchestraColumn => CurrentColumnOrder.Contains(OrchestraColumnName);

    public bool ShowOpusColumn => CurrentColumnOrder.Contains(OpusColumnName);

    public bool ShowGenreColumn => CurrentColumnOrder.Contains(GenreColumnName);

    public int DiscIndexColumnDisplayIndex => GetColumnDisplayIndex(DiscIndexColumnName);

    public int TitleColumnDisplayIndex => GetColumnDisplayIndex(TitleColumnName);

    public int OpusColumnDisplayIndex => GetColumnDisplayIndex(OpusColumnName);

    public int ConductorColumnDisplayIndex => GetColumnDisplayIndex(ConductorColumnName);

    public int OrchestraColumnDisplayIndex => GetColumnDisplayIndex(OrchestraColumnName);

    public int PerformedByColumnDisplayIndex => GetColumnDisplayIndex(PerformedByColumnName);

    public int GenreColumnDisplayIndex => GetColumnDisplayIndex(GenreColumnName);

    public Thickness RowDiscIndexMargin => GetRowColumnMargin(DiscIndexColumnName);

    public Thickness RowTitleMargin => GetRowColumnMargin(TitleColumnName);

    public Thickness RowOpusMargin => GetRowColumnMargin(OpusColumnName);

    public Thickness RowConductorMargin => GetRowColumnMargin(ConductorColumnName);

    public Thickness RowOrchestraMargin => GetRowColumnMargin(OrchestraColumnName);

    public Thickness RowPerformedByMargin => GetRowColumnMargin(PerformedByColumnName);

    public Thickness RowGenreMargin => GetRowColumnMargin(GenreColumnName);

    public DataGridLength DiscIndexColumnWidth => GetColumnWidth(DiscIndexColumnName);

    public DataGridLength TitleColumnWidth => GetColumnWidth(TitleColumnName);

    public DataGridLength OpusColumnWidth => GetColumnWidth(OpusColumnName);

    public DataGridLength ConductorColumnWidth => GetColumnWidth(ConductorColumnName);

    public DataGridLength OrchestraColumnWidth => GetColumnWidth(OrchestraColumnName);

    public DataGridLength PerformedByColumnWidth => GetColumnWidth(PerformedByColumnName);

    public DataGridLength GenreColumnWidth => GetColumnWidth(GenreColumnName);

    private bool ShouldIndentRows => LibraryGridLayout.ShouldIndentRows(selectedView);

    private string[] CurrentColumnOrder => LibraryGridLayout.GetColumnOrder(selectedView);

    // Publishes the layout for the selected view so WPF can rebuild its columns.
    public void SelectView(LibraryViewOption viewOption)
    {
        selectedView = viewOption;
        RaiseLayoutChanged();
    }

    // Checks whether the active view's layout includes the named column.
    public bool IsColumnVisible(string columnName)
    {
        return CurrentColumnOrder.Contains(columnName);
    }

    // Supplies the column's display order for dynamic WPF column construction.
    public int GetDisplayIndex(string columnName)
    {
        return GetColumnDisplayIndex(columnName);
    }

    // Chooses the remembered usable width or the default for the active view.
    public DataGridLength GetWidth(string columnName)
    {
        return GetColumnWidth(columnName);
    }

    // Returns columns in the order the grid should display and build them.
    public IReadOnlyList<string> GetVisibleColumnNames()
    {
        return CurrentColumnOrder;
    }

    // Persists a valid user width under the stable active-view key.
    public void SaveColumnWidth(string columnName, double width)
    {
        if (!DefaultColumnOrder.Contains(columnName) || !IsColumnVisible(columnName))
        {
            return;
        }

        if (!IsSavableColumnWidth(width))
        {
            return;
        }

        GetColumnWidthsForCurrentView()[columnName] = new DataGridLength(width);
        SaveColumnWidths();
    }

    private int GetColumnDisplayIndex(string columnName)
    {
        var orderedColumns = CurrentColumnOrder
            .Concat(DefaultColumnOrder.Where(defaultColumn => !CurrentColumnOrder.Contains(defaultColumn)))
            .ToArray();

        return Array.IndexOf(orderedColumns, columnName);
    }

    private DataGridLength GetColumnWidth(string columnName)
    {
        if (GetColumnWidthsForCurrentView().TryGetValue(columnName, out var width)
            && IsUsableStoredColumnWidth(width))
        {
            return width;
        }

        return LibraryGridLayout.GetDefaultColumnWidth(columnName, CurrentColumnOrder);
    }

    private static bool IsSavableColumnWidth(double width)
    {
        return !double.IsNaN(width)
            && !double.IsInfinity(width)
            && width >= MinimumStoredColumnWidth;
    }

    private static bool IsUsableStoredColumnWidth(DataGridLength width)
    {
        return width.IsAbsolute
            && !double.IsNaN(width.Value)
            && !double.IsInfinity(width.Value)
            && width.Value >= MinimumStoredColumnWidth;
    }

    private Dictionary<string, DataGridLength> GetColumnWidthsForCurrentView()
    {
        var viewKey = $"{selectedView.CategoryName}\\{selectedView.Name}";

        if (!columnWidths.TryGetValue(viewKey, out var widths))
        {
            widths = new Dictionary<string, DataGridLength>();
            columnWidths.Add(viewKey, widths);
        }

        return widths;
    }

    private void LoadColumnWidths()
    {
        try
        {
            foreach (var viewWidths in userSettingsStore.LoadColumnWidths())
            {
                columnWidths[viewWidths.Key] = viewWidths.Value;
            }
        }
        catch (Exception)
        {
            columnWidths.Clear();
        }
    }

    private void SaveColumnWidths()
    {
        try
        {
            userSettingsStore.SaveColumnWidths(columnWidths);
        }
        catch (Exception exception)
        {
            reportError($"Could not save column widths: {exception.Message}");
        }
    }

    private Thickness GetRowColumnMargin(string columnName)
    {
        return ShouldIndentRows && CurrentColumnOrder.FirstOrDefault() == columnName
            ? new Thickness(28, 0, 0, 0)
            : new Thickness(0);
    }

    private void RaiseLayoutChanged()
    {
        OnPropertyChanged(nameof(ShowDiscIndexColumn));
        OnPropertyChanged(nameof(ShowTitleColumn));
        OnPropertyChanged(nameof(TitleColumnHeader));
        OnPropertyChanged(nameof(ShowPerformedByColumn));
        OnPropertyChanged(nameof(ShowConductorColumn));
        OnPropertyChanged(nameof(ShowOrchestraColumn));
        OnPropertyChanged(nameof(ShowOpusColumn));
        OnPropertyChanged(nameof(ShowGenreColumn));
        OnPropertyChanged(nameof(DiscIndexColumnDisplayIndex));
        OnPropertyChanged(nameof(TitleColumnDisplayIndex));
        OnPropertyChanged(nameof(OpusColumnDisplayIndex));
        OnPropertyChanged(nameof(ConductorColumnDisplayIndex));
        OnPropertyChanged(nameof(OrchestraColumnDisplayIndex));
        OnPropertyChanged(nameof(PerformedByColumnDisplayIndex));
        OnPropertyChanged(nameof(GenreColumnDisplayIndex));
        OnPropertyChanged(nameof(RowDiscIndexMargin));
        OnPropertyChanged(nameof(RowTitleMargin));
        OnPropertyChanged(nameof(RowOpusMargin));
        OnPropertyChanged(nameof(RowConductorMargin));
        OnPropertyChanged(nameof(RowOrchestraMargin));
        OnPropertyChanged(nameof(RowPerformedByMargin));
        OnPropertyChanged(nameof(RowGenreMargin));
        OnPropertyChanged(nameof(DiscIndexColumnWidth));
        OnPropertyChanged(nameof(TitleColumnWidth));
        OnPropertyChanged(nameof(OpusColumnWidth));
        OnPropertyChanged(nameof(ConductorColumnWidth));
        OnPropertyChanged(nameof(OrchestraColumnWidth));
        OnPropertyChanged(nameof(PerformedByColumnWidth));
        OnPropertyChanged(nameof(GenreColumnWidth));
    }
}
