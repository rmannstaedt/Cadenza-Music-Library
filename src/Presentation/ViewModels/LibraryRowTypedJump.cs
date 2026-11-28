using Cadenza.Application.Models;

namespace Cadenza.Presentation.ViewModels;

// Implements prefix-based browsing over the current catalog rows independently of WPF key handling.
public static class LibraryRowTypedJump
{
    // Finds the first matching row using the group heading or first visible flat column.
    public static LibraryViewRow? FindFirstMatch(
        IEnumerable<LibraryViewRow> rows,
        string prefix,
        bool useCategory,
        string? flatColumnName)
    {
        return rows
            .FirstOrDefault(row => StartsWith(GetJumpText(row, useCategory, flatColumnName), prefix));
    }

    private static string GetJumpText(LibraryViewRow row, bool useCategory, string? flatColumnName)
    {
        if (useCategory)
        {
            return row.Category;
        }

        return flatColumnName switch
        {
            LibraryGridLayout.DiscIndexColumnName => row.DiscIndex.ToString(),
            LibraryGridLayout.TitleColumnName => row.Title,
            LibraryGridLayout.OpusColumnName => row.Opus ?? string.Empty,
            LibraryGridLayout.ConductorColumnName => row.Conductor ?? string.Empty,
            LibraryGridLayout.OrchestraColumnName => row.Orchestra ?? string.Empty,
            LibraryGridLayout.PerformedByColumnName => row.PerformedBy ?? string.Empty,
            LibraryGridLayout.GenreColumnName => row.Genre,
            _ => string.Empty
        };
    }

    private static bool StartsWith(string value, string prefix)
    {
        return value.StartsWith(prefix, StringComparison.CurrentCultureIgnoreCase);
    }
}
