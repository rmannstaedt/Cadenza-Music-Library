namespace Cadenza.Presentation.Services;

// Distinguishes a completed current row request from work overtaken by newer navigation or input.
public enum LibraryRowsLoadResult
{
    Completed,
    Superseded
}
