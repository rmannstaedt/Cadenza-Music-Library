using Cadenza.Application.Models;

namespace Cadenza;

// Carries the anchor and selected row for a viewport that should show as much of one disc as possible.
internal sealed record LibraryDiscViewportWindow(
    LibraryViewRow AnchorRow,
    LibraryViewRow TargetRow,
    int StartIndex,
    int VisibleItemCapacity);

// Chooses the visible catalog interval for following the current editor disc.
internal static class LibraryDiscViewportWindowSelector
{
    // Chooses the window with the most rows from the saved disc and prefers the later start on a tie.
    public static LibraryDiscViewportWindow? Select(
        IReadOnlyList<LibraryViewRow> displayedRows,
        LibraryViewRow targetRow,
        int visibleItemCapacity)
    {
        ArgumentNullException.ThrowIfNull(displayedRows);
        ArgumentNullException.ThrowIfNull(targetRow);

        var targetIndex = FindRowIndex(displayedRows, targetRow);
        if (targetIndex < 0)
        {
            return null;
        }

        var capacity = Math.Clamp(visibleItemCapacity, 1, displayedRows.Count);
        var earliestStart = Math.Max(0, targetIndex - capacity + 1);
        var latestStart = Math.Min(targetIndex, displayedRows.Count - capacity);
        var bestStart = earliestStart;
        var bestDiscRowCount = -1;

        for (var start = earliestStart; start <= latestStart; start++)
        {
            var discRowCount = 0;

            for (var index = start; index < start + capacity; index++)
            {
                if (displayedRows[index].DiscId == targetRow.DiscId)
                {
                    discRowCount++;
                }
            }

            if (discRowCount >= bestDiscRowCount)
            {
                bestDiscRowCount = discRowCount;
                bestStart = start;
            }
        }

        return new LibraryDiscViewportWindow(
            displayedRows[bestStart],
            displayedRows[targetIndex],
            bestStart,
            capacity);
    }

    private static int FindRowIndex(
        IReadOnlyList<LibraryViewRow> displayedRows,
        LibraryViewRow targetRow)
    {
        for (var index = 0; index < displayedRows.Count; index++)
        {
            var candidate = displayedRows[index];
            if (candidate.DiscId == targetRow.DiscId
                && candidate.TrackId == targetRow.TrackId)
            {
                return index;
            }
        }

        return -1;
    }
}
