using MusicLibrary.Application.Models;

namespace MusicLibrary.Presentation.Services;

public sealed record LibraryRowsLoadUpdate(
    LibraryRowsLoadUpdateKind Kind,
    IReadOnlyCollection<LibraryViewRow> Rows,
    string? Message)
{
    public static LibraryRowsLoadUpdate ClearRows()
    {
        return new LibraryRowsLoadUpdate(LibraryRowsLoadUpdateKind.ClearRows, Array.Empty<LibraryViewRow>(), null);
    }

    public static LibraryRowsLoadUpdate ReplaceRows(IEnumerable<LibraryViewRow> rows)
    {
        return new LibraryRowsLoadUpdate(LibraryRowsLoadUpdateKind.ReplaceRows, rows.ToArray(), null);
    }

    public static LibraryRowsLoadUpdate AddRows(IEnumerable<LibraryViewRow> rows)
    {
        return new LibraryRowsLoadUpdate(LibraryRowsLoadUpdateKind.AddRows, rows.ToArray(), null);
    }

    public static LibraryRowsLoadUpdate Status(string message)
    {
        return new LibraryRowsLoadUpdate(LibraryRowsLoadUpdateKind.Status, Array.Empty<LibraryViewRow>(), message);
    }
}
