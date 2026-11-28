using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Data;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Presentation.Commands;
using Cadenza.Presentation.Services;

namespace Cadenza.Presentation.ViewModels;

// Owns browse navigation, search and sorting, and the selected catalog row across view and tier changes.
public sealed class LibraryBrowserViewModel : ObservableObject
{
    private AudioTierLabels tierLabels;
    private GenreCatalogSnapshot currentGenreCatalog;
    private IReadOnlyCollection<AudioStorageRoot>? enabledRoots;
    private readonly LibraryRowsLoader rowsLoader;
    private readonly IUserSettingsStore userSettingsStore;
    private readonly Func<Func<Task>, Task> runBusyAsync;
    private readonly Func<bool> canRunCommand;
    private readonly Action<string> setStatusMessage;
    private readonly Action<string> setErrorMessage;
    private readonly SynchronizationContext? uiSynchronizationContext;
    private readonly object rowsLoadCancellationLock = new();
    private readonly Dictionary<LibraryViewSelectionKey, LibraryViewRow> selectedRowsByView = new();
    private LibraryDataScope dataScope;
    private string searchText = string.Empty;
    private LibraryViewOption selectedView;
    private string activeSortColumnName;
    private ListSortDirection activeSortDirection = ListSortDirection.Ascending;
    private LibraryViewRow? selectedRow;
    private LibraryRowIdentity? rowToSelectAfterReload;
    private LibraryViewRow? rowToRestoreAfterViewLoad;
    private LibraryNavigationItem? selectedNavigationItem;
    private ObservableCollection<LibraryViewRow> libraryRows;
    private ICollectionView libraryRowsView;
    private byte[]? musicIndexOrderVersion;
    private bool isLoadRowsRequested;
    private bool isLoadingRows;
    private bool shouldRestoreSelectionAfterViewLoad;
    private bool shouldFallbackToFirstRowAfterViewLoad;
    private bool isScopeChangeSelectionRestore;
    private bool suppressSearchTextLoadRequest;
    private bool suppressNavigationSelectionChanges;
    private int searchTextLoadRequestVersion;
    private CancellationTokenSource? rowsLoadCancellation;

    // Restores the saved view and builds the navigation tree, commands, and initially empty result view.
    public LibraryBrowserViewModel(
        LibraryRowsLoader rowsLoader,
        IUserSettingsStore userSettingsStore,
        Func<Func<Task>, Task> runBusyAsync,
        Func<bool> canRunCommand,
        Action<string> setStatusMessage,
        Action<string> setErrorMessage,
        LibraryDataScope dataScope = LibraryDataScope.All,
        GenreCatalogSnapshot? catalog = null,
        IReadOnlyCollection<AudioStorageRoot>? enabledRoots = null)
    {
        this.rowsLoader = rowsLoader;
        this.userSettingsStore = userSettingsStore;
        this.runBusyAsync = runBusyAsync;
        this.canRunCommand = canRunCommand;
        this.setStatusMessage = setStatusMessage;
        this.setErrorMessage = setErrorMessage;
        this.dataScope = dataScope;
        this.enabledRoots = enabledRoots;
        currentGenreCatalog = catalog ?? GenreCatalogSnapshot.Default;
        tierLabels = currentGenreCatalog.TierLabels;
        uiSynchronizationContext = SynchronizationContext.Current;

        ViewOptions = LibraryViewCatalog.BuildViewOptions(currentGenreCatalog, dataScope, enabledRoots);
        NavigationItems = LibraryViewCatalog.BuildNavigationItems(ViewOptions, currentGenreCatalog.NavigationLayout,
            OnNavigationItemPropertyChanged);
        selectedView = LoadSavedView() ?? FindMusicView();
        activeSortColumnName = GetDefaultSortColumnName(selectedView);
        libraryRows = new ObservableCollection<LibraryViewRow>();
        libraryRowsView = CollectionViewSource.GetDefaultView(libraryRows);
        SearchCommand = new AsyncRelayCommand(LoadRowsAsync, canRunCommand);
        ClearSearchCommand = new AsyncRelayCommand(ClearSearchAsync, canRunCommand);
        SelectNavigationItemForView(selectedView);
    }

    public event EventHandler<LibraryViewOption>? SelectedViewChanged;

    public event EventHandler<LibraryViewRow?>? SelectedRowChanged;

    public event EventHandler<LibraryViewRow>? SelectedRowRestored;

    public event EventHandler<LibraryViewRow>? SelectedRowAlignedToTopRequested;

    public event EventHandler? RowsViewportResetRequested;

    public event EventHandler? RowsLoaded;

    public ObservableCollection<LibraryNavigationItem> NavigationItems { get; private set; }

    public ObservableCollection<LibraryViewOption> ViewOptions { get; private set; }

    internal void UpdateTierLabels(AudioTierLabels labels) => tierLabels = labels;

    internal bool HasSameSourceBindings(IReadOnlyCollection<AudioStorageRoot> roots) =>
        enabledRoots is { } previous && AudioStorageRootBinding.HaveSameBindings(previous, roots)
        && previous.Select(root => (root.Key.ToUpperInvariant(), root.GenreKey)).ToHashSet()
            .SetEquals(roots.Select(root => (root.Key.ToUpperInvariant(), root.GenreKey)));

    // Reconciles view eligibility with committed source and genre changes, then refreshes the selected view.
    public async Task ApplyGenreCatalogAsync(GenreCatalogSnapshot catalog, bool catalogReplaced = false,
        IReadOnlyCollection<AudioStorageRoot>? enabledRoots = null)
    {
        var previousView = SelectedView;
        var layoutChanged = !currentGenreCatalog.NavigationLayout.SequenceEqual(catalog.NavigationLayout);
        var sourcesChanged = enabledRoots is not null && !HasSameSourceBindings(enabledRoots);
        var presentationOnly = layoutChanged && !sourcesChanged && !catalogReplaced && catalog.HasSameDefinitions(currentGenreCatalog);
        currentGenreCatalog = catalog;
        this.enabledRoots = enabledRoots ?? this.enabledRoots;
        UpdateTierLabels(catalog.TierLabels);
        RebuildNavigation(layoutChanged);
        if (!presentationOnly)
        {
            if (catalogReplaced)
            {
                await ReloadRowsAfterCatalogReplacementAsync();
            }
            else
            {
                await ReloadRowsAsync(preserveExistingRows: previousView.CategoryName == SelectedView.CategoryName
                    && previousView.Name == SelectedView.Name);
            }
        }
    }

    private void RebuildNavigation(bool layoutChanged = false)
    {
        var revisedOptions = LibraryViewCatalog.BuildViewOptions(currentGenreCatalog, dataScope, enabledRoots);
        var viewsChanged = !revisedOptions.SequenceEqual(ViewOptions);
        if (!viewsChanged && !layoutChanged)
        {
            return;
        }

        var before = SelectedView;
        var sort = (activeSortColumnName, activeSortDirection);
        var expansion = NavigationItems.ToDictionary(item => item.Name, item => item.IsExpanded, StringComparer.OrdinalIgnoreCase);
        foreach (var item in LibraryViewCatalog.Flatten(NavigationItems))
        {
            item.PropertyChanged -= OnNavigationItemPropertyChanged;
        }
        if (viewsChanged)
        {
            CancelActiveRowsLoad();
            ViewOptions = revisedOptions;
            OnPropertyChanged(nameof(ViewOptions));
        }
        NavigationItems = LibraryViewCatalog.BuildNavigationItems(ViewOptions, currentGenreCatalog.NavigationLayout,
            OnNavigationItemPropertyChanged);
        suppressNavigationSelectionChanges = true;
        try
        {
            var next = ViewOptions.FirstOrDefault(option => option == before)
                ?? ViewOptions.FirstOrDefault(option => option.CategoryName == before.CategoryName && option.Name == before.Name)
                ?? ViewOptions.FirstOrDefault(option => option.CategoryName == before.CategoryName && option.Name == "index")
                ?? FindMusicView(before.Name);
            if (SelectView(next, requestLoad: false) && next.CategoryName == before.CategoryName
                && next.Name == before.Name && next.GenreType == before.GenreType)
            {
                (activeSortColumnName, activeSortDirection) = sort;
                OnPropertyChanged(nameof(ActiveSortColumnName));
                OnPropertyChanged(nameof(ActiveSortDirection));
            }

            SelectNavigationItemForView(next);
            foreach (var item in NavigationItems)
            {
                item.IsExpanded = LibraryViewCatalog.ContainsView(item, next) || expansion.GetValueOrDefault(item.Name);
            }
            SelectedNavigationItem = LibraryViewCatalog.Flatten(NavigationItems).FirstOrDefault(item => item.ViewOption == next);
            OnPropertyChanged(nameof(NavigationItems));
        }
        finally
        {
            suppressNavigationSelectionChanges = false;
        }
    }

    private LibraryViewOption FindMusicView(string name = "index") =>
        ViewOptions.FirstOrDefault(option => option.GenreFilter is null && option.Name == name)
        ?? ViewOptions.Single(option => option.GenreFilter is null && option.Name == "index");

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
                    CancelActiveRowsLoad();
                    ScheduleSearchTextLoad();
                }
            }
        }
    }

    public LibraryViewOption SelectedView
    {
        get => selectedView;
        set => SelectView(value, requestLoad: true);
    }

    public bool IsFolderTreeView => LibraryViewCatalog.IsFolderTreeView(SelectedView);

    public LibraryDataScope DataScope => dataScope;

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

    // Changes category expansion without disrupting the view selected in the navigation tree.
    public void ToggleNavigationCategoryExpansion(LibraryNavigationItem category)
    {
        if (category.IsView || category.Children.Count == 0)
        {
            return;
        }

        var selectedItem = SelectedNavigationItem;
        suppressNavigationSelectionChanges = true;

        try
        {
            category.IsExpanded = !category.IsExpanded;

            if (selectedItem is not null)
            {
                foreach (var item in LibraryViewCatalog.Flatten(NavigationItems))
                {
                    item.IsSelected = ReferenceEquals(item, selectedItem);
                }
            }
        }
        finally
        {
            suppressNavigationSelectionChanges = false;
        }
    }

    // Loads the restored view before warming catalog data for later navigation.
    public async Task InitializeAsync()
    {
        await LoadRowsAsync();
        StartCatalogPreload();
    }

    // Requests a complete reload for the current view and search state.
    public Task LoadRowsAsync() => LoadRowsAsync(preserveExistingRows: false);

    internal bool IsPublishingScopeRows { get; private set; }

    private async Task LoadRowsAsync(bool preserveExistingRows)
    {
        if (IsFolderTreeView)
        {
            CancelActiveRowsLoad();
            ShowFolderTreePlaceholder();
            return;
        }

        await runBusyAsync(async () =>
        {
            var cancellation = StartRowsLoad();
            isLoadingRows = true;

            try
            {
                isLoadRowsRequested = false;
                var view = SelectedView;
                var search = SearchText;
                var scope = DataScope;
                var result = await rowsLoader.LoadRowsAsync(
                    new LibraryRowsLoadRequest(
                        view,
                        search,
                        () => SelectedView == view
                            && SearchText == search
                            && DataScope == scope,
                        cancellation.Token,
                        scope,
                        preserveExistingRows,
                        HasDefaultMusicIndexSort(view) && string.IsNullOrWhiteSpace(search)
                            ? LibraryRowsView.Culture ?? CultureInfo.CurrentCulture
                            : null),
                    update => PublishRows(
                        () => ApplyRowsLoadUpdate(update, view),
                        preserveExistingRows && update.Kind == LibraryRowsLoadUpdateKind.ReplaceRows));

                if (result == LibraryRowsLoadResult.Superseded)
                {
                    isLoadRowsRequested = true;
                    return;
                }

                PublishRows(RestoreSelectedRowAfterRowsLoaded, preserveExistingRows);
                RowsLoaded?.Invoke(this, EventArgs.Empty);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
            }
            finally
            {
                isLoadingRows = false;
                CompleteRowsLoad(cancellation);
            }
        });

        if (isLoadRowsRequested && canRunCommand())
        {
            await LoadRowsAsync();
        }
    }

    // Marks scope-driven publication while applying rows so the shell can ignore transient selection events.
    private void PublishRows(Action publish, bool isScopeRefresh)
    {
        if (!isScopeRefresh)
        {
            publish();
            return;
        }

        IsPublishingScopeRows = true;
        try
        {
            publish();
        }
        finally
        {
            IsPublishingScopeRows = false;
        }
    }

    // Reevaluates search controls when the shell's command eligibility changes.
    public void RefreshCommands()
    {
        SearchCommand.RaiseCanExecuteChanged();
        ClearSearchCommand.RaiseCanExecuteChanged();
    }

    // Invalidates and reloads catalog rows after an operation changes saved data.
    public Task ReloadRowsAsync() => ReloadRowsAsync(preserveExistingRows: false);

    internal async Task ReloadRowsAsync(bool preserveExistingRows)
    {
        CancelActiveRowsLoad();
        rowsLoader.Invalidate();
        await LoadRowsAsync(preserveExistingRows: preserveExistingRows);
        StartCatalogPreload();
    }

    // Refreshes the current view only if the verified genre projection change affects its contents.
    internal async Task<bool> ApplyGenreProjectionChangeAsync(CatalogGenreProjectionChangedEventArgs change)
    {
        rowsLoader.InvalidateGenreProjections(change);
        if (IsFolderTreeView || !change.Includes(SelectedView.GenreFilter))
        {
            return false;
        }

        CancelActiveRowsLoad();
        await LoadRowsAsync(preserveExistingRows: true);
        StartCatalogPreload();
        return true;
    }

    public string ActiveSortColumnName => activeSortColumnName;

    public ListSortDirection ActiveSortDirection => activeSortDirection;

    // Clears identities from the previous catalog before reloading the replaced data.
    public async Task ReloadRowsAfterCatalogReplacementAsync()
    {
        selectedRowsByView.Clear();
        rowToSelectAfterReload = null;
        rowToRestoreAfterViewLoad = null;
        shouldRestoreSelectionAfterViewLoad = false;
        shouldFallbackToFirstRowAfterViewLoad = false;
        isScopeChangeSelectionRestore = false;
        ClearSelectedRow();

        rowsLoader.Invalidate();
        await LoadRowsAsync();

        var firstVisibleRow = LibraryRowsView.Cast<LibraryViewRow>().FirstOrDefault();
        if (firstVisibleRow is not null)
        {
            SelectedRow = firstVisibleRow;
            SelectedRowRestored?.Invoke(this, firstVisibleRow);
        }

        StartCatalogPreload();
    }

    // Reloads visible data and restores the exact saved disc and track when present.
    public async Task ReloadRowsAndSelectAsync(int discId, int trackId)
    {
        var rowToSelect = new LibraryRowIdentity(discId, trackId);
        rowToSelectAfterReload = rowToSelect;
        await ReloadRowsAsync();
        TrySelectVisibleRow(rowToSelect, notifySelectionChanged: true);
    }

    // Navigates to the Music index and selects the requested disc's first visible row.
    public async Task SelectFirstDiscRowInMusicIndexAsync(int discId)
    {
        var musicIndexView = ViewOptions.Single(option =>
            option.CategoryName == "Music"
            && option.Name == "index"
            && option.GenreFilter == null);

        ClearSearchTextWithoutLoadRequest();
        SelectView(musicIndexView, requestLoad: false);
        rowsLoader.Invalidate();
        await LoadRowsAsync();

        var row = LibraryRowsView
            .Cast<LibraryViewRow>()
            .FirstOrDefault(candidate => candidate.DiscId == discId && candidate.TrackId is not null)
            ?? LibraryRowsView.Cast<LibraryViewRow>().FirstOrDefault(candidate => candidate.DiscId == discId);

        if (row is not null)
        {
            SelectedRow = row;
            SelectedRowAlignedToTopRequested?.Invoke(this, row);
        }
    }

    // Chooses a surviving selection using the delete plan before reading the committed result.
    public async Task ReloadRowsAfterDeleteAsync(DeletePlanModel plan)
    {
        var rowToSelect = FindSurvivingRowAfterDelete(plan);

        if (rowToSelect is null)
        {
            selectedRow = null;
            OnPropertyChanged(nameof(SelectedRow));
        }
        else
        {
            rowToSelectAfterReload = LibraryRowIdentity.From(rowToSelect);
        }

        await ReloadRowsAsync();
    }

    // Restores a selection accepted by the shell when a pending editor transition is canceled.
    public void RestoreSelectedRow(LibraryViewRow? row)
    {
        selectedRow = row;
        OnPropertyChanged(nameof(SelectedRow));
    }

    // Applies a visible column's sort within the current grouping.
    public ListSortDirection SortRowsByColumn(string columnName)
    {
        if (!LibraryGridLayout.GetColumnOrder(SelectedView).Contains(columnName))
        {
            return activeSortDirection;
        }

        activeSortDirection = string.Equals(activeSortColumnName, columnName, StringComparison.Ordinal)
            && activeSortDirection == ListSortDirection.Ascending
                ? ListSortDirection.Descending
                : ListSortDirection.Ascending;
        activeSortColumnName = columnName;

        ConfigureGrouping(SelectedView);
        OnPropertyChanged(nameof(ActiveSortColumnName));
        OnPropertyChanged(nameof(ActiveSortDirection));
        return activeSortDirection;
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

    private bool SelectView(LibraryViewOption view, bool requestLoad)
    {
        var previousView = selectedView;

        if (!SetProperty(ref selectedView, view, nameof(SelectedView)))
        {
            return false;
        }

        CancelActiveRowsLoad();
        RememberSelectedRow(previousView);
        PrepareSelectedRowRestoreForView(selectedView);
        ResetSortForView(selectedView);
        ClearSelectedRow();
        SelectNavigationItemForView(selectedView);
        SaveCurrentView();
        SelectedViewChanged?.Invoke(this, selectedView);
        OnPropertyChanged(nameof(IsFolderTreeView));

        if (LibraryViewCatalog.IsFolderTreeView(selectedView))
        {
            ShowFolderTreePlaceholder();
        }
        else if (requestLoad)
        {
            RequestLoadRows();
        }

        return true;
    }

    private void ShowFolderTreePlaceholder()
    {
        musicIndexOrderVersion = null;
        LibraryRows = new ObservableCollection<LibraryViewRow>();
        LibraryRowsView = CollectionViewSource.GetDefaultView(LibraryRows);
        setStatusMessage("Folder Tree shows last-known SQL paths; refresh explicitly to scan");
    }

    private void ClearSearchTextWithoutLoadRequest()
    {
        if (string.IsNullOrEmpty(SearchText))
        {
            return;
        }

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

    // Captures the outgoing row, updates view eligibility and restores the selection in the destination tier.
    public async Task SetDataScopeAsync(LibraryDataScope scope)
    {
        if (dataScope == scope)
        {
            return;
        }

        var before = SelectedView;
        var scopeChangeAnchor = CaptureScopeChangeAnchor();
        CancelActiveRowsLoad();
        RememberSelectedRow(SelectedView, dataScope);
        ClearSelectedRow();
        dataScope = scope;
        OnPropertyChanged(nameof(DataScope));
        RebuildNavigation();
        PrepareSelectedRowRestoreForView(SelectedView);
        if (scopeChangeAnchor is not null)
        {
            rowToRestoreAfterViewLoad = scopeChangeAnchor;
            shouldFallbackToFirstRowAfterViewLoad = false;
            isScopeChangeSelectionRestore = true;
        }

        rowsLoader.InvalidateScopeMembership();

        if (IsFolderTreeView)
        {
            if (SelectedView == before)
            {
                ShowFolderTreePlaceholder();
            }
            return;
        }

        await LoadRowsAsync();
        StartCatalogPreload();
    }

    // Reloads only when the new filepath snapshot changes membership of the still-current tier.
    public async Task<bool> RefreshDataScopeMembershipAsync()
    {
        var scope = DataScope;
        if (!await rowsLoader.HasScopeMembershipChangedAsync(scope)
            || DataScope != scope)
        {
            return false;
        }

        CancelActiveRowsLoad();

        if (IsFolderTreeView)
        {
            return false;
        }

        await LoadRowsAsync(preserveExistingRows: true);
        StartCatalogPreload();
        return DataScope == scope && !IsFolderTreeView;
    }

    private CancellationTokenSource StartRowsLoad()
    {
        CancellationTokenSource? previousCancellation;
        var cancellation = new CancellationTokenSource();

        lock (rowsLoadCancellationLock)
        {
            previousCancellation = rowsLoadCancellation;
            rowsLoadCancellation = cancellation;
        }

        TryCancel(previousCancellation);
        return cancellation;
    }

    private void CancelActiveRowsLoad()
    {
        CancellationTokenSource? cancellation;

        lock (rowsLoadCancellationLock)
        {
            cancellation = rowsLoadCancellation;
        }

        TryCancel(cancellation);
    }

    private void CompleteRowsLoad(CancellationTokenSource cancellation)
    {
        lock (rowsLoadCancellationLock)
        {
            if (ReferenceEquals(rowsLoadCancellation, cancellation))
            {
                rowsLoadCancellation = null;
            }
        }

        cancellation.Dispose();
    }

    private static void TryCancel(CancellationTokenSource? cancellation)
    {
        try
        {
            cancellation?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    // Reads the latest debounced search request only while its input version is current.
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
        musicIndexOrderVersion = null;
        LibraryRows = new ObservableCollection<LibraryViewRow>();
        LibraryRowsView = CollectionViewSource.GetDefaultView(LibraryRows);
        ConfigureGrouping(view);
        setStatusMessage("Loading rows...");
    }

    private void ApplyRowsLoadUpdate(LibraryRowsLoadUpdate update, LibraryViewOption view)
    {
        switch (update.Kind)
        {
            case LibraryRowsLoadUpdateKind.ClearRows:
                ClearRowsForPendingLoad(view);
                break;
            case LibraryRowsLoadUpdateKind.ReplaceRows:
                ReplaceRows(update.Rows, view, update.MusicIndexOrderVersion);
                break;
            case LibraryRowsLoadUpdateKind.AddRows:
                AddRowBatch(update.Rows);
                break;
            case LibraryRowsLoadUpdateKind.Status:
                setStatusMessage(update.Message ?? string.Empty);
                break;
        }
    }

    // Applies group keys and either verified saved ordering or the current view-model sort descriptions.
    private void ConfigureGrouping(LibraryViewOption view)
    {
        var useSavedOrder = HasDefaultMusicIndexSort(view) && musicIndexOrderVersion is { } version
            && version.AsSpan().SequenceEqual(MusicIndexDisplayOrder.CreateVersion(LibraryRowsView.Culture ?? CultureInfo.CurrentCulture));
        using (LibraryRowsView.DeferRefresh())
        {
            LibraryRowsView.GroupDescriptions.Clear();
            LibraryRowsView.SortDescriptions.Clear();
            if (LibraryRowsView is ListCollectionView list)
            {
                list.IsDataInGroupOrder = useSavedOrder;
            }

            if (LibraryGridLayout.IsCategorizedIndexView(view))
            {
                LibraryRowsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LibraryViewRow.Category)));
                LibraryRowsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LibraryViewRow.Subcategory)));
                if (useSavedOrder)
                {
                    return;
                }

                LibraryRowsView.SortDescriptions.Add(new SortDescription(nameof(LibraryViewRow.DiscIndex), ListSortDirection.Ascending));
                LibraryRowsView.SortDescriptions.Add(new SortDescription(nameof(LibraryViewRow.Subcategory), ListSortDirection.Ascending));
                AddRowSortDescriptions(view);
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

                AddRowSortDescriptions(view);
            }
            else
            {
                AddRowSortDescriptions(view);
            }
        }
    }

    private bool HasDefaultMusicIndexSort(LibraryViewOption view) =>
        view.CategoryName == "Music" && view.Name == "index"
        && activeSortColumnName == nameof(LibraryViewRow.Title) && activeSortDirection == ListSortDirection.Ascending;

    private void ResetSortForView(LibraryViewOption view)
    {
        activeSortColumnName = GetDefaultSortColumnName(view);
        activeSortDirection = ListSortDirection.Ascending;
        OnPropertyChanged(nameof(ActiveSortColumnName));
        OnPropertyChanged(nameof(ActiveSortDirection));
    }

    private void AddRowSortDescriptions(LibraryViewOption view)
    {
        var visibleColumns = LibraryGridLayout.GetColumnOrder(view);
        var sortColumnName = visibleColumns.Contains(activeSortColumnName)
            ? activeSortColumnName
            : GetDefaultSortColumnName(view);
        var secondarySortColumnName = GetSecondarySortColumnName(visibleColumns, sortColumnName);

        AddSortDescriptionIfMissing(GetSortPropertyName(sortColumnName), activeSortDirection);
        AddSortDescriptionIfMissing(GetSortPropertyName(secondarySortColumnName), ListSortDirection.Ascending);
        AddSortDescriptionIfMissing(nameof(LibraryViewRow.DiscIndex), ListSortDirection.Ascending);
    }

    private void AddSortDescriptionIfMissing(string? columnName, ListSortDirection direction)
    {
        if (string.IsNullOrWhiteSpace(columnName)
            || LibraryRowsView.SortDescriptions.Any(sort =>
                string.Equals(sort.PropertyName, columnName, StringComparison.Ordinal)))
        {
            return;
        }

        LibraryRowsView.SortDescriptions.Add(new SortDescription(columnName, direction));
    }

    private static string? GetSortPropertyName(string? columnName)
    {
        return columnName switch
        {
            nameof(LibraryViewRow.Title) => nameof(LibraryViewRow.TitleSortKey),
            nameof(LibraryViewRow.Opus) => nameof(LibraryViewRow.OpusSortKey),
            _ => columnName
        };
    }

    private static string GetDefaultSortColumnName(LibraryViewOption view)
    {
        return LibraryGridLayout.GetColumnOrder(view).FirstOrDefault()
            ?? nameof(LibraryViewRow.DiscIndex);
    }

    private static string? GetSecondarySortColumnName(IReadOnlyList<string> visibleColumns, string sortColumnName)
    {
        var defaultColumnName = visibleColumns.FirstOrDefault();

        if (!string.Equals(defaultColumnName, sortColumnName, StringComparison.Ordinal))
        {
            return defaultColumnName;
        }

        var activeColumnIndex = Array.IndexOf(visibleColumns.ToArray(), sortColumnName);
        return activeColumnIndex >= 0 && activeColumnIndex + 1 < visibleColumns.Count
            ? visibleColumns[activeColumnIndex + 1]
            : null;
    }

    // Replaces all visible rows with the complete result and its verified order metadata.
    private void ReplaceRows(IReadOnlyCollection<LibraryViewRow> rows, LibraryViewOption view, byte[]? orderVersion)
    {
        musicIndexOrderVersion = orderVersion;
        LibraryRows = new ObservableCollection<LibraryViewRow>(rows);
        LibraryRowsView = CollectionViewSource.GetDefaultView(LibraryRows);
        ConfigureGrouping(view);
    }

    private void AddRowBatch(IEnumerable<LibraryViewRow> rows)
    {
        if (musicIndexOrderVersion is not null)
        {
            musicIndexOrderVersion = null;
            ConfigureGrouping(SelectedView);
        }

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

        selectedRowsByView[LibraryViewSelectionKey.From(view, dataScope)] = selectedRow;
    }

    private void RememberSelectedRow(LibraryViewOption view, LibraryDataScope scope)
    {
        if (selectedRow is null)
        {
            return;
        }

        selectedRowsByView[LibraryViewSelectionKey.From(view, scope)] = selectedRow;
    }

    private void PrepareSelectedRowRestoreForView(LibraryViewOption view)
    {
        isScopeChangeSelectionRestore = false;
        shouldRestoreSelectionAfterViewLoad = true;
        shouldFallbackToFirstRowAfterViewLoad = selectedRowsByView.TryGetValue(
            LibraryViewSelectionKey.From(view, dataScope),
            out rowToRestoreAfterViewLoad);
    }

    private LibraryViewRow? CaptureScopeChangeAnchor()
    {
        if (selectedRow is null || IsFolderTreeView)
        {
            return null;
        }

        return selectedRow;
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

    // Prefers the exact row after navigation, then a surviving disc, and resets the viewport when neither exists.
    private void RestoreSelectedRowAfterRowsLoaded()
    {
        if (rowToSelectAfterReload is { } rowToSelect)
        {
            rowToSelectAfterReload = null;

            if (TrySelectVisibleRow(rowToSelect, notifySelectionChanged: true))
            {
                SelectedRowRestored?.Invoke(this, SelectedRow!);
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
        var isScopeChangeRestore = isScopeChangeSelectionRestore;
        isScopeChangeSelectionRestore = false;

        if (rowToRestore is not null && TrySelectVisibleRow(rowToRestore, notifySelectionChanged: true))
        {
            SelectedRowRestored?.Invoke(this, SelectedRow!);
            return;
        }

        if (isScopeChangeRestore && rowToRestore is not null)
        {
            var firstDiscRow = LibraryRowsView
                .Cast<LibraryViewRow>()
                .FirstOrDefault(row => row.DiscId == rowToRestore.DiscId);
            if (firstDiscRow is not null)
            {
                SelectedRow = firstDiscRow;
                SelectedRowRestored?.Invoke(this, firstDiscRow);
                return;
            }

            RowsViewportResetRequested?.Invoke(this, EventArgs.Empty);
            setStatusMessage(
                $"The selected entry is not present in {DataScopeDisplayName(DataScope)}; showing the top of the view.");
            return;
        }

        if (shouldFallbackToFirstRowAfterViewLoad && LibraryRows.FirstOrDefault() is { } firstRow)
        {
            SelectedRow = firstRow;
            SelectedRowRestored?.Invoke(this, firstRow);
        }
    }

    private LibraryViewRow? FindSurvivingRowAfterDelete(DeletePlanModel plan)
    {
        // Use the view order, not the backing collection order, so grouped/sorted views restore near what the user saw.
        var rows = LibraryRowsView.Cast<LibraryViewRow>().ToArray();
        var deletedDiscIds = plan.Discs.Select(disc => disc.DiscId).ToHashSet();
        var deletedTrackIds = plan.Tracks.Select(track => track.TrackId).ToHashSet();
        var deletedRowIndexes = rows
            .Select((row, index) => new { Row = row, Index = index })
            .Where(item => IsDeletedByPlan(item.Row, deletedDiscIds, deletedTrackIds))
            .Select(item => item.Index)
            .ToArray();

        if (deletedRowIndexes.Length == 0)
        {
            return selectedRow;
        }

        var anchorIndex = deletedRowIndexes[^1];

        for (var index = anchorIndex + 1; index < rows.Length; index++)
        {
            if (!IsDeletedByPlan(rows[index], deletedDiscIds, deletedTrackIds))
            {
                return rows[index];
            }
        }

        for (var index = anchorIndex - 1; index >= 0; index--)
        {
            if (!IsDeletedByPlan(rows[index], deletedDiscIds, deletedTrackIds))
            {
                return rows[index];
            }
        }

        return null;
    }

    private static bool IsDeletedByPlan(
        LibraryViewRow row,
        IReadOnlySet<int> deletedDiscIds,
        IReadOnlySet<int> deletedTrackIds)
    {
        return deletedDiscIds.Contains(row.DiscId)
            || row.TrackId is int trackId && deletedTrackIds.Contains(trackId);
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
        return TrySelectVisibleRow(LibraryRowIdentity.From(rowToRestore), notifySelectionChanged);
    }

    private bool TrySelectVisibleRow(LibraryRowIdentity rowToRestore, bool notifySelectionChanged)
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

        if (selectedRow is not null && HasSameRowIdentity(selectedRow, visibleRow))
        {
            selectedRow = visibleRow;
            RememberSelectedRow(SelectedView);
            OnPropertyChanged(nameof(SelectedRow));

            if (notifySelectionChanged)
            {
                SelectedRowChanged?.Invoke(this, selectedRow);
            }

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
        return LibraryRowIdentity.From(left) == LibraryRowIdentity.From(right);
    }

    private static bool HasSameRowIdentity(LibraryViewRow row, LibraryRowIdentity identity)
    {
        return LibraryRowIdentity.From(row) == identity;
    }

    private void StartCatalogPreload()
    {
        var views = ViewOptions
            .Where(option => option.CategoryName == "Music")
            .OrderBy(option => option.Name == "index" ? 0 : 1)
            .ThenBy(option => option.Name, StringComparer.Ordinal)
            .ToArray();

        _ = rowsLoader.StartPreload(views, SetErrorMessageOnUiContext, DataScope);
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

    private LibraryViewOption? LoadSavedView()
    {
        try
        {
            var state = userSettingsStore.LoadUiState();

            if (state?.SelectedView is null)
            {
                return null;
            }

            var categoryName = LibraryViewCatalog.NormalizeCategoryName(state.SelectedView.CategoryName);
            var genreFilter = LibraryViewCatalog.NormalizeGenreFilter(state.SelectedView.GenreFilter);

            return ViewOptions.SingleOrDefault(option =>
                option.CategoryName == categoryName
                && option.Name == state.SelectedView.Name
                && option.GenreFilter == genreFilter)
                ?? FindMusicView(state.SelectedView.Name);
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
        if (suppressNavigationSelectionChanges
            || e.PropertyName != nameof(LibraryNavigationItem.IsSelected)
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

    private string DataScopeDisplayName(LibraryDataScope scope) => tierLabels.For(scope);

    // Keys remembered selection by both the stable view identity and the tier that contained the row.
    private sealed record LibraryViewSelectionKey(
        LibraryDataScope DataScope,
        string CategoryName,
        string ViewName,
        string? GenreFilter)
    {
        public static LibraryViewSelectionKey From(
            LibraryViewOption view,
            LibraryDataScope dataScope)
        {
            return new LibraryViewSelectionKey(
                dataScope,
                view.CategoryName,
                view.Name,
                view.GenreFilter);
        }
    }

    // Carries persisted disc and optional track IDs for restoring a row independently of its labels.
    private readonly record struct LibraryRowIdentity(int DiscId, int? TrackId)
    {
        public static LibraryRowIdentity From(LibraryViewRow row)
        {
            return new LibraryRowIdentity(row.DiscId, row.TrackId);
        }
    }
}
