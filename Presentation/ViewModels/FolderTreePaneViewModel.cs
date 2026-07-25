using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows.Data;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Presentation.Commands;

namespace MusicLibrary.Presentation.ViewModels;

public sealed class FolderTreePaneViewModel : ObservableObject
{
    private readonly Func<FolderTreePaneViewModel, bool, Task> refreshAsync;
    private readonly Func<FolderTreePaneViewModel, AudioFolderTransformationTarget, Task> previewTransformationAsync;
    private readonly IPathRevealService? pathRevealService;
    private readonly IExternalAudioPlayerService? externalAudioPlayerService;
    private readonly Func<FolderTreePaneViewModel, Task> previewManagedNotesAsync;
    private readonly Func<FolderTreePaneViewModel, Task> forgetLocationsAsync;
    private readonly bool canPreviewManagedNotes;
    private readonly bool canPreviewTransformations;
    private readonly bool canForgetLocations;
    private readonly Action<FolderTreePaneViewModel> requestDetach;
    private readonly Action<FolderTreePaneViewModel> requestReattach;
    private readonly Action<FolderTreePaneViewModel, string, double> saveColumnWidth;
    private readonly BulkObservableCollection<FolderTreeRowViewModel> mutableRows;
    private readonly bool useSourceOrdering;
    private string searchText = string.Empty;
    private string statusText = "Last-known SQL paths";
    private bool isRefreshing;
    private bool isPlanningTransformation;
    private bool isForgettingLocations;
    private bool isStartupScanRunning;
    private bool isDetached;
    private bool isDockedAsTab;
    private IReadOnlyCollection<FolderTreeRowViewModel> selectedRows = [];
    private CancellationTokenSource? refreshCancellation;
    private string activeSortColumnName = nameof(FolderTreeRowViewModel.PhysicalTrackIndex);
    private ListSortDirection activeSortDirection = ListSortDirection.Ascending;
    private FolderTreeRowViewModel? pendingSelection;
    private TaskCompletionSource<bool>? pendingSelectionCompletion;
    private long pendingSelectionRequestId;
    private readonly Dictionary<string, IReadOnlyCollection<AudioLocationScanIssue>> scanIssuesByRootKey =
        new(StringComparer.OrdinalIgnoreCase);

    public FolderTreePaneViewModel(
        string key,
        string header,
        string toolTip,
        string? rootKey,
        Func<FolderTreePaneViewModel, bool, Task> refreshAsync,
        Action<FolderTreePaneViewModel> requestDetach,
        Action<FolderTreePaneViewModel> requestReattach,
        Action<FolderTreePaneViewModel, string, double> saveColumnWidth,
        string scopeText = "",
        Func<FolderTreePaneViewModel, AudioFolderTransformationTarget, Task>? previewTransformationAsync = null,
        IPathRevealService? pathRevealService = null,
        IExternalAudioPlayerService? externalAudioPlayerService = null,
        Func<FolderTreePaneViewModel, Task>? previewManagedNotesAsync = null,
        Func<FolderTreePaneViewModel, Task>? forgetLocationsAsync = null,
        IReadOnlyCollection<string>? rootKeys = null,
        bool useSourceOrdering = false,
        string refreshAllLabel = "Refresh tab")
    {
        Key = key;
        Header = header;
        ToolTip = toolTip;
        RootKey = rootKey;
        RootKeys = rootKeys ?? (rootKey is null ? [] : [rootKey]);
        ScopeText = scopeText;
        RefreshAllLabel = refreshAllLabel;
        this.refreshAsync = refreshAsync;
        this.previewTransformationAsync = previewTransformationAsync
            ?? ((_, _) => Task.CompletedTask);
        canPreviewTransformations = previewTransformationAsync is not null;
        this.pathRevealService = pathRevealService;
        this.externalAudioPlayerService = externalAudioPlayerService;
        this.previewManagedNotesAsync = previewManagedNotesAsync ?? (_ => Task.CompletedTask);
        canPreviewManagedNotes = previewManagedNotesAsync is not null;
        this.forgetLocationsAsync = forgetLocationsAsync ?? (_ => Task.CompletedTask);
        canForgetLocations = forgetLocationsAsync is not null;
        this.requestDetach = requestDetach;
        this.requestReattach = requestReattach;
        this.saveColumnWidth = saveColumnWidth;
        this.useSourceOrdering = useSourceOrdering;
        mutableRows = new BulkObservableCollection<FolderTreeRowViewModel>();
        Rows = mutableRows;
        RowsView = new ListCollectionView(Rows)
        {
            Filter = MatchesSearch
        };
        RowsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(FolderTreeRowViewModel.Category)));
        RowsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(FolderTreeRowViewModel.FolderCategory)));
        if (!useSourceOrdering)
        {
            ConfigureSorting();
        }
        ClearSearchCommand = new RelayCommand(
            () => SearchText = string.Empty,
            () => !string.IsNullOrEmpty(SearchText));
        RefreshSelectedCommand = new AsyncRelayCommand(
            () => this.refreshAsync(this, true),
            () => !IsBusy
                && !IsStartupScanRunning
                && SelectedRows.Any(row => row.DiscId.HasValue));
        RefreshCurrentTabCommand = new AsyncRelayCommand(
            () => this.refreshAsync(this, false),
            () => !IsBusy && !IsStartupScanRunning);
        CancelRefreshCommand = new AsyncRelayCommand(
            CancelRefreshAsync,
            () => IsRefreshing);
        ConvertToTrailingHashCommand = new AsyncRelayCommand(
            () => this.previewTransformationAsync(this, AudioFolderTransformationTarget.TrailingHash),
            () => CanTransform(AudioFolderTransformationTarget.TrailingHash));
        ConvertToLeadingCommand = new AsyncRelayCommand(
            () => this.previewTransformationAsync(this, AudioFolderTransformationTarget.Leading),
            () => CanTransform(AudioFolderTransformationTarget.Leading));
        DetachCommand = new AsyncRelayCommand(
            RequestDetachAsync,
            () => !IsDetached && IsDockedAsTab);
        ReattachCommand = new AsyncRelayCommand(
            RequestReattachAsync,
            () => IsDetached);
        RevealInFileManagerCommand = new AsyncRelayCommand(
            RevealInFileManagerAsync,
            CanRevealInFileManager);
        PlayInMusicPlayerCommand = new AsyncRelayCommand(
            PlayInMusicPlayerAsync,
            CanPlayInMusicPlayer);
        PreviewManagedNotesCommand = new AsyncRelayCommand(
            () => this.previewManagedNotesAsync(this),
            CanPreviewManagedNotes);
        ForgetSelectedLocationsCommand = new AsyncRelayCommand(
            () => this.forgetLocationsAsync(this),
            CanForgetSelectedLocations);
    }

    public string Key { get; }
    public string Header { get; }
    public string ToolTip { get; }
    public string? RootKey { get; }
    public IReadOnlyCollection<string> RootKeys { get; }
    public string ScopeText { get; }
    public string RefreshAllLabel { get; }
    public string RefreshAllAutomationName =>
        string.Equals(RefreshAllLabel, "Refresh view", StringComparison.Ordinal)
            ? "Refresh current view"
            : "Refresh current tab";
    public string RefreshAllToolTip =>
        string.Equals(RefreshAllLabel, "Refresh view", StringComparison.Ordinal)
            ? "Rescan this complete storage view and update its last-known SQL file information."
            : "Rescan this complete storage-root tab and update its last-known SQL file information.";
    public bool IsUnknown => RootKeys.Count == 0;
    public ObservableCollection<FolderTreeRowViewModel> Rows { get; }
    public ListCollectionView RowsView { get; }
    public RelayCommand ClearSearchCommand { get; }
    public AsyncRelayCommand RefreshSelectedCommand { get; }
    public AsyncRelayCommand RefreshCurrentTabCommand { get; }
    public AsyncRelayCommand CancelRefreshCommand { get; }
    public AsyncRelayCommand ConvertToTrailingHashCommand { get; }
    public AsyncRelayCommand ConvertToLeadingCommand { get; }
    public AsyncRelayCommand DetachCommand { get; }
    public AsyncRelayCommand ReattachCommand { get; }
    public AsyncRelayCommand RevealInFileManagerCommand { get; }
    public AsyncRelayCommand PlayInMusicPlayerCommand { get; }
    public AsyncRelayCommand PreviewManagedNotesCommand { get; }
    public AsyncRelayCommand ForgetSelectedLocationsCommand { get; }
    public Dictionary<string, double> ColumnWidths { get; } = new(StringComparer.Ordinal);
    public IReadOnlyCollection<AudioLocationScanIssue> LastScanIssues { get; private set; } = [];
    internal IReadOnlyDictionary<string, IReadOnlyCollection<AudioLocationScanIssue>> ScanIssuesByRootKey =>
        scanIssuesByRootKey;

    public event EventHandler? SelectionRequested;

    public string SearchText
    {
        get => searchText;
        set
        {
            if (SetProperty(ref searchText, value))
            {
                RowsView.Refresh();
                ClearSearchCommand.RaiseCanExecuteChanged();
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
        SetPreparedRows(PrepareRows(rows, ActiveSortColumnName, ActiveSortDirection));
    }

    public bool IsDockedAsTab
    {
        get => isDockedAsTab;
        internal set
        {
            if (SetProperty(ref isDockedAsTab, value))
            {
                RefreshCommands();
            }
        }
    }

    internal void SetPreparedRows(IEnumerable<FolderTreeRowViewModel> rows)
    {
        var selectedIdentities = SelectedRows
            .Select(row => (row.DiscId, row.Root, row.FolderPath, row.FilePath))
            .ToHashSet();
        using (RowsView.DeferRefresh())
        {
            mutableRows.ReplaceAll(rows);
        }

        SetSelectedRows(Rows.Where(row => selectedIdentities.Contains(
            (row.DiscId, row.Root, row.FolderPath, row.FilePath))));
    }

    internal static IReadOnlyCollection<FolderTreeRowViewModel> PrepareRows(
        IEnumerable<FolderTreeRowViewModel> rows,
        string activeSortColumnName,
        ListSortDirection activeSortDirection)
    {
        IOrderedEnumerable<FolderTreeRowViewModel> orderedRows = rows
            .OrderBy(row => row.DiscIndex)
            .ThenBy(row => row.FolderCategory, StringComparer.OrdinalIgnoreCase);
        orderedRows = activeSortColumnName switch
        {
            nameof(FolderTreeRowViewModel.Status) when activeSortDirection == ListSortDirection.Descending =>
                orderedRows.ThenByDescending(row => row.Status, StringComparer.OrdinalIgnoreCase),
            nameof(FolderTreeRowViewModel.Status) =>
                orderedRows.ThenBy(row => row.Status, StringComparer.OrdinalIgnoreCase),
            nameof(FolderTreeRowViewModel.FilePath) when activeSortDirection == ListSortDirection.Descending =>
                orderedRows.ThenByDescending(row => row.FilePath, StringComparer.OrdinalIgnoreCase),
            nameof(FolderTreeRowViewModel.FilePath) =>
                orderedRows.ThenBy(row => row.FilePath, StringComparer.OrdinalIgnoreCase),
            nameof(FolderTreeRowViewModel.PhysicalTrackIndex) when activeSortDirection == ListSortDirection.Descending =>
                orderedRows.ThenByDescending(row => row.PhysicalTrackIndex),
            _ => orderedRows.ThenBy(row => row.PhysicalTrackIndex)
        };

        var preparedRows = orderedRows
            .ThenBy(row => row.PhysicalTrackIndex)
            .ThenBy(row => row.FilePath, StringComparer.OrdinalIgnoreCase)
            .Select(row => row with { HasTrailingViewportReserve = false })
            .ToArray();
        if (preparedRows.Length > 0)
        {
            preparedRows[^1] = preparedRows[^1] with { HasTrailingViewportReserve = true };
        }

        return preparedRows;
    }

    public bool IsStartupScanRunning
    {
        get => isStartupScanRunning;
        internal set
        {
            if (SetProperty(ref isStartupScanRunning, value))
            {
                RefreshCommands();
            }
        }
    }

    public bool IsPlanningTransformation
    {
        get => isPlanningTransformation;
        internal set
        {
            if (SetProperty(ref isPlanningTransformation, value))
            {
                RefreshCommands();
            }
        }
    }

    public bool IsForgettingLocations
    {
        get => isForgettingLocations;
        internal set
        {
            if (SetProperty(ref isForgettingLocations, value))
            {
                RefreshCommands();
            }
        }
    }

    public bool IsBusy => IsRefreshing || IsPlanningTransformation || IsForgettingLocations;

    public void SetSelectedRows(IEnumerable<FolderTreeRowViewModel> rows)
    {
        selectedRows = rows.Distinct().ToArray();
        RefreshCommands();
    }

    public FolderTreeRowViewModel? FindFirstDiscIdMatch(string prefix)
    {
        if (string.IsNullOrWhiteSpace(prefix) || prefix.Any(character => !char.IsDigit(character)))
        {
            return null;
        }

        return RowsView
            .Cast<FolderTreeRowViewModel>()
            .FirstOrDefault(row =>
                row.DiscIndex > 0
                && row.DiscIndex
                    .ToString(CultureInfo.InvariantCulture)
                    .StartsWith(prefix, StringComparison.Ordinal));
    }

    public Task<bool> RequestSelectionAsync(FolderTreeRowViewModel row)
    {
        pendingSelectionCompletion?.TrySetResult(false);
        pendingSelection = row;
        unchecked
        {
            pendingSelectionRequestId++;
        }

        var completion = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        pendingSelectionCompletion = completion;
        SelectionRequested?.Invoke(this, EventArgs.Empty);
        return completion.Task;
    }

    public bool TryGetPendingSelection(out FolderTreeRowViewModel? row, out long requestId)
    {
        row = pendingSelection;
        requestId = pendingSelectionRequestId;
        return row is not null;
    }

    public void CompletePendingSelection(long requestId, bool success)
    {
        if (requestId != pendingSelectionRequestId || pendingSelectionCompletion is null)
        {
            return;
        }

        var completion = pendingSelectionCompletion;
        pendingSelection = null;
        pendingSelectionCompletion = null;
        completion.TrySetResult(success);
    }

    public void SetLastScanIssues(IEnumerable<AudioLocationScanIssue> issues)
    {
        scanIssuesByRootKey.Clear();
        var issueArray = issues.ToArray();
        if (issueArray.Length > 0)
        {
            scanIssuesByRootKey[RootKey ?? string.Empty] = issueArray;
        }

        LastScanIssues = issueArray;
    }

    public void SetLastScanIssues(string rootKey, IEnumerable<AudioLocationScanIssue> issues)
    {
        var issueArray = issues.ToArray();
        if (issueArray.Length == 0)
        {
            scanIssuesByRootKey.Remove(rootKey);
        }
        else
        {
            scanIssuesByRootKey[rootKey] = issueArray;
        }

        LastScanIssues = scanIssuesByRootKey.Values.SelectMany(value => value).ToArray();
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
        if (useSourceOrdering)
        {
            SetRows(Rows.ToArray());
        }
        else
        {
            ConfigureSorting();
        }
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

    private async Task RevealInFileManagerAsync()
    {
        var target = ResolveRevealTarget();
        if (target is null || pathRevealService is null)
        {
            StatusText = "Select exactly one retained folder or physical file first";
            return;
        }

        try
        {
            var result = await pathRevealService.RevealAsync(target);
            StatusText = result.Message;
        }
        catch (Exception exception)
        {
            StatusText = $"The file manager could not be opened: {exception.Message}";
        }
    }

    private bool CanRevealInFileManager() => !IsBusy && pathRevealService is not null && ResolveRevealTarget() is not null;

    private PathRevealTarget? ResolveRevealTarget()
    {
        if (SelectedRows.Count != 1)
        {
            return null;
        }

        var row = SelectedRows.Single();
        return PathRevealEligibility.Create(
            row.FolderPath,
            row.Location?.RelativeFilePath,
            row.Location is not null,
            row.Location?.Status ?? row.LocationStatus);
    }

    private async Task PlayInMusicPlayerAsync()
    {
        var filePath = ResolvePlaybackFilePath();
        if (filePath is null || externalAudioPlayerService is null)
        {
            StatusText = "Select exactly one retained physical FLAC file first";
            return;
        }

        try
        {
            var result = await externalAudioPlayerService.PlayFileAsync(filePath);
            StatusText = result.Message;
        }
        catch (Exception exception)
        {
            StatusText = $"The Windows default music player could not be opened: {exception.Message}";
        }
    }

    private bool CanPlayInMusicPlayer() =>
        !IsBusy
        && externalAudioPlayerService is not null
        && ResolvePlaybackFilePath() is not null;

    private string? ResolvePlaybackFilePath()
    {
        if (SelectedRows.Count != 1)
        {
            return null;
        }

        var row = SelectedRows.Single();
        return row.Location is not null && PathRevealEligibility.CanReveal(row.Location.Status)
            ? Path.Combine(row.FolderPath, row.Location.RelativeFilePath)
            : null;
    }

    private bool CanPreviewManagedNotes() =>
        !IsBusy
        && canPreviewManagedNotes
        && SelectedRows.Any(row => row.DiscId.HasValue
            && row.DiscId.Value > 0
            && PathRevealEligibility.CanReveal(row.Location?.Status ?? row.LocationStatus));

    private void RefreshCommands()
    {
        RefreshSelectedCommand.RaiseCanExecuteChanged();
        RefreshCurrentTabCommand.RaiseCanExecuteChanged();
        CancelRefreshCommand.RaiseCanExecuteChanged();
        ConvertToTrailingHashCommand.RaiseCanExecuteChanged();
        ConvertToLeadingCommand.RaiseCanExecuteChanged();
        DetachCommand.RaiseCanExecuteChanged();
        ReattachCommand.RaiseCanExecuteChanged();
        RevealInFileManagerCommand.RaiseCanExecuteChanged();
        PlayInMusicPlayerCommand.RaiseCanExecuteChanged();
        PreviewManagedNotesCommand.RaiseCanExecuteChanged();
        ForgetSelectedLocationsCommand.RaiseCanExecuteChanged();
    }

    private bool CanForgetSelectedLocations() =>
        IsUnknown
        && !IsBusy
        && canForgetLocations
        && SelectedRows.Any(row => CreateForgetTarget(row) is not null);

    internal static AudioLocationForgetTarget? CreateForgetTarget(FolderTreeRowViewModel row)
    {
        var discLocation = row.DiscLocation ?? row.Location?.DiscLocation;
        if (discLocation is null)
        {
            return null;
        }

        if (IsForgettableStatus(discLocation.Status))
        {
            return new AudioLocationForgetTarget(
                discLocation.RootKey,
                discLocation.RelativeFolderPath,
                discLocation.ObservedDiscIndex);
        }

        return row.Location is { } fileLocation && IsForgettableStatus(fileLocation.Status)
            ? new AudioLocationForgetTarget(
                discLocation.RootKey,
                discLocation.RelativeFolderPath,
                discLocation.ObservedDiscIndex,
                fileLocation.RelativeFilePath)
            : null;
    }

    private static bool IsForgettableStatus(AudioLocationStatus status) =>
        status is AudioLocationStatus.Stale or AudioLocationStatus.Missing;

    private bool CanTransform(AudioFolderTransformationTarget target)
    {
        if (IsBusy || IsUnknown || !canPreviewTransformations)
        {
            return false;
        }

        return SelectedRows.Any(row =>
            row.DiscId.HasValue
            && row.DiscLocation is not null
            && row.FolderNamingFormat.HasValue
            && IsEligibleStatus(row.LocationStatus)
            && !IsTargetFormat(row.FolderNamingFormat.Value, target));
    }

    private static bool IsEligibleStatus(AudioLocationStatus? status) =>
        status is AudioLocationStatus.Known or AudioLocationStatus.Unverified;

    private static bool IsTargetFormat(
        AudioFolderNamingFormat format,
        AudioFolderTransformationTarget target) =>
        target switch
        {
            AudioFolderTransformationTarget.TrailingHash => format == AudioFolderNamingFormat.TrailingHash,
            AudioFolderTransformationTarget.Leading => format == AudioFolderNamingFormat.Leading,
            _ => false
        };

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
