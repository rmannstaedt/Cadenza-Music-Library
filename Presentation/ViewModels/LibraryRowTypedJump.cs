using MusicLibrary.Application.Models;

namespace MusicLibrary.Presentation.ViewModels;

public static class LibraryRowTypedJump
{
    public static LibraryViewRow? FindNextMatch(
        IEnumerable<LibraryViewRow> rows,
        LibraryViewRow? selectedRow,
        string prefix,
        bool useCategory,
        string? flatColumnName)
    {
        var rowArray = rows.ToArray();
        var startIndex = selectedRow is null
            ? 0
            : Array.FindIndex(rowArray, row => HasSameRowIdentity(row, selectedRow)) + 1;

        if (startIndex < 0)
        {
            startIndex = 0;
        }

        return rowArray
            .Skip(startIndex)
            .FirstOrDefault(row => StartsWith(GetJumpText(row, useCategory, flatColumnName), prefix));
    }

    private static bool HasSameRowIdentity(LibraryViewRow left, LibraryViewRow right)
    {
        return left.DiscId == right.DiscId
            && left.TrackId == right.TrackId;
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
