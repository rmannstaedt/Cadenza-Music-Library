using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Windows.Data;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Presentation.Commands;

namespace Cadenza.Presentation.ViewModels;

// Determines which evidence and actions a Folder Tree tab exposes.
public enum FolderTreePaneKind
{
    Files,
    Missing,
    Errors,
    Unknown
}

// Owns one Folder Tree pane's rows, selection, browse controls, and command state across docking changes.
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
    private string? recoveryMessage;
    private bool isRefreshing;
    private bool isPlanningTransformation;
    private bool isForgettingLocations;
    private bool isStartupScanRunning;
    private bool isDetached;
    private bool canDetach;
    private IReadOnlyCollection<FolderTreeRowViewModel> selectedRows = [];
    private CancellationTokenSource? refreshCancellation;
    private string activeSortColumnName = nameof(FolderTreeRowViewModel.PhysicalTrackIndex);
    private ListSortDirection activeSortDirection = ListSortDirection.Ascending;
    private FolderTreeRowViewModel? pendingSelection;
    private TaskCompletionSource<bool>? pendingSelectionCompletion;
    private long pendingSelectionRequestId;
    private readonly Dictionary<string, IReadOnlyCollection<AudioLocationScanIssue>> scanIssuesByRootKey =
        new(StringComparer.OrdinalIgnoreCase);

    // Binds a stable pane key and root scope to the workspace callbacks used by docked and detached views.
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
        string refreshAllLabel = "Refresh tab",
        Func<FolderTreePaneViewModel, Task>? retryRecoveryAsync = null,
        FolderTreePaneKind kind = FolderTreePaneKind.Files,
        Func<FolderTreeRowViewModel, Task>? editCatalogEntryAsync = null)
    {
        Key = key;
        Header = header;
        ToolTip = toolTip;
        RootKey = rootKey;
        RootKeys = rootKeys ?? (rootKey is null ? [] : [rootKey]);
        Kind = kind;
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
                && !IsErrors
                && !IsStartupScanRunning
                && !RequiresRecovery
                && SelectedRows.Any(row => row.DiscId.HasValue));
        RefreshCurrentTabCommand = new AsyncRelayCommand(
            () => this.refreshAsync(this, false),
            () => !IsErrors && RootKeys.Count > 0 && !IsBusy && !IsStartupScanRunning && !RequiresRecovery);
        RetryRecoveryCommand = new AsyncRelayCommand(
            () => retryRecoveryAsync?.Invoke(this) ?? Task.CompletedTask,
            () => retryRecoveryAsync is not null && RequiresRecovery && !IsBusy);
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
            () => !IsDetached && CanDetach);
        ReattachCommand = new AsyncRelayCommand(
            RequestReattachAsync,
            () => IsDetached);
        RevealInFileManagerCommand = new AsyncRelayCommand(
            RevealInFileManagerAsync,
            CanRevealInFileManager);
        PlayInMusicPlayerCommand = new AsyncRelayCommand(
            PlayInMusicPlayerAsync,
            CanPlayInMusicPlayer);
        EditCatalogEntryCommand = new AsyncRelayCommand(
            () => editCatalogEntryAsync?.Invoke(SelectedRows.Single()) ?? Task.CompletedTask,
            () => editCatalogEntryAsync is not null && !IsBusy && SelectedRows.Count == 1
                && SelectedRows.Single() is { DiscId: > 0 } row && (row.Location is not null || row.IsRepairRow),
            exception => StatusText = $"Edit Music could not open. {exception.Message}");
        PreviewManagedNotesCommand = new AsyncRelayCommand(
            () => this.previewManagedNotesAsync(this),
            CanPreviewManagedNotes);
        ForgetSelectedLocationsCommand = new AsyncRelayCommand(
            () => this.forgetLocationsAsync(this),
            CanForgetSelectedLocations);
    }

    public string Key { get; }
    public string Header { get; }
    public string ToolTip { get; private set; }
    public string? RootKey { get; private set; }
    public IReadOnlyCollection<string> RootKeys { get; private set; }
    public FolderTreePaneKind Kind { get; }
    public string ScopeText { get; private set; }

    // Keeps the pane and its saved layout while changing the sources the pane can act on.
    internal void UpdateSources(string? key, IReadOnlyCollection<string> keys, string scopeText, string toolTip)
    {
        if (!RootKeys.SequenceEqual(keys, StringComparer.OrdinalIgnoreCase) || RootKey != key)
        {
            RootKey = key;
            RootKeys = keys;
            OnPropertyChanged(nameof(RootKey));
            OnPropertyChanged(nameof(RootKeys));
            RefreshCurrentTabCommand.RaiseCanExecuteChanged();
        }
        if (ScopeText != scopeText)
        {
            ScopeText = scopeText;
            OnPropertyChanged(nameof(ScopeText));
        }
        if (ToolTip != toolTip)
        {
            ToolTip = toolTip;
            OnPropertyChanged(nameof(ToolTip));
        }
    }
    public string RefreshAllLabel { get; }
    public string RefreshAllAutomationName =>
        string.Equals(RefreshAllLabel, "Refresh view", StringComparison.Ordinal)
            ? "Refresh current view"
            : "Refresh current tab";
    public string RefreshAllToolTip => IsUnknown
        ? "Rescan the configured sources in this tier and update the Unknown list."
        : "Rescan the configured roots for this tab and update their last-known SQL file information.";
    public bool IsUnknown => Kind == FolderTreePaneKind.Unknown;
    public bool IsMissing => Kind == FolderTreePaneKind.Missing;
    public bool IsErrors => Kind == FolderTreePaneKind.Errors;
    public string? SelectedRepairReason => SelectedRows.Count == 1 ? SelectedRows.Single().RepairIssue?.Reason : null;
    public bool HasSelectedRepairReason => SelectedRepairReason is not null;
    public ObservableCollection<FolderTreeRowViewModel> Rows { get; }
    public ListCollectionView RowsView { get; }
    public RelayCommand ClearSearchCommand { get; }
    public AsyncRelayCommand RefreshSelectedCommand { get; }
    public AsyncRelayCommand RefreshCurrentTabCommand { get; }
    public AsyncRelayCommand CancelRefreshCommand { get; }
    public AsyncRelayCommand RetryRecoveryCommand { get; }
    public AsyncRelayCommand ConvertToTrailingHashCommand { get; }
    public AsyncRelayCommand ConvertToLeadingCommand { get; }
    public AsyncRelayCommand DetachCommand { get; }
    public AsyncRelayCommand ReattachCommand { get; }
    public AsyncRelayCommand RevealInFileManagerCommand { get; }
    public AsyncRelayCommand PlayInMusicPlayerCommand { get; }
    public AsyncRelayCommand EditCatalogEntryCommand { get; }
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

    public string? RecoveryMessage
    {
        get => recoveryMessage;
        internal set
        {
            if (SetProperty(ref recoveryMessage, value))
            {
                OnPropertyChanged(nameof(RequiresRecovery));
                RefreshCommands();
            }
        }
    }

    public bool RequiresRecovery => !string.IsNullOrWhiteSpace(RecoveryMessage);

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

    // Prepares physical rows in the pane's current group and column order before publishing them.
    public void SetRows(IEnumerable<FolderTreeRowViewModel> rows)
    {
        SetPreparedRows(FolderTreeProjector.PrepareRows(rows, ActiveSortColumnName, ActiveSortDirection));
    }

    internal bool CanDetach
    {
        get => canDetach;
        set
        {
            if (SetProperty(ref canDetach, value))
            {
                RefreshCommands();
            }
        }
    }

    internal void SetPreparedRows(IReadOnlyCollection<FolderTreeRowViewModel> rows)
    {
        if (Rows.Count == rows.Count && Rows.SequenceEqual(rows))
        {
            return;
        }

        var selectedIdentities = SelectedRows
            .Select(SelectionIdentity)
            .ToHashSet();
        using (RowsView.DeferRefresh())
        {
            mutableRows.ReplaceAll(rows);
        }

        SetSelectedRows(Rows.Where(row => selectedIdentities.Contains(SelectionIdentity(row))));
    }

    private static (int? DiscId, string Root, string FolderPath, string FilePath, int? TrackId, string? Reason)
        SelectionIdentity(FolderTreeRowViewModel row) =>
        (row.DiscId, row.Root, row.FolderPath, row.FilePath,
            row.IsRepairRow ? row.RepairIssue?.TrackId : null, row.IsRepairRow ? row.RepairIssue?.Reason : null);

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

    // Records the grid's accepted selection so actions and the selected repair explanation stay current.
    public void SetSelectedRows(IEnumerable<FolderTreeRowViewModel> rows)
    {
        selectedRows = rows.Distinct().ToArray();
        OnPropertyChanged(nameof(SelectedRepairReason));
        OnPropertyChanged(nameof(HasSelectedRepairReason));
        RefreshCommands();
    }

    // Searches from the beginning of the filtered physical rows for an unpadded disc-number prefix.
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

    // Starts a versioned file selection and waits for the view to confirm measured placement.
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

    // Lets a newly loaded or rebound pane replay the active selection and its request version.
    public bool TryGetPendingSelection(out FolderTreeRowViewModel? row, out long requestId)
    {
        row = pendingSelection;
        requestId = pendingSelectionRequestId;
        return row is not null;
    }

    // Completes only the currently requested visual selection, ignoring a superseded view callback.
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

    // Replaces the recorded scan issues for the whole pane scope.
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

    // Updates the last scan issues for one root without discarding evidence from other roots.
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

    // Persists a valid physical-grid width using the stable pane and column keys.
    public void SaveColumnWidth(string columnName, double width)
    {
        if (double.IsFinite(width) && width >= 40)
        {
            ColumnWidths[columnName] = width;
            saveColumnWidth(this, columnName, width);
        }
    }

    // Updates within-group ordering while preserving the physical disc and folder groups.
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
            row.Status,
            row.RepairIssue?.Reason);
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
        if (row.UnmatchedTarget is { } target)
        {
            return row.LocationStatus == AudioLocationStatus.Unknown ? target : null;
        }

        return PathRevealEligibility.Create(
            row.FolderPath,
            row.Location?.RelativeFilePath,
            row.Location is not null,
            row.LocationStatus ?? row.Location?.Status);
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
        if (row.UnmatchedTarget is { Kind: PathRevealTargetKind.File } target
            && row.LocationStatus == AudioLocationStatus.Unknown)
        {
            return target.Path;
        }
        return row.Location is { } file && PathRevealEligibility.CanReveal(row.LocationStatus ?? file.Status)
            ? Path.Combine(row.FolderPath, file.RelativeFilePath)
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
        RetryRecoveryCommand.RaiseCanExecuteChanged();
        ConvertToTrailingHashCommand.RaiseCanExecuteChanged();
        ConvertToLeadingCommand.RaiseCanExecuteChanged();
        DetachCommand.RaiseCanExecuteChanged();
        ReattachCommand.RaiseCanExecuteChanged();
        RevealInFileManagerCommand.RaiseCanExecuteChanged();
        PlayInMusicPlayerCommand.RaiseCanExecuteChanged();
        EditCatalogEntryCommand.RaiseCanExecuteChanged();
        PreviewManagedNotesCommand.RaiseCanExecuteChanged();
        ForgetSelectedLocationsCommand.RaiseCanExecuteChanged();
    }

    private bool CanForgetSelectedLocations() =>
        IsMissing
        && !IsBusy
        && !RequiresRecovery
        && canForgetLocations
        && SelectedRows.Any(row => CreateForgetTarget(row) is not null);

    internal static AudioLocationForgetTarget? CreateForgetTarget(FolderTreeRowViewModel row)
    {
        var discLocation = row.DiscLocation ?? row.Location?.DiscLocation;
        if (discLocation is null)
        {
            return null;
        }

        if (discLocation.Status == AudioLocationStatus.Missing)
        {
            return new AudioLocationForgetTarget(
                discLocation.RootKey,
                discLocation.RelativeFolderPath,
                discLocation.ObservedDiscIndex);
        }

        return row.Location is { Status: AudioLocationStatus.Missing } fileLocation
            ? new AudioLocationForgetTarget(
                discLocation.RootKey,
                discLocation.RelativeFolderPath,
                discLocation.ObservedDiscIndex,
                fileLocation.RelativeFilePath)
            : null;
    }

    private bool CanTransform(AudioFolderTransformationTarget target)
    {
        if (IsBusy || RequiresRecovery || !canPreviewTransformations)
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
