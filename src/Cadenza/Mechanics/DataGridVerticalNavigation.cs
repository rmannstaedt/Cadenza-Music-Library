using System.Windows.Input;

namespace Cadenza;

// Identifies an explicit first- or last-row placement beyond ordinary relative navigation.
internal enum DataGridRowViewportBoundary
{
    None,
    Start,
    End
}

// Carries the calculated row target and any boundary alignment needed by both result grids.
internal readonly record struct DataGridVerticalNavigationRequest(
    int TargetIndex,
    DataGridRowViewportBoundary Boundary,
    bool ResetHorizontalOffset);

// Converts WPF navigation keys into the common row and viewport movement policy.
internal static class DataGridVerticalNavigation
{
    // Calculates supported targets from selection, visible origin, and page size while clamping at collection edges.
    public static bool TryResolve(
        Key key,
        ModifierKeys modifiers,
        int itemCount,
        int currentIndex,
        int missingSelectionOriginIndex,
        int pageSize,
        out DataGridVerticalNavigationRequest request)
    {
        request = default;
        if (itemCount <= 0)
        {
            return false;
        }

        var isControlBoundary = modifiers == ModifierKeys.Control
            && key is Key.Home or Key.End;
        if (modifiers != ModifierKeys.None && !isControlBoundary)
        {
            return false;
        }

        if (key is not (Key.Up or Key.Down or Key.PageUp or Key.PageDown or Key.Home or Key.End))
        {
            return false;
        }

        var originIndex = currentIndex >= 0
            ? currentIndex
            : Math.Clamp(missingSelectionOriginIndex, 0, itemCount - 1);
        var normalizedPageSize = Math.Max(1, pageSize);
        var targetIndex = Math.Clamp(key switch
        {
            Key.Up => originIndex - 1,
            Key.Down => originIndex + 1,
            Key.PageUp => originIndex - normalizedPageSize,
            Key.PageDown => originIndex + normalizedPageSize,
            Key.Home => 0,
            Key.End => itemCount - 1,
            _ => throw new InvalidOperationException("The navigation key was validated above.")
        }, 0, itemCount - 1);

        request = new DataGridVerticalNavigationRequest(
            targetIndex,
            ResolveBoundary(key, targetIndex, itemCount),
            isControlBoundary);
        return true;
    }

    private static DataGridRowViewportBoundary ResolveBoundary(
        Key key,
        int targetIndex,
        int itemCount)
    {
        if (key == Key.Home || targetIndex == 0)
        {
            return DataGridRowViewportBoundary.Start;
        }

        if (key == Key.End || targetIndex == itemCount - 1)
        {
            return DataGridRowViewportBoundary.End;
        }

        return DataGridRowViewportBoundary.None;
    }
}
