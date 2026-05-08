using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Models;
using MusicLibrary.Domain.Enums;
using MusicLibrary.Presentation.Commands;

namespace MusicLibrary.Presentation.ViewModels;

public sealed class MainWindowViewModel : ObservableObject
{
    private const string DiscIndexColumnName = "DiscIndex";
    private const string TitleColumnName = "Title";
    private const string OpusColumnName = "Opus";
    private const string ConductorColumnName = "Conductor";
    private const string OrchestraColumnName = "Orchestra";
    private const string ArtistColumnName = "Artist";
    private const string GenreColumnName = "Genre";
    private const double MinimumStoredColumnWidth = 40;

    private static readonly string[] DefaultColumnOrder =
    {
        DiscIndexColumnName,
        TitleColumnName,
        OpusColumnName,
        ConductorColumnName,
        OrchestraColumnName,
        ArtistColumnName,
        GenreColumnName
    };
    private static readonly string ColumnWidthsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "MusicLibrary",
        "column-widths.json");
    private static readonly string UiStatePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "MusicLibrary",
        "ui-state.json");

    private readonly IMusicLibraryQueryService queryService;
    private readonly IMusicLibraryEditingService editingService;
    private readonly Dictionary<string, Dictionary<string, DataGridLength>> columnWidths = new();
    private string searchText = string.Empty;
    private LibraryViewOption selectedView;
    private LibraryViewRow? selectedRow;
    private DiscEditViewModel? selectedDisc;
    private LibraryNavigationItem? selectedNavigationItem;
    private bool isBusy;
    private bool isEditorOpen;
    private string statusMessage = "Ready";
    private string? errorMessage;

    public MainWindowViewModel(
        IMusicLibraryQueryService queryService,
        IMusicLibraryEditingService editingService)
    {
        this.queryService = queryService;
        this.editingService = editingService;

        ViewOptions = BuildViewOptions();
        NavigationItems = BuildNavigationItems();
        selectedView = LoadSavedView() ?? ViewOptions.Single(option =>
            option.CategoryName == "Music"
            && option.Name == "index");
        DiscQualities = new[] { string.Empty }
            .Concat(Enum.GetNames<DiscQuality>().Where(name => name != nameof(DiscQuality.Unknown)))
            .ToArray();
        TrackGenres = new[] { string.Empty }
            .Concat(Enum.GetNames<TrackGenre>().Where(name => name != nameof(TrackGenre.Unknown)))
            .ToArray();
        LoadColumnWidths();
        LibraryRows = new ObservableCollection<LibraryViewRow>();
        LibraryRowsView = CollectionViewSource.GetDefaultView(LibraryRows);

        SearchCommand = new AsyncRelayCommand(LoadRowsAsync, () => !IsBusy);
        EditSelectionCommand = new AsyncRelayCommand(OpenEditorAsync, () => !IsBusy && SelectedRow is not null);
        SaveCommand = new AsyncRelayCommand(SaveAsync, () => !IsBusy && IsEditorOpen && SelectedDisc is not null);
        CancelCommand = new AsyncRelayCommand(CancelEditingAsync, () => !IsBusy && IsEditorOpen);
        SelectNavigationItemForView(selectedView);
    }

    public ObservableCollection<LibraryNavigationItem> NavigationItems { get; }

    public ObservableCollection<LibraryViewOption> ViewOptions { get; }

    public ObservableCollection<LibraryViewRow> LibraryRows { get; }

    public ICollectionView LibraryRowsView { get; }

    public IReadOnlyCollection<string> DiscQualities { get; }

    public IReadOnlyCollection<string> TrackGenres { get; }

    public AsyncRelayCommand SearchCommand { get; }

    public AsyncRelayCommand EditSelectionCommand { get; }

    public AsyncRelayCommand SaveCommand { get; }

    public AsyncRelayCommand CancelCommand { get; }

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
                CloseEditor();
                SelectNavigationItemForView(selectedView);
                RaiseColumnLayoutChanged();
                SaveCurrentView();
                SearchCommand.Execute(null);
            }
        }
    }

    public bool ShowDiscIndexColumn => CurrentColumnOrder.Contains(DiscIndexColumnName);

    public bool ShowTitleColumn => CurrentColumnOrder.Contains(TitleColumnName);

    public string TitleColumnHeader => IsModernView ? "title" : "track title";

    public bool ShowArtistColumn => CurrentColumnOrder.Contains(ArtistColumnName);

    public bool ShowConductorColumn => CurrentColumnOrder.Contains(ConductorColumnName);

    public bool ShowOrchestraColumn => CurrentColumnOrder.Contains(OrchestraColumnName);

    public bool ShowOpusColumn => CurrentColumnOrder.Contains(OpusColumnName);

    public bool ShowGenreColumn => CurrentColumnOrder.Contains(GenreColumnName);

    public int DiscIndexColumnDisplayIndex => GetColumnDisplayIndex(DiscIndexColumnName);

    public int TitleColumnDisplayIndex => GetColumnDisplayIndex(TitleColumnName);

    public int OpusColumnDisplayIndex => GetColumnDisplayIndex(OpusColumnName);

    public int ConductorColumnDisplayIndex => GetColumnDisplayIndex(ConductorColumnName);

    public int OrchestraColumnDisplayIndex => GetColumnDisplayIndex(OrchestraColumnName);

    public int ArtistColumnDisplayIndex => GetColumnDisplayIndex(ArtistColumnName);

    public int GenreColumnDisplayIndex => GetColumnDisplayIndex(GenreColumnName);

    public Thickness RowDiscIndexMargin => GetRowColumnMargin(DiscIndexColumnName);

    public Thickness RowTitleMargin => GetRowColumnMargin(TitleColumnName);

    public Thickness RowOpusMargin => GetRowColumnMargin(OpusColumnName);

    public Thickness RowConductorMargin => GetRowColumnMargin(ConductorColumnName);

    public Thickness RowOrchestraMargin => GetRowColumnMargin(OrchestraColumnName);

    public Thickness RowArtistMargin => GetRowColumnMargin(ArtistColumnName);

    public Thickness RowGenreMargin => GetRowColumnMargin(GenreColumnName);

    public DataGridLength DiscIndexColumnWidth => GetColumnWidth(DiscIndexColumnName);

    public DataGridLength TitleColumnWidth => GetColumnWidth(TitleColumnName);

    public DataGridLength OpusColumnWidth => GetColumnWidth(OpusColumnName);

    public DataGridLength ConductorColumnWidth => GetColumnWidth(ConductorColumnName);

    public DataGridLength OrchestraColumnWidth => GetColumnWidth(OrchestraColumnName);

    public DataGridLength ArtistColumnWidth => GetColumnWidth(ArtistColumnName);

    public DataGridLength GenreColumnWidth => GetColumnWidth(GenreColumnName);

    private bool IsModernView => SelectedView.CategoryName != "Music"
        && SelectedView.GenreFilter is not null
        && !IsClassicalCategory(SelectedView.CategoryName);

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
                EditSelectionCommand.RaiseCanExecuteChanged();

                if (IsEditorOpen)
                {
                    _ = LoadSelectedDiscAsync();
                }
                else if (selectedRow is not null)
                {
                    StatusMessage = $"Selected {selectedRow.DiscTitle}";
                }
            }
        }
    }

    public DiscEditViewModel? SelectedDisc
    {
        get => selectedDisc;
        private set
        {
            if (SetProperty(ref selectedDisc, value))
            {
                SaveCommand.RaiseCanExecuteChanged();
                CancelCommand.RaiseCanExecuteChanged();
                EditSelectionCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsEditorOpen
    {
        get => isEditorOpen;
        private set
        {
            if (SetProperty(ref isEditorOpen, value))
            {
                SaveCommand.RaiseCanExecuteChanged();
                CancelCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsBusy
    {
        get => isBusy;
        private set
        {
            if (SetProperty(ref isBusy, value))
            {
                SearchCommand.RaiseCanExecuteChanged();
                EditSelectionCommand.RaiseCanExecuteChanged();
                SaveCommand.RaiseCanExecuteChanged();
                CancelCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string StatusMessage
    {
        get => statusMessage;
        private set => SetProperty(ref statusMessage, value);
    }

    public string? ErrorMessage
    {
        get => errorMessage;
        private set => SetProperty(ref errorMessage, value);
    }

    public Task InitializeAsync()
    {
        return LoadRowsAsync();
    }

    public static string UiStateFilePath => UiStatePath;

    private async Task LoadRowsAsync()
    {
        await RunBusyAsync(async () =>
        {
            var rows = await queryService.SearchRowsAsync(
                SearchText,
                SelectedView.Mode,
                SelectedView.Name,
                SelectedView.GenreFilter);
            ConfigureGrouping();

            LibraryRows.Clear();

            foreach (var row in rows)
            {
                LibraryRows.Add(row);
            }

            StatusMessage = $"{LibraryRows.Count} rows loaded";
        });
    }

    private async Task LoadSelectedDiscAsync()
    {
        if (SelectedRow is null)
        {
            SelectedDisc = null;
            return;
        }

        await RunBusyAsync(async () =>
        {
            var disc = await queryService.GetDiscForEditingAsync(SelectedRow.DiscId);
            SelectedDisc = disc is null ? null : new DiscEditViewModel(disc);
            StatusMessage = SelectedDisc is null ? "Disc not found" : $"Editing {SelectedDisc.Title}";
        });
    }

    private async Task ReloadSelectedDiscAsync()
    {
        await LoadSelectedDiscAsync();
    }

    private async Task OpenEditorAsync()
    {
        if (SelectedRow is null)
        {
            return;
        }

        IsEditorOpen = true;
        await LoadSelectedDiscAsync();
    }

    private async Task CancelEditingAsync()
    {
        await ReloadSelectedDiscAsync();
        CloseEditor();
        StatusMessage = SelectedRow is null
            ? "Editing cancelled"
            : $"Editing cancelled for {SelectedRow.DiscTitle}";
    }

    private async Task SaveAsync()
    {
        if (SelectedDisc is null)
        {
            return;
        }

        await RunBusyAsync(async () =>
        {
            await editingService.SaveDiscAsync(SelectedDisc.ToModel());
            StatusMessage = $"Saved {SelectedDisc.Title}";
            await LoadRowsAsync();
        });
    }

    private void CloseEditor()
    {
        IsEditorOpen = false;
        SelectedDisc = null;
    }

    private async Task RunBusyAsync(Func<Task> action)
    {
        IsBusy = true;
        ErrorMessage = null;

        try
        {
            await action();
        }
        catch (MusicLibraryValidationException exception)
        {
            ErrorMessage = string.Join(Environment.NewLine, exception.Errors);
        }
        catch (Exception exception)
        {
            ErrorMessage = exception.Message;
        }
        finally
        {
            IsBusy = false;
        }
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

    private bool ShouldGroupByCategory => SelectedView.Name is "artist" or "conductor" or "orchestra" or "instrument"
        || SelectedView.Name.StartsWith("composer", StringComparison.OrdinalIgnoreCase);

    private bool ShouldGroupBySubcategory => SelectedView.Name is "artist" or "conductor" or "instrument" or "orchestra"
        || SelectedView.Name == "composer - disc title";

    private bool ShouldIndentRows => IsCategorizedIndexView || ShouldGroupByCategory;

    private bool IsCategorizedIndexView => SelectedView.Name == "index"
        && (SelectedView.CategoryName == "Music" || IsClassicalCategory(SelectedView.CategoryName));

    private string[] CurrentColumnOrder
    {
        get
        {
            if (IsModernView)
            {
                return SelectedView.Name == "artist"
                    ? new[] { TitleColumnName, DiscIndexColumnName }
                    : new[] { DiscIndexColumnName, ArtistColumnName, TitleColumnName };
            }

            if (SelectedView.CategoryName == "Music")
            {
                return SelectedView.Name switch
                {
                    "artist" => new[]
                    {
                        TitleColumnName,
                        OpusColumnName,
                        ConductorColumnName,
                        OrchestraColumnName,
                        GenreColumnName,
                        DiscIndexColumnName
                    },
                    "conductor" => new[]
                    {
                        TitleColumnName,
                        OpusColumnName,
                        ArtistColumnName,
                        OrchestraColumnName,
                        GenreColumnName,
                        DiscIndexColumnName
                    },
                    "orchestra" => new[]
                    {
                        TitleColumnName,
                        OpusColumnName,
                        ConductorColumnName,
                        ArtistColumnName,
                        GenreColumnName,
                        DiscIndexColumnName
                    },
                    _ => new[]
                    {
                        TitleColumnName,
                        OpusColumnName,
                        ConductorColumnName,
                        OrchestraColumnName,
                        ArtistColumnName,
                        GenreColumnName
                    }
                };
            }

            if (IsClassicalCategory(SelectedView.CategoryName))
            {
                return SelectedView.Name switch
                {
                    "artist" => new[]
                    {
                        TitleColumnName,
                        OpusColumnName,
                        ConductorColumnName,
                        OrchestraColumnName,
                        DiscIndexColumnName
                    },
                    "composer - opus" => new[]
                    {
                        OpusColumnName,
                        TitleColumnName,
                        ConductorColumnName,
                        OrchestraColumnName,
                        ArtistColumnName
                    },
                    "conductor" => new[]
                    {
                        OpusColumnName,
                        TitleColumnName,
                        OrchestraColumnName,
                        ArtistColumnName
                    },
                    "instrument" => new[]
                    {
                        OpusColumnName,
                        TitleColumnName,
                        ConductorColumnName,
                        OrchestraColumnName,
                        ArtistColumnName
                    },
                    "orchestra" => new[]
                    {
                        OpusColumnName,
                        TitleColumnName,
                        ConductorColumnName,
                        ArtistColumnName
                    },
                    _ => new[]
                    {
                        TitleColumnName,
                        OpusColumnName,
                        ConductorColumnName,
                        OrchestraColumnName,
                        ArtistColumnName
                    }
                };
            }

            return DefaultColumnOrder;
        }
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

        if (CurrentColumnOrder.LastOrDefault() == columnName)
        {
            return new DataGridLength(1, DataGridLengthUnitType.Star);
        }

        return columnName switch
        {
            DiscIndexColumnName => new DataGridLength(72),
            TitleColumnName => new DataGridLength(300),
            OpusColumnName => new DataGridLength(86),
            ConductorColumnName => new DataGridLength(150),
            OrchestraColumnName => new DataGridLength(210),
            ArtistColumnName => new DataGridLength(260),
            GenreColumnName => new DataGridLength(110),
            _ => DataGridLength.Auto
        };
    }

    public void SaveColumnWidth(string columnName, DataGridLength width)
    {
        if (!DefaultColumnOrder.Contains(columnName) || CurrentColumnOrder.LastOrDefault() == columnName)
        {
            return;
        }

        if (!IsSavableColumnWidth(width))
        {
            return;
        }

        GetColumnWidthsForCurrentView()[columnName] = new DataGridLength(width.DisplayValue);
        SaveColumnWidths();
    }

    private static bool IsSavableColumnWidth(DataGridLength width)
    {
        return !double.IsNaN(width.DisplayValue)
            && !double.IsInfinity(width.DisplayValue)
            && width.DisplayValue >= MinimumStoredColumnWidth;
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
        var viewKey = $"{SelectedView.CategoryName}\\{SelectedView.Name}";

        if (!columnWidths.TryGetValue(viewKey, out var widths))
        {
            widths = new Dictionary<string, DataGridLength>();
            columnWidths.Add(viewKey, widths);
        }

        return widths;
    }

    private void LoadColumnWidths()
    {
        if (!File.Exists(ColumnWidthsPath))
        {
            return;
        }

        try
        {
            var storedWidths = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, StoredColumnWidth>>>(
                File.ReadAllText(ColumnWidthsPath));

            if (storedWidths is null)
            {
                return;
            }

            foreach (var viewWidths in storedWidths)
            {
                var widths = new Dictionary<string, DataGridLength>();

                foreach (var columnWidth in viewWidths.Value)
                {
                    if (!DefaultColumnOrder.Contains(columnWidth.Key))
                    {
                        continue;
                    }

                    var width = new DataGridLength(
                        columnWidth.Value.Value,
                        columnWidth.Value.UnitType);

                    if (IsUsableStoredColumnWidth(width))
                    {
                        widths[columnWidth.Key] = width;
                    }
                }

                columnWidths[viewWidths.Key] = widths;
            }

            SaveColumnWidths();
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
            var directory = Path.GetDirectoryName(ColumnWidthsPath);

            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var storedWidths = columnWidths.ToDictionary(
                viewWidths => viewWidths.Key,
                viewWidths => viewWidths.Value.ToDictionary(
                    columnWidth => columnWidth.Key,
                    columnWidth => new StoredColumnWidth(
                        columnWidth.Value.Value,
                        columnWidth.Value.UnitType)));

            var json = JsonSerializer.Serialize(
                storedWidths,
                new JsonSerializerOptions { WriteIndented = true });

            File.WriteAllText(ColumnWidthsPath, json);
        }
        catch (Exception exception)
        {
            ErrorMessage = $"Could not save column widths: {exception.Message}";
        }
    }

    private sealed record StoredColumnWidth(double Value, DataGridLengthUnitType UnitType);

    private LibraryViewOption? LoadSavedView()
    {
        try
        {
            var state = LoadUiState();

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
            var state = LoadUiState() ?? new StoredUiState();
            state.SelectedView = new StoredSelectedView(
                SelectedView.CategoryName,
                SelectedView.Name,
                SelectedView.GenreFilter);
            SaveUiState(state);
        }
        catch (Exception exception)
        {
            ErrorMessage = $"Could not save selected view: {exception.Message}";
        }
    }

    public static StoredUiState? LoadUiState()
    {
        if (!File.Exists(UiStatePath))
        {
            return null;
        }

        return JsonSerializer.Deserialize<StoredUiState>(File.ReadAllText(UiStatePath));
    }

    public static void SaveUiState(StoredUiState state)
    {
        var directory = Path.GetDirectoryName(UiStatePath);

        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(
            state,
            new JsonSerializerOptions { WriteIndented = true });

        File.WriteAllText(UiStatePath, json);
    }

    public sealed class StoredUiState
    {
        public StoredSelectedView? SelectedView { get; set; }

        public StoredWindowBounds? WindowBounds { get; set; }
    }

    public sealed record StoredSelectedView(string CategoryName, string Name, string? GenreFilter);

    public sealed record StoredWindowBounds(
        double Left,
        double Top,
        double Width,
        double Height,
        bool IsMaximized);

    private Thickness GetRowColumnMargin(string columnName)
    {
        return ShouldIndentRows && CurrentColumnOrder.FirstOrDefault() == columnName
            ? new Thickness(28, 0, 0, 0)
            : new Thickness(0);
    }

    private void RaiseColumnLayoutChanged()
    {
        OnPropertyChanged(nameof(ShowDiscIndexColumn));
        OnPropertyChanged(nameof(ShowTitleColumn));
        OnPropertyChanged(nameof(TitleColumnHeader));
        OnPropertyChanged(nameof(ShowArtistColumn));
        OnPropertyChanged(nameof(ShowConductorColumn));
        OnPropertyChanged(nameof(ShowOrchestraColumn));
        OnPropertyChanged(nameof(ShowOpusColumn));
        OnPropertyChanged(nameof(ShowGenreColumn));
        OnPropertyChanged(nameof(DiscIndexColumnDisplayIndex));
        OnPropertyChanged(nameof(TitleColumnDisplayIndex));
        OnPropertyChanged(nameof(OpusColumnDisplayIndex));
        OnPropertyChanged(nameof(ConductorColumnDisplayIndex));
        OnPropertyChanged(nameof(OrchestraColumnDisplayIndex));
        OnPropertyChanged(nameof(ArtistColumnDisplayIndex));
        OnPropertyChanged(nameof(GenreColumnDisplayIndex));
        OnPropertyChanged(nameof(RowDiscIndexMargin));
        OnPropertyChanged(nameof(RowTitleMargin));
        OnPropertyChanged(nameof(RowOpusMargin));
        OnPropertyChanged(nameof(RowConductorMargin));
        OnPropertyChanged(nameof(RowOrchestraMargin));
        OnPropertyChanged(nameof(RowArtistMargin));
        OnPropertyChanged(nameof(RowGenreMargin));
        OnPropertyChanged(nameof(DiscIndexColumnWidth));
        OnPropertyChanged(nameof(TitleColumnWidth));
        OnPropertyChanged(nameof(OpusColumnWidth));
        OnPropertyChanged(nameof(ConductorColumnWidth));
        OnPropertyChanged(nameof(OrchestraColumnWidth));
        OnPropertyChanged(nameof(ArtistColumnWidth));
        OnPropertyChanged(nameof(GenreColumnWidth));
    }

    private ObservableCollection<LibraryNavigationItem> BuildNavigationItems()
    {
        var rootItems = new ObservableCollection<LibraryNavigationItem>();

        AddGeneralMusicCategory(rootItems, isExpanded: true);
        AddClassicalCategory(rootItems, "Music: Baroque", "Baroque");
        AddClassicalCategory(rootItems, "Music: Classic", "Classic");
        AddClassicalCategory(rootItems, "Music: Classic Compilations", "ClassicCompilations");
        AddClassicalCategory(rootItems, "Music: Gregorian", "Gregorian");

        AddModernCategory(rootItems, "Music: Christmas", "Christmas");
        AddModernCategory(rootItems, "Music: Compilations", "Compilations");
        AddModernCategory(rootItems, "Music: Ethnic", "Ethnic");
        AddModernCategory(rootItems, "Music: Folk", "Folk");
        AddModernCategory(rootItems, "Music: Heavy Metal", "HeavyMetal");
        AddModernCategory(rootItems, "Music: Jazz & Neo", "JazzNeo");
        AddModernCategory(rootItems, "Music: Modern", "Modern");
        AddModernCategory(rootItems, "Music: Musical & Plays", "MusicalPlays");
        AddModernCategory(rootItems, "Music: Neoclassical", "Neoclassical");
        AddModernCategory(rootItems, "Music: New Age", "NewAge");
        AddModernCategory(rootItems, "Music: Russian", "Russian");
        AddModernCategory(rootItems, "Music: Singer-Songwriter", "SingerSongwriter");
        AddModernCategory(rootItems, "Music: Sounds & Other", "SoundsOther");
        AddModernCategory(rootItems, "Music: Techno", "Techno");

        foreach (var item in Flatten(rootItems))
        {
            item.PropertyChanged += OnNavigationItemPropertyChanged;
        }

        return rootItems;
    }

    private ObservableCollection<LibraryViewOption> BuildViewOptions()
    {
        var options = new ObservableCollection<LibraryViewOption>();

        AddViewOptions(options, "Music", null, new[]
        {
            ("index", LibraryViewMode.AllDiscs),
            ("artist", LibraryViewMode.ByArtist),
            ("conductor", LibraryViewMode.ByConductor),
            ("orchestra", LibraryViewMode.ByOrchestra)
        });

        AddClassicalViewOptions(options, "Music: Baroque", "Baroque");
        AddClassicalViewOptions(options, "Music: Classic", "Classic");
        AddClassicalViewOptions(options, "Music: Classic Compilations", "ClassicCompilations");
        AddClassicalViewOptions(options, "Music: Gregorian", "Gregorian");

        AddModernViewOptions(options, "Music: Christmas", "Christmas");
        AddModernViewOptions(options, "Music: Compilations", "Compilations");
        AddModernViewOptions(options, "Music: Ethnic", "Ethnic");
        AddModernViewOptions(options, "Music: Folk", "Folk");
        AddModernViewOptions(options, "Music: Heavy Metal", "HeavyMetal");
        AddModernViewOptions(options, "Music: Jazz & Neo", "JazzNeo");
        AddModernViewOptions(options, "Music: Modern", "Modern");
        AddModernViewOptions(options, "Music: Musical & Plays", "MusicalPlays");
        AddModernViewOptions(options, "Music: Neoclassical", "Neoclassical");
        AddModernViewOptions(options, "Music: New Age", "NewAge");
        AddModernViewOptions(options, "Music: Russian", "Russian");
        AddModernViewOptions(options, "Music: Singer-Songwriter", "SingerSongwriter");
        AddModernViewOptions(options, "Music: Sounds & Other", "SoundsOther");
        AddModernViewOptions(options, "Music: Techno", "Techno");

        return options;
    }

    private static void AddClassicalViewOptions(
        ICollection<LibraryViewOption> options,
        string categoryName,
        string genreFilter)
    {
        AddViewOptions(options, categoryName, genreFilter, new[]
        {
            ("index", LibraryViewMode.AllDiscs),
            ("composer", LibraryViewMode.ByComposer),
            ("conductor", LibraryViewMode.ByConductor),
            ("orchestra", LibraryViewMode.ByOrchestra),
            ("artist", LibraryViewMode.ByArtist),
            ("instrument", LibraryViewMode.ByInstrument),
            ("composer - opus", LibraryViewMode.ByComposer),
            ("composer - disc title", LibraryViewMode.ByComposer),
            ("composer - track title", LibraryViewMode.ByComposerTitle)
        });
    }

    private static void AddModernViewOptions(
        ICollection<LibraryViewOption> options,
        string categoryName,
        string? genreFilter)
    {
        AddViewOptions(options, categoryName, genreFilter, new[]
        {
            ("index", LibraryViewMode.AllDiscs),
            ("artist", LibraryViewMode.ByArtist)
        });
    }

    private static void AddViewOptions(
        ICollection<LibraryViewOption> options,
        string categoryName,
        string? genreFilter,
        IEnumerable<(string Name, LibraryViewMode Mode)> views)
    {
        foreach (var view in views)
        {
            options.Add(new LibraryViewOption(view.Name, view.Mode, categoryName, genreFilter));
        }
    }

    private void AddGeneralMusicCategory(
        ICollection<LibraryNavigationItem> rootItems,
        bool isExpanded = false)
    {
        AddCategory(rootItems, "Music", null, isExpanded, new[]
        {
            "index",
            "artist",
            "conductor",
            "orchestra"
        });
    }

    private void AddClassicalCategory(
        ICollection<LibraryNavigationItem> rootItems,
        string categoryName,
        string genreFilter,
        bool isExpanded = false)
    {
        AddCategory(rootItems, categoryName, genreFilter, isExpanded, new[]
        {
            "index",
            "composer",
            "conductor",
            "orchestra",
            "artist",
            "instrument",
            "composer - opus",
            "composer - disc title",
            "composer - track title"
        });
    }

    private void AddModernCategory(
        ICollection<LibraryNavigationItem> rootItems,
        string categoryName,
        string? genreFilter = null,
        bool isExpanded = false)
    {
        AddCategory(rootItems, categoryName, genreFilter, isExpanded, new[] { "index", "artist" });
    }

    private static bool IsClassicalCategory(string categoryName)
    {
        return categoryName is "Music: Baroque"
            or "Music: Classic"
            or "Music: Classic Compilations"
            or "Music: Gregorian";
    }

    private void AddCategory(
        ICollection<LibraryNavigationItem> rootItems,
        string categoryName,
        string? genreFilter,
        bool isExpanded,
        IEnumerable<string> viewNames)
    {
        var category = new LibraryNavigationItem(categoryName)
        {
            IsExpanded = isExpanded
        };

        foreach (var viewName in viewNames)
        {
            AddView(category, categoryName, genreFilter, viewName);
        }

        rootItems.Add(category);
    }

    private void AddView(
        LibraryNavigationItem parent,
        string categoryName,
        string? genreFilter,
        string viewName)
    {
        var viewOption = ViewOptions.Single(option =>
            option.CategoryName == categoryName
            && option.GenreFilter == genreFilter
            && option.Name == viewName);

        parent.Children.Add(new LibraryNavigationItem(viewName, viewOption));
    }

    private void OnNavigationItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(LibraryNavigationItem.IsSelected)
            || sender is not LibraryNavigationItem { IsSelected: true, ViewOption: not null } item)
        {
            return;
        }

        SelectedNavigationItem = item;
        SelectedView = item.ViewOption;
    }

    private void SelectNavigationItemForView(LibraryViewOption viewOption)
    {
        foreach (var item in Flatten(NavigationItems))
        {
            item.IsSelected = item.ViewOption == viewOption;
        }

        foreach (var item in NavigationItems)
        {
            item.IsExpanded = ContainsView(item, viewOption);
        }
    }

    private static bool ContainsView(LibraryNavigationItem item, LibraryViewOption viewOption)
    {
        return item.ViewOption == viewOption
            || item.Children.Any(child => ContainsView(child, viewOption));
    }

    private static IEnumerable<LibraryNavigationItem> Flatten(IEnumerable<LibraryNavigationItem> items)
    {
        foreach (var item in items)
        {
            yield return item;

            foreach (var child in Flatten(item.Children))
            {
                yield return child;
            }
        }
    }
}
