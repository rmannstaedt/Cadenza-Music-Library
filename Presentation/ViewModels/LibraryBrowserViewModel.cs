using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Models;
using MusicLibrary.Presentation.Commands;
using MusicLibrary.Presentation.Services;

namespace MusicLibrary.Presentation.ViewModels;

public sealed class LibraryBrowserViewModel : ObservableObject
{
    private const int InitialRowBatchSize = 150;
    private const int LargeRowBatchSize = 5000;
    private const int SearchRowBatchSize = 25;
    private const int MaximumRenderedFullLoadBatches = 2;
    private const int PreviewDiscCount = 60;

    private readonly IMusicLibraryQueryService queryService;
    private readonly IUserSettingsStore userSettingsStore;
    private readonly Func<Func<Task>, Task> runBusyAsync;
    private readonly Func<bool> canRunCommand;
    private readonly Action<string> setStatusMessage;
    private readonly Action<string> setErrorMessage;
    private readonly Func<Task> yieldForPreviewRenderAsync;
    private readonly SynchronizationContext? uiSynchronizationContext;
    private readonly object rowsCacheLock = new();
    private readonly Dictionary<LibraryRowsCacheKey, IReadOnlyList<LibraryViewRow>> rowsCache = new();
    private readonly Dictionary<LibraryViewSelectionKey, LibraryViewRow> selectedRowsByView = new();
    private string searchText = string.Empty;
    private LibraryViewOption selectedView;
    private LibraryViewRow? selectedRow;
    private LibraryViewRow? rowToSelectAfterReload;
    private LibraryViewRow? rowToRestoreAfterViewLoad;
    private LibraryNavigationItem? selectedNavigationItem;
    private ObservableCollection<LibraryViewRow> libraryRows;
    private ICollectionView libraryRowsView;
    private bool isLoadRowsRequested;
    private bool isLoadingRows;
    private bool shouldRestoreSelectionAfterViewLoad;
    private bool shouldFallbackToFirstRowAfterViewLoad;
    private bool suppressSearchTextLoadRequest;
    private int searchTextLoadRequestVersion;

    public LibraryBrowserViewModel(
        IMusicLibraryQueryService queryService,
        IUserSettingsStore userSettingsStore,
        Func<Func<Task>, Task> runBusyAsync,
        Func<bool> canRunCommand,
        Action<string> setStatusMessage,
        Action<string> setErrorMessage,
        Func<Task>? yieldForPreviewRenderAsync = null)
    {
        this.queryService = queryService;
        this.userSettingsStore = userSettingsStore;
        this.runBusyAsync = runBusyAsync;
        this.canRunCommand = canRunCommand;
        this.setStatusMessage = setStatusMessage;
        this.setErrorMessage = setErrorMessage;
        this.yieldForPreviewRenderAsync = yieldForPreviewRenderAsync ?? YieldForPreviewRenderAsync;
        uiSynchronizationContext = SynchronizationContext.Current;

        ViewOptions = LibraryViewCatalog.BuildViewOptions();
        NavigationItems = LibraryViewCatalog.BuildNavigationItems(ViewOptions, OnNavigationItemPropertyChanged);
        selectedView = LoadSavedView() ?? ViewOptions.Single(option =>
            option.CategoryName == "Music"
            && option.Name == "index");
        libraryRows = new ObservableCollection<LibraryViewRow>();
        libraryRowsView = CollectionViewSource.GetDefaultView(libraryRows);
        SearchCommand = new AsyncRelayCommand(LoadRowsAsync, canRunCommand);
        ClearSearchCommand = new AsyncRelayCommand(ClearSearchAsync, canRunCommand);
        SelectNavigationItemForView(selectedView);
    }

    public event EventHandler<LibraryViewOption>? SelectedViewChanged;

    public event EventHandler<LibraryViewRow?>? SelectedRowChanged;

    public event EventHandler<LibraryViewRow>? SelectedRowRestored;

    public ObservableCollection<LibraryNavigationItem> NavigationItems { get; }

    public ObservableCollection<LibraryViewOption> ViewOptions { get; }

    public ObservableCollection<LibraryViewRow> LibraryRows
    {
        get => libraryRows;
        private set => SetProperty(ref libraryRows, value);
    }

    public ICollectionView LibraryRowsView
    {
        get => libraryRowsView;
        private set => SetProperty(ref libraryRowsView, value);
    }

    public AsyncRelayCommand SearchCommand { get; }

    public AsyncRelayCommand ClearSearchCommand { get; }

    public string SearchText
    {
        get => searchText;
        set
        {
            if (SetProperty(ref searchText, value))
            {
                ClearSearchCommand.RaiseCanExecuteChanged();

                if (!suppressSearchTextLoadRequest)
                {
                    ScheduleSearchTextLoad();
                }
            }
        }
    }

    public LibraryViewOption SelectedView
    {
        get => selectedView;
        set
        {
            var previousView = selectedView;

            if (SetProperty(ref selectedView, value))
            {
                RememberSelectedRow(previousView);
                PrepareSelectedRowRestoreForView(selectedView);
                ClearSelectedRow();
                SelectNavigationItemForView(selectedView);
                SaveCurrentView();
                SelectedViewChanged?.Invoke(this, selectedView);
                RequestLoadRows();
            }
        }
    }

    public LibraryNavigationItem? SelectedNavigationItem
    {
        get => selectedNavigationItem;
        private set => SetProperty(ref selectedNavigationItem, value);
    }

    public LibraryViewRow? SelectedRow
    {
        get => selectedRow;
        set
        {
            if (value is null && isLoadingRows && selectedRow is not null)
            {
                return;
            }

            if (SetProperty(ref selectedRow, value))
            {
                RememberSelectedRow(SelectedView);
                SelectedRowChanged?.Invoke(this, selectedRow);
            }
        }
    }

    public async Task InitializeAsync()
    {
        await LoadRowsAsync();
        StartCatalogPreload();
    }

    public async Task LoadRowsAsync()
    {
        await runBusyAsync(async () =>
        {
            isLoadingRows = true;

            try
            {
                isLoadRowsRequested = false;
                var view = SelectedView;
                var search = SearchText;
                var cacheKey = LibraryRowsCacheKey.From(view, search);

                if (TryGetCachedRows(cacheKey, out var cachedRows))
                {
                    ReplaceRows(cachedRows, view);
                    setStatusMessage($"{cachedRows.Count} rows loaded");
                    return;
                }

                ClearRowsForPendingLoad(view);

                var hasPreviewRows = await TryLoadPreviewRowsAsync(view, search);

                var rows = queryService.StreamRowsAsync(
                    search,
                    view.Mode,
                    view.Name,
                    view.GenreFilter);

                if (!await AddRowsInBatchesAsync(rows, view, search, hasPreviewRows))
                {
                    return;
                }
            }
            finally
            {
                isLoadingRows = false;
            }
        });

        if (isLoadRowsRequested && canRunCommand())
        {
            await LoadRowsAsync();
        }
    }

    public void RefreshCommands()
    {
        SearchCommand.RaiseCanExecuteChanged();
        ClearSearchCommand.RaiseCanExecuteChanged();
    }

    public async Task ReloadRowsAsync()
    {
        queryService.InvalidateCatalog();
        ClearRowsCache();
        await LoadRowsAsync();
        StartCatalogPreload();
    }

    public async Task ReloadRowsAndSelectAsync(int discId, int trackId)
    {
        rowToSelectAfterReload = new LibraryViewRow(
            discId,
            trackId,
            0,
            string.Empty,
            string.Empty,
            null,
            string.Empty,
            null,
            null,
            null,
            null,
            string.Empty);
        await ReloadRowsAsync();
    }

    public void RestoreSelectedRow(LibraryViewRow? row)
    {
        selectedRow = row;
        OnPropertyChanged(nameof(SelectedRow));
    }

    private void RequestLoadRows()
    {
        if (!canRunCommand())
        {
            isLoadRowsRequested = true;
            return;
        }

        SearchCommand.Execute(null);
    }

    private async Task ClearSearchAsync()
    {
        if (!string.IsNullOrEmpty(SearchText))
        {
            suppressSearchTextLoadRequest = true;

            try
            {
                SearchText = string.Empty;
            }
            finally
            {
                suppressSearchTextLoadRequest = false;
            }

            Interlocked.Increment(ref searchTextLoadRequestVersion);
            await LoadRowsAsync();
            return;
        }

        await LoadRowsAsync();
    }

    private void ScheduleSearchTextLoad()
    {
        var requestVersion = Interlocked.Increment(ref searchTextLoadRequestVersion);
        _ = LoadRowsAfterSearchTextInputAsync(requestVersion);
    }

    private async Task LoadRowsAfterSearchTextInputAsync(int requestVersion)
    {
        await Task.Delay(150);

        if (requestVersion != Volatile.Read(ref searchTextLoadRequestVersion))
        {
            return;
        }

        var context = uiSynchronizationContext;

        if (context is null)
        {
            RequestLoadRows();
            return;
        }

        context.Post(
            _ =>
            {
                if (requestVersion == Volatile.Read(ref searchTextLoadRequestVersion))
                {
                    RequestLoadRows();
                }
            },
            null);
    }

    private void ClearRowsForPendingLoad(LibraryViewOption view)
    {
        LibraryRows = new ObservableCollection<LibraryViewRow>();
        LibraryRowsView = CollectionViewSource.GetDefaultView(LibraryRows);
        ConfigureGrouping(view);
        setStatusMessage("Loading rows...");
    }

    private void ConfigureGrouping(LibraryViewOption view)
    {
        using (LibraryRowsView.DeferRefresh())
        {
            LibraryRowsView.GroupDescriptions.Clear();
            LibraryRowsView.SortDescriptions.Clear();

            if (LibraryGridLayout.IsCategorizedIndexView(view))
            {
                LibraryRowsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LibraryViewRow.Category)));
                LibraryRowsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LibraryViewRow.Subcategory)));
                LibraryRowsView.SortDescriptions.Add(new SortDescription(nameof(LibraryViewRow.DiscIndex), ListSortDirection.Ascending));
                LibraryRowsView.SortDescriptions.Add(new SortDescription(nameof(LibraryViewRow.Subcategory), ListSortDirection.Ascending));
            }
            else if (LibraryGridLayout.ShouldGroupByCategory(view))
            {
                LibraryRowsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LibraryViewRow.Category)));

                if (LibraryGridLayout.ShouldGroupBySubcategory(view))
                {
                    LibraryRowsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LibraryViewRow.Subcategory)));
                }

                LibraryRowsView.SortDescriptions.Add(new SortDescription(nameof(LibraryViewRow.Category), ListSortDirection.Ascending));

                if (LibraryGridLayout.ShouldGroupBySubcategory(view))
                {
                    LibraryRowsView.SortDescriptions.Add(new SortDescription(nameof(LibraryViewRow.Subcategory), ListSortDirection.Ascending));
                }

                if (view.Name == "composer - track title")
                {
                    LibraryRowsView.SortDescriptions.Add(new SortDescription(nameof(LibraryViewRow.Title), ListSortDirection.Ascending));
                    LibraryRowsView.SortDescriptions.Add(new SortDescription(nameof(LibraryViewRow.Opus), ListSortDirection.Ascending));
                }
                else if (view.Name == "composer - opus")
                {
                    LibraryRowsView.SortDescriptions.Add(new SortDescription(nameof(LibraryViewRow.Opus), ListSortDirection.Ascending));
                    LibraryRowsView.SortDescriptions.Add(new SortDescription(nameof(LibraryViewRow.Title), ListSortDirection.Ascending));
                }

                LibraryRowsView.SortDescriptions.Add(new SortDescription(nameof(LibraryViewRow.DiscIndex), ListSortDirection.Ascending));
            }
            else
            {
                LibraryRowsView.SortDescriptions.Add(new SortDescription(nameof(LibraryViewRow.DiscIndex), ListSortDirection.Ascending));
            }
        }
    }

    private async Task<bool> AddRowsInBatchesAsync(
        IAsyncEnumerable<LibraryViewRow> rows,
        LibraryViewOption view,
        string search,
        bool replaceExistingRowsBeforeFirstBatch)
    {
        var loadedRows = new List<LibraryViewRow>();
        var isSearchActive = !string.IsNullOrWhiteSpace(search);
        var batchSize = isSearchActive ? SearchRowBatchSize : InitialRowBatchSize;
        var rowBatch = new List<LibraryViewRow>(batchSize);
        var rowCount = 0;
        var isFirstBatch = true;
        var renderedFullLoadBatches = 0;

        await foreach (var row in rows)
        {
            if (SelectedView != view || SearchText != search)
            {
                isLoadRowsRequested = true;
                return false;
            }

            rowBatch.Add(row);
            loadedRows.Add(row);

            if (rowBatch.Count < batchSize)
            {
                continue;
            }

            if (isFirstBatch && replaceExistingRowsBeforeFirstBatch)
            {
                ReplaceRowsDuringLoad(rowBatch, view);
                rowCount += rowBatch.Count;
                rowBatch.Clear();
                isFirstBatch = false;
                renderedFullLoadBatches++;
                setStatusMessage($"{rowCount} rows loaded, still loading...");
                await YieldForUiBatchAsync();
                batchSize = GetNextBatchSize(renderedFullLoadBatches);
                continue;
            }

            isFirstBatch = false;
            AddRowBatch(rowBatch);
            rowCount += rowBatch.Count;
            rowBatch.Clear();
            renderedFullLoadBatches++;

            setStatusMessage($"{rowCount} rows loaded, still loading...");
            await YieldForUiBatchAsync();
            batchSize = GetNextBatchSize(renderedFullLoadBatches);
        }

        if (rowBatch.Count > 0)
        {
            if (isFirstBatch && replaceExistingRowsBeforeFirstBatch)
            {
                ReplaceRowsDuringLoad(rowBatch, view);
                rowCount += rowBatch.Count;
                rowBatch.Clear();
            }
            else
            {
                AddRowBatch(rowBatch);
                rowCount += rowBatch.Count;
            }
        }

        setStatusMessage($"{rowCount} rows loaded");
        CacheRows(LibraryRowsCacheKey.From(view, search), loadedRows);
        RestoreSelectedRowAfterRowsLoaded();

        return true;
    }

    private static int GetNextBatchSize(int renderedFullLoadBatches)
    {
        if (renderedFullLoadBatches >= MaximumRenderedFullLoadBatches)
        {
            return int.MaxValue;
        }

        return LargeRowBatchSize;
    }

    private async Task<bool> TryLoadPreviewRowsAsync(LibraryViewOption view, string search)
    {
        if (!CanLoadPreviewRows(view, search))
        {
            return false;
        }

        var rows = await queryService.SearchPreviewRowsAsync(
            view.Mode,
            view.Name,
            view.GenreFilter,
            PreviewDiscCount);

        if (rows.Count == 0)
        {
            return false;
        }

        AddRowBatch(rows);
        setStatusMessage($"Showing first {rows.Count} rows, still loading...");
        await yieldForPreviewRenderAsync();
        return true;
    }

    private static async Task YieldForPreviewRenderAsync()
    {
        var dispatcher = global::System.Windows.Application.Current?.Dispatcher;

        if (dispatcher is null || dispatcher.HasShutdownStarted)
        {
            await Task.Yield();
            return;
        }

        await dispatcher.InvokeAsync(static () => { }, DispatcherPriority.Render);
    }

    private static async Task YieldForUiBatchAsync()
    {
        var dispatcher = global::System.Windows.Application.Current?.Dispatcher;

        if (dispatcher is null || dispatcher.HasShutdownStarted)
        {
            return;
        }

        await dispatcher.InvokeAsync(static () => { }, DispatcherPriority.Background);
    }

    private static bool CanLoadPreviewRows(LibraryViewOption view, string search)
    {
        return string.IsNullOrWhiteSpace(search);
    }

    private void ReplaceRows(IReadOnlyCollection<LibraryViewRow> rows, LibraryViewOption view)
    {
        LibraryRows = new ObservableCollection<LibraryViewRow>(rows);
        LibraryRowsView = CollectionViewSource.GetDefaultView(LibraryRows);
        ConfigureGrouping(view);
        RestoreSelectedRowAfterRowsLoaded();
    }

    private void ReplaceRowsDuringLoad(IReadOnlyCollection<LibraryViewRow> rows, LibraryViewOption view)
    {
        LibraryRows = new ObservableCollection<LibraryViewRow>(rows);
        LibraryRowsView = CollectionViewSource.GetDefaultView(LibraryRows);
        ConfigureGrouping(view);
    }

    private void AddRowBatch(IEnumerable<LibraryViewRow> rows)
    {
        foreach (var row in rows)
        {
            LibraryRows.Add(row);
        }
    }

    private void RememberSelectedRow(LibraryViewOption view)
    {
        if (selectedRow is null)
        {
            return;
        }

        selectedRowsByView[LibraryViewSelectionKey.From(view)] = selectedRow;
    }

    private void PrepareSelectedRowRestoreForView(LibraryViewOption view)
    {
        shouldRestoreSelectionAfterViewLoad = true;
        shouldFallbackToFirstRowAfterViewLoad = selectedRowsByView.TryGetValue(
            LibraryViewSelectionKey.From(view),
            out rowToRestoreAfterViewLoad);
    }

    private void ClearSelectedRow()
    {
        if (selectedRow is null)
        {
            return;
        }

        selectedRow = null;
        OnPropertyChanged(nameof(SelectedRow));
        SelectedRowChanged?.Invoke(this, null);
    }

    private void RestoreSelectedRowAfterRowsLoaded()
    {
        if (rowToSelectAfterReload is not null)
        {
            var rowToSelect = rowToSelectAfterReload;
            rowToSelectAfterReload = null;

            if (TrySelectVisibleRow(rowToSelect, notifySelectionChanged: true))
            {
                return;
            }
        }

        if (!shouldRestoreSelectionAfterViewLoad)
        {
            RestoreSelectedRowIfVisible();
            return;
        }

        shouldRestoreSelectionAfterViewLoad = false;
        var rowToRestore = rowToRestoreAfterViewLoad;
        rowToRestoreAfterViewLoad = null;

        if (rowToRestore is not null && TrySelectVisibleRow(rowToRestore, notifySelectionChanged: true))
        {
            SelectedRowRestored?.Invoke(this, SelectedRow!);
            return;
        }

        if (shouldFallbackToFirstRowAfterViewLoad && LibraryRows.FirstOrDefault() is { } firstRow)
        {
            SelectedRow = firstRow;
            SelectedRowRestored?.Invoke(this, firstRow);
        }
    }

    private void RestoreSelectedRowIfVisible()
    {
        var rowToRestore = selectedRow;

        if (rowToRestore is null)
        {
            return;
        }

        TrySelectVisibleRow(rowToRestore, notifySelectionChanged: false);
    }

    private bool TrySelectVisibleRow(LibraryViewRow rowToRestore, bool notifySelectionChanged)
    {
        var visibleRow = LibraryRows.FirstOrDefault(row => HasSameRowIdentity(row, rowToRestore));

        if (visibleRow is null)
        {
            return false;
        }

        if (ReferenceEquals(selectedRow, visibleRow))
        {
            OnPropertyChanged(nameof(SelectedRow));
            return true;
        }

        if (notifySelectionChanged)
        {
            SelectedRow = visibleRow;
        }
        else
        {
            selectedRow = visibleRow;
            OnPropertyChanged(nameof(SelectedRow));
        }

        return true;
    }

    private static bool HasSameRowIdentity(LibraryViewRow left, LibraryViewRow right)
    {
        return left.DiscId == right.DiscId
            && left.TrackId == right.TrackId;
    }

    private void StartCatalogPreload()
    {
        var musicViews = ViewOptions
            .Where(option => option.CategoryName == "Music")
            .OrderBy(option => option.Name == "index" ? 0 : 1)
            .ThenBy(option => option.Name, StringComparer.Ordinal)
            .ToArray();

        _ = Task.Run(async () =>
        {
            try
            {
                await queryService.PreloadCatalogAsync();

                foreach (var view in musicViews)
                {
                    await PreloadRowsCacheAsync(view, string.Empty);
                }
            }
            catch (Exception exception)
            {
                SetErrorMessageOnUiContext($"Could not preload catalog: {exception.Message}");
            }
        });
    }

    private void SetErrorMessageOnUiContext(string message)
    {
        var context = uiSynchronizationContext;

        if (context is null)
        {
            setErrorMessage(message);
            return;
        }

        context.Post(_ => setErrorMessage(message), null);
    }

    private async Task PreloadRowsCacheAsync(LibraryViewOption view, string search)
    {
        var cacheKey = LibraryRowsCacheKey.From(view, search);

        if (TryGetCachedRows(cacheKey, out _))
        {
            return;
        }

        CacheRows(
            cacheKey,
            (await queryService.SearchRowsAsync(search, view.Mode, view.Name, view.GenreFilter)).ToArray());
    }

    private bool TryGetCachedRows(LibraryRowsCacheKey cacheKey, out IReadOnlyList<LibraryViewRow> rows)
    {
        lock (rowsCacheLock)
        {
            return rowsCache.TryGetValue(cacheKey, out rows!);
        }
    }

    private void CacheRows(LibraryRowsCacheKey cacheKey, IReadOnlyList<LibraryViewRow> rows)
    {
        lock (rowsCacheLock)
        {
            rowsCache[cacheKey] = rows;
        }
    }

    private void ClearRowsCache()
    {
        lock (rowsCacheLock)
        {
            rowsCache.Clear();
        }
    }

    private LibraryViewOption? LoadSavedView()
    {
        try
        {
            var state = userSettingsStore.LoadUiState();

            if (state?.SelectedView is null)
            {
                return null;
            }

            return ViewOptions.SingleOrDefault(option =>
                option.CategoryName == state.SelectedView.CategoryName
                && option.Name == state.SelectedView.Name
                && option.GenreFilter == state.SelectedView.GenreFilter);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private void SaveCurrentView()
    {
        try
        {
            var state = userSettingsStore.LoadUiState() ?? new StoredUiState();
            state.SelectedView = new StoredSelectedView(
                SelectedView.CategoryName,
                SelectedView.Name,
                SelectedView.GenreFilter);
            userSettingsStore.SaveUiState(state);
        }
        catch (Exception exception)
        {
            setErrorMessage($"Could not save selected view: {exception.Message}");
        }
    }

    private void OnNavigationItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(LibraryNavigationItem.IsSelected)
            || sender is not LibraryNavigationItem { IsSelected: true } item)
        {
            return;
        }

        if (item.ViewOption is not null)
        {
            SelectedNavigationItem = item;
            SelectedView = item.ViewOption;
            return;
        }

        var defaultView = item.Children
            .Select(child => child.ViewOption)
            .SingleOrDefault(viewOption => viewOption?.Name == "index");

        if (defaultView is not null)
        {
            item.IsExpanded = true;
            SelectNavigationItemForView(defaultView);
            SelectedView = defaultView;
        }
    }

    private void SelectNavigationItemForView(LibraryViewOption viewOption)
    {
        foreach (var item in LibraryViewCatalog.Flatten(NavigationItems))
        {
            item.IsSelected = item.ViewOption == viewOption;
        }

        foreach (var item in NavigationItems)
        {
            item.IsExpanded = LibraryViewCatalog.ContainsView(item, viewOption);
        }
    }

    private sealed record LibraryRowsCacheKey(
        string CategoryName,
        string ViewName,
        string? GenreFilter,
        string SearchText)
    {
        public static LibraryRowsCacheKey From(LibraryViewOption view, string? searchText)
        {
            return new LibraryRowsCacheKey(
                view.CategoryName,
                view.Name,
                view.GenreFilter,
                searchText?.Trim() ?? string.Empty);
        }
    }

    private sealed record LibraryViewSelectionKey(
        string CategoryName,
        string ViewName,
        string? GenreFilter)
    {
        public static LibraryViewSelectionKey From(LibraryViewOption view)
        {
            return new LibraryViewSelectionKey(
                view.CategoryName,
                view.Name,
                view.GenreFilter);
        }
    }
}
