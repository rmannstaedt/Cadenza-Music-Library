namespace Cadenza.Presentation.Services;

// Identifies which update the browser should apply to its visible rows or status.
public enum LibraryRowsLoadUpdateKind
{
    ClearRows,
    ReplaceRows,
    AddRows,
    Status
}
