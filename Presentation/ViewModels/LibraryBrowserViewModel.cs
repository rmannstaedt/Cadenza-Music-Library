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

    public event EventHandler? RowsLoaded;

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
                SearchCommand.Execute(null);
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
        await runBusyAsync(async () =>
        {
            var rows = await queryService.SearchRowsAsync(
                SearchText,
                SelectedView.Mode,
                SelectedView.Name,
                SelectedView.GenreFilter);
            ConfigureGrouping();

            SelectedRow = null;
            LibraryRows.Clear();

            foreach (var row in rows)
            {
                LibraryRows.Add(row);
            }

            setStatusMessage($"{LibraryRows.Count} rows loaded");
            RowsLoaded?.Invoke(this, EventArgs.Empty);
        });
    }

    public void RefreshCommands()
    {
        SearchCommand.RaiseCanExecuteChanged();
    }

    private void ConfigureGrouping()
    {
        using (LibraryRowsView.DeferRefresh())
        {
            LibraryRowsView.GroupDescriptions.Clear();
            LibraryRowsView.SortDescriptions.Clear();

            if (IsCategorizedIndexView)
            {
                LibraryRowsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LibraryViewRow.Category)));
                LibraryRowsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LibraryViewRow.Subcategory)));
                LibraryRowsView.SortDescriptions.Add(new SortDescription(nameof(LibraryViewRow.DiscIndex), ListSortDirection.Ascending));
                LibraryRowsView.SortDescriptions.Add(new SortDescription(nameof(LibraryViewRow.Subcategory), ListSortDirection.Ascending));
            }
            else if (ShouldGroupByCategory)
            {
                LibraryRowsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LibraryViewRow.Category)));

                if (ShouldGroupBySubcategory)
                {
                    LibraryRowsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LibraryViewRow.Subcategory)));
                }

                LibraryRowsView.SortDescriptions.Add(new SortDescription(nameof(LibraryViewRow.Category), ListSortDirection.Ascending));

                if (ShouldGroupBySubcategory)
                {
                    LibraryRowsView.SortDescriptions.Add(new SortDescription(nameof(LibraryViewRow.Subcategory), ListSortDirection.Ascending));
                }

                if (SelectedView.Name == "composer - track title")
                {
                    LibraryRowsView.SortDescriptions.Add(new SortDescription(nameof(LibraryViewRow.Title), ListSortDirection.Ascending));
                    LibraryRowsView.SortDescriptions.Add(new SortDescription(nameof(LibraryViewRow.Opus), ListSortDirection.Ascending));
                }
                else if (SelectedView.Name == "composer - opus")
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

    private bool ShouldGroupByCategory => LibraryGridLayout.ShouldGroupByCategory(SelectedView);

    private bool ShouldGroupBySubcategory => LibraryGridLayout.ShouldGroupBySubcategory(SelectedView);

    private bool IsCategorizedIndexView => LibraryGridLayout.IsCategorizedIndexView(SelectedView);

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
