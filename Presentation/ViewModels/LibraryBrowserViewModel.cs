using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Models;
using MusicLibrary.Presentation.Commands;
using MusicLibrary.Presentation.Services;

namespace MusicLibrary.Presentation.ViewModels;

public sealed class LibraryBrowserViewModel : ObservableObject
{
    private readonly IMusicLibraryQueryService queryService;
    private readonly IUserSettingsStore userSettingsStore;
    private readonly Func<Func<Task>, Task> runBusyAsync;
    private readonly Func<bool> canRunCommand;
    private readonly Action<string> setStatusMessage;
    private readonly Action<string> setErrorMessage;
    private string searchText = string.Empty;
    private LibraryViewOption selectedView;
    private LibraryViewRow? selectedRow;
    private LibraryNavigationItem? selectedNavigationItem;
    private bool isLoadRowsRequested;

    public LibraryBrowserViewModel(
        IMusicLibraryQueryService queryService,
        IUserSettingsStore userSettingsStore,
        Func<Func<Task>, Task> runBusyAsync,
        Func<bool> canRunCommand,
        Action<string> setStatusMessage,
        Action<string> setErrorMessage)
    {
        this.queryService = queryService;
        this.userSettingsStore = userSettingsStore;
        this.runBusyAsync = runBusyAsync;
        this.canRunCommand = canRunCommand;
        this.setStatusMessage = setStatusMessage;
        this.setErrorMessage = setErrorMessage;

        ViewOptions = LibraryViewCatalog.BuildViewOptions();
        NavigationItems = LibraryViewCatalog.BuildNavigationItems(ViewOptions, OnNavigationItemPropertyChanged);
        selectedView = LoadSavedView() ?? ViewOptions.Single(option =>
            option.CategoryName == "Music"
            && option.Name == "index");
        LibraryRows = new ObservableCollection<LibraryViewRow>();
        LibraryRowsView = CollectionViewSource.GetDefaultView(LibraryRows);
        SearchCommand = new AsyncRelayCommand(LoadRowsAsync, canRunCommand);
        SelectNavigationItemForView(selectedView);
    }

    public event EventHandler<LibraryViewOption>? SelectedViewChanged;

    public event EventHandler<LibraryViewRow?>? SelectedRowChanged;

    public ObservableCollection<LibraryNavigationItem> NavigationItems { get; }

    public ObservableCollection<LibraryViewOption> ViewOptions { get; }

    public ObservableCollection<LibraryViewRow> LibraryRows { get; }

    public ICollectionView LibraryRowsView { get; }

    public AsyncRelayCommand SearchCommand { get; }

    public string SearchText
    {
        get => searchText;
        set => SetProperty(ref searchText, value);
    }

    public LibraryViewOption SelectedView
    {
        get => selectedView;
        set
        {
            if (SetProperty(ref selectedView, value))
            {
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
            if (SetProperty(ref selectedRow, value))
            {
                SelectedRowChanged?.Invoke(this, selectedRow);
            }
        }
    }

    public Task InitializeAsync()
    {
        return LoadRowsAsync();
    }

    public async Task LoadRowsAsync()
    {
        ClearRowsForPendingLoad();

        await runBusyAsync(async () =>
        {
            isLoadRowsRequested = false;
            var view = SelectedView;
            var search = SearchText;
            var rows = await queryService.SearchRowsAsync(
                search,
                view.Mode,
                view.Name,
                view.GenreFilter);

            if (SelectedView != view || SearchText != search)
            {
                isLoadRowsRequested = true;
                return;
            }

            ConfigureGrouping(view);

            SelectedRow = null;

            foreach (var row in rows)
            {
                LibraryRows.Add(row);
            }

            setStatusMessage($"{LibraryRows.Count} rows loaded");
        });

        if (isLoadRowsRequested && canRunCommand())
        {
            await LoadRowsAsync();
        }
    }

    public void RefreshCommands()
    {
        SearchCommand.RaiseCanExecuteChanged();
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

    private void ClearRowsForPendingLoad()
    {
        SelectedRow = null;
        LibraryRows.Clear();
        LibraryRowsView.GroupDescriptions.Clear();
        LibraryRowsView.SortDescriptions.Clear();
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
}
