using System.Collections.ObjectModel;
using System.ComponentModel;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;

namespace Cadenza.Presentation.ViewModels;

// Builds the catalog view and navigation definitions while preserving stable persisted names.
public static class LibraryViewCatalog
{
    // Creates the available browse options for general Music and each supported genre.
    public static ObservableCollection<LibraryViewOption> BuildViewOptions()
    {
        var options = new ObservableCollection<LibraryViewOption>();

        AddViewOptions(options, "Music", null, new[]
        {
            ("index", LibraryViewMode.AllDiscs),
            ("folder tree", LibraryViewMode.AllDiscs),
            ("conductor", LibraryViewMode.ByConductor),
            ("orchestra", LibraryViewMode.ByOrchestra),
            ("performed by", LibraryViewMode.ByPerformer)
        });

        AddClassicalViewOptions(options, "Music: Baroque", "Baroque");
        AddClassicalViewOptions(options, "Music: Classical", "Classical");
        AddClassicalViewOptions(options, "Music: Classical Compilations", "ClassicCompilations");
        AddClassicalViewOptions(options, "Music: Gregorian", "Gregorian");
        AddClassicalViewOptions(options, "Music: Neoclassical", "Neoclassical");

        AddModernViewOptions(options, "Music: Christmas", "Christmas");
        AddModernViewOptions(options, "Music: Modern Compilations", "Compilations");
        AddModernViewOptions(options, "Music: Ethnic", "Ethnic");
        AddModernViewOptions(options, "Music: Folk", "Folk");
        AddModernViewOptions(options, "Music: Heavy Metal", "HeavyMetal");
        AddModernViewOptions(options, "Music: Jazz & Neo", "JazzNeo");
        AddModernViewOptions(options, "Music: Modern", "Modern");
        AddModernViewOptions(options, "Music: Musical", "MusicalPlays");
        AddModernViewOptions(options, "Music: New Age", "NewAge");
        AddModernViewOptions(options, "Music: Russian", "Russian");
        AddModernViewOptions(options, "Music: Singer-Songwriter", "SingerSongwriter");
        AddModernViewOptions(options, "Music: Sounds & Other", "SoundsOther");
        AddModernViewOptions(options, "Music: Techno", "Techno");

        return options;
    }

    // Builds the displayed navigation tree linked to the supplied view definitions and selection handlers.
    public static ObservableCollection<LibraryNavigationItem> BuildNavigationItems(
        IReadOnlyCollection<LibraryViewOption> viewOptions,
        PropertyChangedEventHandler itemPropertyChangedHandler)
    {
        var rootItems = new ObservableCollection<LibraryNavigationItem>();

        AddGeneralMusicCategory(rootItems, viewOptions, isExpanded: true);
        AddClassicalCategory(rootItems, viewOptions, "Music: Baroque", "Baroque");
        AddClassicalCategory(rootItems, viewOptions, "Music: Classical", "Classical");
        AddClassicalCategory(rootItems, viewOptions, "Music: Classical Compilations", "ClassicCompilations");
        AddClassicalCategory(rootItems, viewOptions, "Music: Gregorian", "Gregorian");
        AddClassicalCategory(rootItems, viewOptions, "Music: Neoclassical", "Neoclassical");

        AddSeparator(rootItems);
        AddModernCategory(rootItems, viewOptions, "Music: Christmas", "Christmas");
        AddModernCategory(rootItems, viewOptions, "Music: Modern Compilations", "Compilations");
        AddModernCategory(rootItems, viewOptions, "Music: Ethnic", "Ethnic");
        AddModernCategory(rootItems, viewOptions, "Music: Folk", "Folk");
        AddModernCategory(rootItems, viewOptions, "Music: Heavy Metal", "HeavyMetal");
        AddModernCategory(rootItems, viewOptions, "Music: Jazz & Neo", "JazzNeo");
        AddModernCategory(rootItems, viewOptions, "Music: Modern", "Modern");
        AddModernCategory(rootItems, viewOptions, "Music: Musical", "MusicalPlays");
        AddModernCategory(rootItems, viewOptions, "Music: New Age", "NewAge");
        AddModernCategory(rootItems, viewOptions, "Music: Russian", "Russian");
        AddModernCategory(rootItems, viewOptions, "Music: Singer-Songwriter", "SingerSongwriter");
        AddModernCategory(rootItems, viewOptions, "Music: Sounds & Other", "SoundsOther");
        AddModernCategory(rootItems, viewOptions, "Music: Techno", "Techno");

        foreach (var item in Flatten(rootItems))
        {
            item.PropertyChanged += itemPropertyChangedHandler;
        }

        return rootItems;
    }

    // Identifies categories that use classical track-level browse layout.
    public static bool IsClassicalCategory(string categoryName)
    {
        return categoryName is "Music: Baroque"
            or "Music: Classical"
            or "Music: Classical Compilations"
            or "Music: Classic Compilations"
            or "Music: Gregorian"
            or "Music: Neoclassical";
    }

    // Translates older category keys when restoring saved navigation.
    public static string NormalizeCategoryName(string categoryName)
    {
        return categoryName switch
        {
            "Music: Classic" => "Music: Classical",
            "Music: Classic Compilations" => "Music: Classical Compilations",
            "Music: Compilations" => "Music: Modern Compilations",
            "Music: Musical & Plays" => "Music: Musical",
            _ => categoryName
        };
    }

    // Translates the historical classical genre spelling in persisted view preferences.
    public static string? NormalizeGenreFilter(string? genreFilter)
    {
        return string.Equals(genreFilter, "Classic", StringComparison.OrdinalIgnoreCase)
            ? "Classical"
            : genreFilter;
    }

    // Checks whether a category subtree contains the given view for selection synchronization.
    public static bool ContainsView(LibraryNavigationItem item, LibraryViewOption viewOption)
    {
        return item.ViewOption == viewOption
            || item.Children.Any(child => ContainsView(child, viewOption));
    }

    // Recognizes the view definitions that use the physical Folder Tree workspace.
    public static bool IsFolderTreeView(LibraryViewOption viewOption) =>
        viewOption.Name == "folder tree"
        && (string.Equals(viewOption.CategoryName, "Music", StringComparison.Ordinal)
            || AudioGenreStorageCatalog.TryGetByCategoryName(viewOption.CategoryName, out _));

    // Enumerates the navigation tree recursively so a saved view can be located anywhere in it.
    public static IEnumerable<LibraryNavigationItem> Flatten(IEnumerable<LibraryNavigationItem> items)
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

    private static void AddClassicalViewOptions(
        ICollection<LibraryViewOption> options,
        string categoryName,
        string genreFilter)
    {
        var views = new List<(string Name, LibraryViewMode Mode)>
        {
            ("index", LibraryViewMode.AllDiscs),
        };

        views.Add(("folder tree", LibraryViewMode.AllDiscs));

        views.AddRange(new[]
        {
            ("composer", LibraryViewMode.ByComposer),
            ("conductor", LibraryViewMode.ByConductor),
            ("orchestra", LibraryViewMode.ByOrchestra),
            ("performed by", LibraryViewMode.ByPerformer),
            ("instrument", LibraryViewMode.ByInstrument),
            ("composer - opus", LibraryViewMode.ByComposer),
            ("composer - disc title", LibraryViewMode.ByComposer),
            ("composer - track title", LibraryViewMode.ByComposerTitle)
        });
        AddViewOptions(options, categoryName, genreFilter, views);
    }

    private static void AddModernViewOptions(
        ICollection<LibraryViewOption> options,
        string categoryName,
        string? genreFilter)
    {
        AddViewOptions(options, categoryName, genreFilter, new[]
        {
            ("index", LibraryViewMode.AllDiscs),
            ("folder tree", LibraryViewMode.AllDiscs),
            ("performed by", LibraryViewMode.ByPerformer)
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

    private static void AddGeneralMusicCategory(
        ICollection<LibraryNavigationItem> rootItems,
        IReadOnlyCollection<LibraryViewOption> viewOptions,
        bool isExpanded = false)
    {
        AddCategory(rootItems, viewOptions, "Music", null, isExpanded, new[]
        {
            "index",
            "folder tree",
            "conductor",
            "orchestra",
            "performed by"
        });
    }

    private static void AddClassicalCategory(
        ICollection<LibraryNavigationItem> rootItems,
        IReadOnlyCollection<LibraryViewOption> viewOptions,
        string categoryName,
        string genreFilter,
        bool isExpanded = false)
    {
        var viewNames = new List<string>
        {
            "index",
        };

        viewNames.Add("folder tree");

        viewNames.AddRange(new[]
        {
            "composer",
            "conductor",
            "orchestra",
            "performed by",
            "instrument",
            "composer - opus",
            "composer - disc title",
            "composer - track title"
        });
        AddCategory(rootItems, viewOptions, categoryName, genreFilter, isExpanded, viewNames);
    }

    private static void AddModernCategory(
        ICollection<LibraryNavigationItem> rootItems,
        IReadOnlyCollection<LibraryViewOption> viewOptions,
        string categoryName,
        string? genreFilter = null,
        bool isExpanded = false)
    {
        AddCategory(rootItems, viewOptions, categoryName, genreFilter, isExpanded, new[] { "index", "folder tree", "performed by" });
    }

    private static void AddSeparator(ICollection<LibraryNavigationItem> rootItems)
    {
        rootItems.Add(new LibraryNavigationItem(string.Empty, isSeparator: true));
    }

    private static void AddCategory(
        ICollection<LibraryNavigationItem> rootItems,
        IReadOnlyCollection<LibraryViewOption> viewOptions,
        string categoryName,
        string? genreFilter,
        bool isExpanded,
        IEnumerable<string> viewNames)
    {
        var category = new LibraryNavigationItem(categoryName, displayName: GetCategoryDisplayName(categoryName))
        {
            IsExpanded = isExpanded
        };

        foreach (var viewName in viewNames)
        {
            AddView(category, viewOptions, categoryName, genreFilter, viewName);
        }

        rootItems.Add(category);
    }

    private static void AddView(
        LibraryNavigationItem parent,
        IReadOnlyCollection<LibraryViewOption> viewOptions,
        string categoryName,
        string? genreFilter,
        string viewName)
    {
        var viewOption = viewOptions.Single(option =>
            option.CategoryName == categoryName
            && option.GenreFilter == genreFilter
            && option.Name == viewName);

        parent.Children.Add(new LibraryNavigationItem(viewName, viewOption));
    }

    private static string GetCategoryDisplayName(string categoryName)
    {
        const string musicPrefix = "Music: ";
        return categoryName switch
        {
            "Music: Musical" => "Musical & Plays",
            _ when categoryName.StartsWith(musicPrefix, StringComparison.Ordinal) => categoryName[musicPrefix.Length..],
            _ => categoryName
        };
    }
}
