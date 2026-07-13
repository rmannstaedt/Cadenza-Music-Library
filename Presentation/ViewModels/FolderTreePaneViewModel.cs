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
    private readonly Action<FolderTreeRowViewModel> requestOpenRow;
    private readonly Action<FolderTreePaneViewModel, string, double> saveColumnWidth;
    private string searchText = string.Empty;
    private string statusText = "Last-known SQL paths";
    private bool isRefreshing;
    private bool isDetached;
    private IReadOnlyCollection<FolderTreeRowViewModel> selectedRows = [];
    private CancellationTokenSource? refreshCancellation;

    public FolderTreePaneViewModel(
        string key,
        string header,
        string toolTip,
        string? rootKey,
        Func<FolderTreePaneViewModel, bool, Task> refreshAsync,
        Action<FolderTreePaneViewModel> requestDetach,
        Action<FolderTreePaneViewModel> requestReattach,
        Action<FolderTreeRowViewModel> requestOpenRow,
        Action<FolderTreePaneViewModel, string, double> saveColumnWidth)
    {
        Key = key;
        Header = header;
        ToolTip = toolTip;
        RootKey = rootKey;
        this.refreshAsync = refreshAsync;
        this.requestDetach = requestDetach;
        this.requestReattach = requestReattach;
        this.requestOpenRow = requestOpenRow;
        this.saveColumnWidth = saveColumnWidth;
        Rows = new ObservableCollection<FolderTreeRowViewModel>();
        RowsView = new ListCollectionView(Rows)
        {
            Filter = MatchesSearch
        };
        RowsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(FolderTreeRowViewModel.Genre)));
        RowsView.SortDescriptions.Add(new SortDescription(nameof(FolderTreeRowViewModel.DiscIndex), ListSortDirection.Ascending));
        RowsView.SortDescriptions.Add(new SortDescription(nameof(FolderTreeRowViewModel.TrackIndex), ListSortDirection.Ascending));
        RefreshSelectedCommand = new AsyncRelayCommand(
            () => this.refreshAsync(this, true),
            () => !IsRefreshing && SelectedRows.Any(row => row.TrackId.HasValue));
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
            .Select(row => (row.TrackId, row.Root, row.FolderPath, row.FilePath))
            .ToHashSet();
        Rows.Clear();

        foreach (var row in rows)
        {
            Rows.Add(row);
        }

        SetSelectedRows(Rows.Where(row => selectedIdentities.Contains(
            (row.TrackId, row.Root, row.FolderPath, row.FilePath))));
        RowsView.Refresh();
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

    public void RequestOpenRow(FolderTreeRowViewModel row) => requestOpenRow(row);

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
            row.TrackIndex,
            row.DiscTitle,
            row.Title,
            row.Genre,
            row.Root,
            row.FolderPath,
            row.FilePath,
            row.Format,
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
}
