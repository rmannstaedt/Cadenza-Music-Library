using System.Windows;

namespace Cadenza.Presentation.Services;

// Captures normal and editor window placement and fits restored bounds to an available desktop.
public static class WindowBoundsPlacement
{
    public const double MinimumWidth = 1060;
    public const double MinimumHeight = 640;
    public const double EditorMinimumWidth = 980;
    public const double EditorMinimumHeight = 520;

    // Clamps valid dialog dimensions to the owner's work area on the current monitor.
    public static StoredWindowSize? FitSizeToWorkArea(
        StoredWindowSize? saved, Size workArea, double minimumWidth, double minimumHeight)
    {
        if (saved is null || !double.IsFinite(saved.Width) || !double.IsFinite(saved.Height)
            || saved.Width < minimumWidth || saved.Height < minimumHeight
            || !double.IsFinite(workArea.Width) || !double.IsFinite(workArea.Height)
            || workArea.Width <= 0 || workArea.Height <= 0)
        {
            return null;
        }

        return new StoredWindowSize(Math.Min(saved.Width, workArea.Width), Math.Min(saved.Height, workArea.Height));
    }

    // Stores the main window's normal restore geometry together with its maximized state.
    public static StoredUiState CaptureWindowBounds(
        StoredUiState? existingState,
        Rect restoreBounds,
        bool isMaximized)
    {
        var state = existingState ?? new StoredUiState();
        state.WindowBounds = new StoredWindowBounds(
            restoreBounds.Left,
            restoreBounds.Top,
            restoreBounds.Width,
            restoreBounds.Height,
            isMaximized);

        return state;
    }

    // Stores the detached editor's geometry independently from the main window.
    public static StoredUiState CaptureEditorWindowBounds(
        StoredUiState? existingState,
        Rect restoreBounds,
        bool isMaximized)
    {
        var state = existingState ?? new StoredUiState();
        state.EditorWindowBounds = new StoredWindowBounds(
            restoreBounds.Left,
            restoreBounds.Top,
            restoreBounds.Width,
            restoreBounds.Height,
            isMaximized);

        return state;
    }

    // Validates and clamps saved bounds so windows can reopen visibly after the display layout changes.
    public static StoredWindowBounds? FitToVirtualScreen(
        StoredWindowBounds? bounds,
        Rect virtualScreen,
        double minimumWidth = MinimumWidth,
        double minimumHeight = MinimumHeight)
    {
        if (bounds is null
            || bounds.Width < minimumWidth
            || bounds.Height < minimumHeight
            || virtualScreen.Width <= 0
            || virtualScreen.Height <= 0)
        {
            return null;
        }

        var width = Math.Min(bounds.Width, virtualScreen.Width);
        var height = Math.Min(bounds.Height, virtualScreen.Height);
        var left = Clamp(bounds.Left, virtualScreen.Left, virtualScreen.Right - width);
        var top = Clamp(bounds.Top, virtualScreen.Top, virtualScreen.Bottom - height);

        return new StoredWindowBounds(left, top, width, height, bounds.IsMaximized);
    }

    private static double Clamp(double value, double minimum, double maximum)
    {
        if (maximum < minimum)
        {
            return minimum;
        }

        return Math.Min(Math.Max(value, minimum), maximum);
    }
}
