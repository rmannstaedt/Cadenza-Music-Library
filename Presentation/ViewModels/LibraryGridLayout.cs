using System.Windows.Controls;

namespace MusicLibrary.Presentation.ViewModels;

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

    public static bool IsModernView(LibraryViewOption selectedView)
    {
        return selectedView.CategoryName != "Music"
            && selectedView.GenreFilter is not null
            && !LibraryViewCatalog.IsClassicalCategory(selectedView.CategoryName);
    }

    public static bool ShouldGroupByCategory(LibraryViewOption selectedView)
    {
        return selectedView.Name is "performed by" or "conductor" or "orchestra" or "instrument"
            || selectedView.Name.StartsWith("composer", StringComparison.OrdinalIgnoreCase);
    }

    public static bool ShouldGroupBySubcategory(LibraryViewOption selectedView)
    {
        return selectedView.Name is "performed by" or "conductor" or "instrument" or "orchestra"
            || selectedView.Name == "composer - disc title";
    }

    public static bool IsCategorizedIndexView(LibraryViewOption selectedView)
    {
        return selectedView.Name == "index"
            && (selectedView.CategoryName == "Music" || LibraryViewCatalog.IsClassicalCategory(selectedView.CategoryName));
    }

    public static bool ShouldIndentRows(LibraryViewOption selectedView)
    {
        return IsCategorizedIndexView(selectedView) || ShouldGroupByCategory(selectedView);
    }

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
