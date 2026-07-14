using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Presentation.Commands;

namespace MusicLibrary.Presentation.ViewModels;

public sealed class FolderTreePaneViewModel : ObservableObject
{
    private readonly Func<FolderTreePaneViewModel, bool, Task> refreshAsync;
    private readonly Action<FolderTreePaneViewModel> requestDetach;
    private readonly Action<FolderTreePaneViewModel> requestReattach;
    private readonly Action<FolderTreePaneViewModel, string, double> saveColumnWidth;
    private readonly BulkObservableCollection<FolderTreeRowViewModel> mutableRows;
    private string searchText = string.Empty;
    private string statusText = "Last-known SQL paths";
    private bool isRefreshing;
    private bool isDetached;
    private IReadOnlyCollection<FolderTreeRowViewModel> selectedRows = [];
    private CancellationTokenSource? refreshCancellation;
    private string activeSortColumnName = nameof(FolderTreeRowViewModel.PhysicalTrackIndex);
    private ListSortDirection activeSortDirection = ListSortDirection.Ascending;

    public FolderTreePaneViewModel(
        string key,
        string header,
        string toolTip,
        string? rootKey,
        Func<FolderTreePaneViewModel, bool, Task> refreshAsync,
        Action<FolderTreePaneViewModel> requestDetach,
        Action<FolderTreePaneViewModel> requestReattach,
        Action<FolderTreePaneViewModel, string, double> saveColumnWidth,
        string scopeText = "")
    {
        Key = key;
        Header = header;
        ToolTip = toolTip;
        RootKey = rootKey;
        ScopeText = scopeText;
        this.refreshAsync = refreshAsync;
        this.requestDetach = requestDetach;
        this.requestReattach = requestReattach;
        this.saveColumnWidth = saveColumnWidth;
        mutableRows = new BulkObservableCollection<FolderTreeRowViewModel>();
        Rows = mutableRows;
        RowsView = new ListCollectionView(Rows)
        {
            Filter = MatchesSearch
        };
        RowsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(FolderTreeRowViewModel.Category)));
        RowsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(FolderTreeRowViewModel.FolderCategory)));
        ConfigureSorting();
        RefreshSelectedCommand = new AsyncRelayCommand(
            () => this.refreshAsync(this, true),
            () => !IsRefreshing && SelectedRows.Any(row => row.DiscId.HasValue));
        RefreshCurrentTabCommand = new AsyncRelayCommand(
            () => this.refreshAsync(this, false),
            () => !IsRefreshing);
        CancelRefreshCommand = new AsyncRelayCommand(
            CancelRefreshAsync,
            () => IsRefreshing);
        DetachCommand = new AsyncRelayCommand(
            RequestDetachAsync,
            () => !IsDetached);
        ReattachCommand = new AsyncRelayCommand(
            RequestReattachAsync,
            () => IsDetached);
    }

    public string Key { get; }
    public string Header { get; }
    public string ToolTip { get; }
    public string? RootKey { get; }
    public string ScopeText { get; }
    public bool IsUnknown => RootKey is null;
    public ObservableCollection<FolderTreeRowViewModel> Rows { get; }
    public ListCollectionView RowsView { get; }
    public AsyncRelayCommand RefreshSelectedCommand { get; }
    public AsyncRelayCommand RefreshCurrentTabCommand { get; }
    public AsyncRelayCommand CancelRefreshCommand { get; }
    public AsyncRelayCommand DetachCommand { get; }
    public AsyncRelayCommand ReattachCommand { get; }
    public Dictionary<string, double> ColumnWidths { get; } = new(StringComparer.Ordinal);
    public IReadOnlyCollection<AudioLocationScanIssue> LastScanIssues { get; private set; } = [];

    public string SearchText
    {
        get => searchText;
        set
        {
            if (SetProperty(ref searchText, value))
            {
                RowsView.Refresh();
            }
        }
    }

    public string StatusText
    {
        get => statusText;
        internal set => SetProperty(ref statusText, value);
    }

    public bool IsRefreshing
    {
        get => isRefreshing;
        internal set
        {
            if (SetProperty(ref isRefreshing, value))
            {
                RefreshCommands();
            }
        }
    }

    public bool IsDetached
    {
        get => isDetached;
        internal set
        {
            if (SetProperty(ref isDetached, value))
            {
                RefreshCommands();
            }
        }
    }

    public IReadOnlyCollection<FolderTreeRowViewModel> SelectedRows => selectedRows;

    public string ActiveSortColumnName => activeSortColumnName;

    public ListSortDirection ActiveSortDirection => activeSortDirection;

    public double VerticalOffset { get; set; }

    public double HorizontalOffset { get; set; }

    internal CancellationToken BeginRefresh()
    {
        refreshCancellation?.Dispose();
        refreshCancellation = new CancellationTokenSource();
        IsRefreshing = true;
        return refreshCancellation.Token;
    }

    internal void EndRefresh()
    {
        refreshCancellation?.Dispose();
        refreshCancellation = null;
        IsRefreshing = false;
    }

    public void SetRows(IEnumerable<FolderTreeRowViewModel> rows)
    {
        var selectedIdentities = SelectedRows
            .Select(row => (row.DiscId, row.Root, row.FolderPath, row.FilePath))
            .ToHashSet();
        var orderedRows = rows
            .OrderBy(row => row.DiscIndex)
            .ThenBy(row => row.FolderCategory, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.PhysicalTrackIndex)
            .ThenBy(row => row.FilePath, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        using (RowsView.DeferRefresh())
        {
            // WPF creates group headers in source-arrival order even when the
            // ListCollectionView's visible items have numeric sort descriptions.
            mutableRows.ReplaceAll(orderedRows);
        }

        SetSelectedRows(Rows.Where(row => selectedIdentities.Contains(
            (row.DiscId, row.Root, row.FolderPath, row.FilePath))));
    }

    public void SetSelectedRows(IEnumerable<FolderTreeRowViewModel> rows)
    {
        selectedRows = rows.Distinct().ToArray();
        RefreshSelectedCommand.RaiseCanExecuteChanged();
    }

    public void SetLastScanIssues(IEnumerable<AudioLocationScanIssue> issues)
    {
        LastScanIssues = issues.ToArray();
    }

    public void SaveColumnWidth(string columnName, double width)
    {
        if (double.IsFinite(width) && width >= 40)
        {
            ColumnWidths[columnName] = width;
            saveColumnWidth(this, columnName, width);
        }
    }

    public ListSortDirection SortRowsByColumn(string columnName)
    {
        if (!SortableColumns.Contains(columnName))
        {
            return activeSortDirection;
        }

        activeSortDirection = string.Equals(activeSortColumnName, columnName, StringComparison.Ordinal)
            && activeSortDirection == ListSortDirection.Ascending
                ? ListSortDirection.Descending
                : ListSortDirection.Ascending;
        activeSortColumnName = columnName;
        ConfigureSorting();
        return activeSortDirection;
    }

    private bool MatchesSearch(object item)
    {
        if (item is not FolderTreeRowViewModel row || string.IsNullOrWhiteSpace(SearchText))
        {
            return true;
        }

        var terms = SearchText.Split(
            [' ', '\t', '\r', '\n'],
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var searchable = string.Join(
            ' ',
            row.DiscIndexText,
            row.PhysicalTrackIndex,
            row.DiscTitle,
            row.DiscSummary,
            row.Category,
            row.FolderCategory,
            row.Root,
            row.FolderPath,
            row.FilePath,
            row.Status);
        return terms.All(term => searchable.Contains(term, StringComparison.OrdinalIgnoreCase));
    }

    private Task CancelRefreshAsync()
    {
        refreshCancellation?.Cancel();
        return Task.CompletedTask;
    }

    private Task RequestDetachAsync()
    {
        requestDetach(this);
        return Task.CompletedTask;
    }

    private Task RequestReattachAsync()
    {
        requestReattach(this);
        return Task.CompletedTask;
    }

    private void RefreshCommands()
    {
        RefreshSelectedCommand.RaiseCanExecuteChanged();
        RefreshCurrentTabCommand.RaiseCanExecuteChanged();
        CancelRefreshCommand.RaiseCanExecuteChanged();
        DetachCommand.RaiseCanExecuteChanged();
        ReattachCommand.RaiseCanExecuteChanged();
    }

    private void ConfigureSorting()
    {
        using (RowsView.DeferRefresh())
        {
            RowsView.SortDescriptions.Clear();
            RowsView.SortDescriptions.Add(new SortDescription(
                nameof(FolderTreeRowViewModel.DiscIndex),
                ListSortDirection.Ascending));
            RowsView.SortDescriptions.Add(new SortDescription(
                nameof(FolderTreeRowViewModel.FolderCategory),
                ListSortDirection.Ascending));
            AddSortDescriptionIfMissing(activeSortColumnName, activeSortDirection);
            AddSortDescriptionIfMissing(
                nameof(FolderTreeRowViewModel.PhysicalTrackIndex),
                ListSortDirection.Ascending);
            AddSortDescriptionIfMissing(
                nameof(FolderTreeRowViewModel.FilePath),
                ListSortDirection.Ascending);
        }
    }

    private void AddSortDescriptionIfMissing(string propertyName, ListSortDirection direction)
    {
        if (!RowsView.SortDescriptions.Any(sort => string.Equals(
                sort.PropertyName,
                propertyName,
                StringComparison.Ordinal)))
        {
            RowsView.SortDescriptions.Add(new SortDescription(propertyName, direction));
        }
    }

    private static readonly IReadOnlySet<string> SortableColumns = new HashSet<string>(StringComparer.Ordinal)
    {
        nameof(FolderTreeRowViewModel.PhysicalTrackIndex),
        nameof(FolderTreeRowViewModel.FilePath),
        nameof(FolderTreeRowViewModel.Status)
    };
}
