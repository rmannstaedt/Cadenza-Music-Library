using System.Windows.Controls;

namespace Cadenza.Presentation.ViewModels;

// Defines which columns and grouping rules apply to each catalog view.
public static class LibraryGridLayout
{
    public const string DiscIndexColumnName = "DiscIndex";
    public const string TitleColumnName = "Title";
    public const string OpusColumnName = "Opus";
    public const string ConductorColumnName = "Conductor";
    public const string OrchestraColumnName = "Orchestra";
    public const string PerformedByColumnName = "PerformedBy";
    public const string GenreColumnName = "Genre";
    public const double MinimumStoredColumnWidth = 40;

    public static readonly string[] DefaultColumnOrder =
    {
        DiscIndexColumnName,
        TitleColumnName,
        OpusColumnName,
        ConductorColumnName,
        OrchestraColumnName,
        PerformedByColumnName,
        GenreColumnName
    };

    // Identifies genre views that use the modern disc-oriented layout.
    public static bool IsModernView(LibraryViewOption selectedView)
    {
        return selectedView.CategoryName != "Music"
            && selectedView.GenreFilter is not null
            && !LibraryViewCatalog.IsClassicalCategory(selectedView.CategoryName);
    }

    // Selects the views whose rows need an outer heading above each group.
    public static bool ShouldGroupByCategory(LibraryViewOption selectedView)
    {
        return selectedView.Name is "performed by" or "conductor" or "orchestra" or "instrument"
            || selectedView.Name.StartsWith("composer", StringComparison.OrdinalIgnoreCase);
    }

    // Selects views that need an inner group inside the primary heading.
    public static bool ShouldGroupBySubcategory(LibraryViewOption selectedView)
    {
        return selectedView.Name is "performed by" or "conductor" or "instrument" or "orchestra"
            || selectedView.Name == "composer - disc title";
    }

    // Recognizes index views whose rows are grouped under numeric disc headings.
    public static bool IsCategorizedIndexView(LibraryViewOption selectedView)
    {
        return selectedView.Name == "index"
            && (selectedView.CategoryName == "Music" || LibraryViewCatalog.IsClassicalCategory(selectedView.CategoryName));
    }

    // Keeps the visual indentation aligned with the view's group hierarchy.
    public static bool ShouldIndentRows(LibraryViewOption selectedView)
    {
        return IsCategorizedIndexView(selectedView) || ShouldGroupByCategory(selectedView);
    }

    // Returns the visible catalog columns in the order each view expects to display them.
    public static string[] GetColumnOrder(LibraryViewOption selectedView)
    {
        if (IsModernView(selectedView))
        {
            return selectedView.Name == "performed by"
                ? new[] { TitleColumnName, DiscIndexColumnName }
                : new[] { DiscIndexColumnName, PerformedByColumnName, TitleColumnName };
        }

        if (selectedView.CategoryName == "Music")
        {
            return selectedView.Name switch
            {
                "performed by" => new[]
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
                    PerformedByColumnName,
                    OrchestraColumnName,
                    GenreColumnName,
                    DiscIndexColumnName
                },
                "orchestra" => new[]
                {
                    TitleColumnName,
                    OpusColumnName,
                    ConductorColumnName,
                    PerformedByColumnName,
                    GenreColumnName,
                    DiscIndexColumnName
                },
                _ => new[]
                {
                    TitleColumnName,
                    OpusColumnName,
                    ConductorColumnName,
                    OrchestraColumnName,
                    PerformedByColumnName,
                    GenreColumnName
                }
            };
        }

        if (LibraryViewCatalog.IsClassicalCategory(selectedView.CategoryName))
        {
            return selectedView.Name switch
            {
                "performed by" => new[]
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
                    PerformedByColumnName
                },
                "conductor" => new[]
                {
                    OpusColumnName,
                    TitleColumnName,
                    OrchestraColumnName,
                    PerformedByColumnName
                },
                "instrument" => new[]
                {
                    OpusColumnName,
                    TitleColumnName,
                    ConductorColumnName,
                    OrchestraColumnName,
                    PerformedByColumnName
                },
                "orchestra" => new[]
                {
                    OpusColumnName,
                    TitleColumnName,
                    ConductorColumnName,
                    PerformedByColumnName
                },
                _ => new[]
                {
                    TitleColumnName,
                    OpusColumnName,
                    ConductorColumnName,
                    OrchestraColumnName,
                    PerformedByColumnName
                }
            };
        }

        return DefaultColumnOrder;
    }

    // Provides the initial column size appropriate to the named field and surrounding layout.
    public static DataGridLength GetDefaultColumnWidth(string columnName, string[] currentColumnOrder)
    {
        return columnName switch
        {
            DiscIndexColumnName => new DataGridLength(72),
            TitleColumnName => new DataGridLength(300),
            OpusColumnName => new DataGridLength(86),
            ConductorColumnName => new DataGridLength(150),
            OrchestraColumnName => new DataGridLength(210),
            PerformedByColumnName => new DataGridLength(260),
            GenreColumnName => new DataGridLength(110),
            _ => DataGridLength.Auto
        };
    }
}
