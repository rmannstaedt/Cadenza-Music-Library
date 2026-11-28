using System.Collections.ObjectModel;
using System.ComponentModel;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Domain.Enums;

namespace Cadenza.Presentation.ViewModels;

// Derives tier navigation from committed genres and sources while preserving the keys used by saved views.
public static class LibraryViewCatalog
{
    private static readonly (string Name, LibraryViewMode Mode)[] CommonViews =
    [
        ("index", LibraryViewMode.AllDiscs),
        ("folder tree", LibraryViewMode.AllDiscs)
    ];

    private static readonly (string Name, LibraryViewMode Mode)[] MusicViews =
    [
        .. CommonViews,
        ("conductor", LibraryViewMode.ByConductor),
        ("orchestra", LibraryViewMode.ByOrchestra),
        ("performed by", LibraryViewMode.ByPerformer)
    ];

    private static readonly (string Name, LibraryViewMode Mode)[] CompositionViews =
    [
        .. CommonViews,
        ("composer", LibraryViewMode.ByComposer),
        ("conductor", LibraryViewMode.ByConductor),
        ("orchestra", LibraryViewMode.ByOrchestra),
        ("performed by", LibraryViewMode.ByPerformer),
        ("instrument", LibraryViewMode.ByInstrument),
        ("composer - opus", LibraryViewMode.ByComposer),
        ("composer - disc title", LibraryViewMode.ByComposer),
        ("composer - track title", LibraryViewMode.ByComposerTitle)
    ];

    private static readonly (string Name, LibraryViewMode Mode)[] DiscViews =
    [
        .. CommonViews,
        ("performed by", LibraryViewMode.ByPerformer)
    ];

    // Creates a stable view key for every view supplied by the genre type.
    public static ObservableCollection<LibraryViewOption> BuildViewOptions(GenreCatalogSnapshot? catalog = null,
        LibraryDataScope dataScope = LibraryDataScope.All, IReadOnlyCollection<AudioStorageRoot>? enabledRoots = null)
    {
        var options = new ObservableCollection<LibraryViewOption>(
            MusicViews.Select(view => new LibraryViewOption(view.Name, view.Mode, "Music")));
        var scopedRoots = enabledRoots is not null && LibraryDataScopeClassifier.GetSelectedRootRole(dataScope) is { } role
            ? enabledRoots.Where(root => root.Role == role).ToArray()
            : null;
        foreach (var genre in GenreNavigationLayout.InDefaultOrder((catalog ?? GenreCatalogSnapshot.Default).Active))
        {
            var scope = AudioGenreStorageCatalog.ForGenre(genre);
            if (scopedRoots is not null && !scopedRoots.Any(scope.Includes))
            {
                continue;
            }

            var views = genre.Type == GenreType.Composition ? CompositionViews : DiscViews;
            foreach (var view in views)
            {
                options.Add(new LibraryViewOption(view.Name, view.Mode, scope.CategoryName, genre.Key.Key)
                {
                    GenreType = genre.Type,
                    CategoryDisplayName = genre.Name
                });
            }
        }

        return options;
    }

    // Keeps the view options as the source of navigation so the menu and selected view use the same keys.
    public static ObservableCollection<LibraryNavigationItem> BuildNavigationItems(
        IReadOnlyCollection<LibraryViewOption> viewOptions, IReadOnlyList<GenreNavigationEntry> layout,
        PropertyChangedEventHandler itemPropertyChangedHandler)
    {
        var music = viewOptions.Where(option => option.GenreFilter is null);
        var genres = viewOptions.Where(option => option.GenreFilter is not null)
            .ToLookup(option => option.GenreFilter!, StringComparer.OrdinalIgnoreCase);
        var items = new ObservableCollection<LibraryNavigationItem> { BuildCategory(music) };
        foreach (var entry in layout)
        {
            if (entry.SpacerId is { } spacer && genres.Count > 0)
            {
                items.Add(new LibraryNavigationItem($"spacer-{spacer:N}", isSeparator: true, displayName: entry.GetSpacerCharacter()));
            }
            else if (entry.GenreKey is { } key && genres.Contains(key))
            {
                items.Add(BuildCategory(genres[key]));
            }
        }

        foreach (var item in Flatten(items))
        {
            item.PropertyChanged += itemPropertyChangedHandler;
        }
        return items;
    }

    private static LibraryNavigationItem BuildCategory(IEnumerable<LibraryViewOption> views)
    {
        var first = views.First();
        var category = new LibraryNavigationItem(first.CategoryName, displayName: first.CategoryDisplayName)
        {
            IsExpanded = first.GenreFilter is null
        };
        foreach (var option in views)
        {
            category.Children.Add(new LibraryNavigationItem(option.Name, option, displayName: option.DisplayName));
        }
        return category;
    }

    public static bool IsCompositionView(LibraryViewOption view) => view.GenreType is { } type
        ? type == GenreType.Composition
        : IsClassicalCategory(view.CategoryName);

    // Recognizes the original category identifiers for older settings and view callers.
    public static bool IsClassicalCategory(string categoryName) =>
        categoryName is "Music: Baroque" or "Music: Classical" or "Music: Classical Compilations"
            or "Music: Classic Compilations" or "Music: Gregorian" or "Music: Neoclassical";

    public static string NormalizeCategoryName(string categoryName) => categoryName switch
    {
        "Music: Classic" => "Music: Classical",
        "Music: Classic Compilations" => "Music: Classical Compilations",
        "Music: Compilations" => "Music: Modern Compilations",
        "Music: Musical & Plays" => "Music: Musical",
        _ => categoryName
    };

    public static string? NormalizeGenreFilter(string? genreFilter) =>
        string.Equals(genreFilter, "Classic", StringComparison.OrdinalIgnoreCase) ? "Classical" : genreFilter;

    public static bool ContainsView(LibraryNavigationItem item, LibraryViewOption viewOption) =>
        item.ViewOption == viewOption || item.Children.Any(child => ContainsView(child, viewOption));

    public static bool IsFolderTreeView(LibraryViewOption viewOption) =>
        viewOption.Name == "folder tree"
        && (viewOption.CategoryName == "Music" || viewOption.GenreFilter is not null);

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

}
