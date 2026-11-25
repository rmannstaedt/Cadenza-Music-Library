using Cadenza.Application.Models;

namespace Cadenza.Presentation.Services;

// Carries a row or status update from the loader to the browser with optional saved-order evidence.
public sealed record LibraryRowsLoadUpdate(
    LibraryRowsLoadUpdateKind Kind,
    IReadOnlyCollection<LibraryViewRow> Rows,
    string? Message,
    byte[]? MusicIndexOrderVersion = null)
{
    public static LibraryRowsLoadUpdate ClearRows()
    {
        return new LibraryRowsLoadUpdate(LibraryRowsLoadUpdateKind.ClearRows, Array.Empty<LibraryViewRow>(), null);
    }

    // Publishes a complete row snapshot while retaining the verified order version used for default grouping.
    public static LibraryRowsLoadUpdate ReplaceRows(IEnumerable<LibraryViewRow> rows, byte[]? musicIndexOrderVersion = null)
    {
        return new LibraryRowsLoadUpdate(LibraryRowsLoadUpdateKind.ReplaceRows, rows.ToArray(), null, musicIndexOrderVersion);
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
