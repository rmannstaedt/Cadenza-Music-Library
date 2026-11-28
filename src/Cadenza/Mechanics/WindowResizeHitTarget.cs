using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Cadenza;

// Adds resize-edge hit testing for standard windows that retain native Windows chrome.
/// <summary>
/// Extends the native resize hit target slightly into ordinary WPF windows while
/// preserving their standard Windows frame, caption, and caption buttons.
/// </summary>
internal sealed class WindowResizeHitTarget
{
    private const int WindowNonClientHitTestMessage = 0x0084;
    private const int HitTestLeft = 10;
    private const int HitTestRight = 11;
    private const int HitTestTop = 12;
    private const int HitTestTopLeft = 13;
    private const int HitTestTopRight = 14;
    private const int HitTestBottom = 15;
    private const int HitTestBottomLeft = 16;
    private const int HitTestBottomRight = 17;
    private const double ResizeBorderThickness = 8;

    private readonly Window window;
    private HwndSource? source;

    private WindowResizeHitTarget(Window window)
    {
        this.window = window;
        window.SourceInitialized += OnSourceInitialized;
        window.Closed += OnClosed;
    }

    // Registers resize handling for the supplied window and ties it to the window's source lifetime.
    public static void Attach(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        _ = new WindowResizeHitTarget(window);
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var handle = new WindowInteropHelper(window).Handle;
        source = HwndSource.FromHwnd(handle);
        source?.AddHook(OnWindowMessage);
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        source?.RemoveHook(OnWindowMessage);
        source = null;
        window.SourceInitialized -= OnSourceInitialized;
        window.Closed -= OnClosed;
    }

    private nint OnWindowMessage(
        nint windowHandle,
        int message,
        nint wordParameter,
        nint longParameter,
        ref bool handled)
    {
        if (message != WindowNonClientHitTestMessage
            || window.WindowState != WindowState.Normal
            || window.ResizeMode is not (ResizeMode.CanResize or ResizeMode.CanResizeWithGrip)
            || !GetWindowRect(windowHandle, out var windowRect))
        {
            return 0;
        }

        var packedPoint = longParameter.ToInt64();
        var pointerX = unchecked((short)(packedPoint & 0xffff));
        var pointerY = unchecked((short)((packedPoint >> 16) & 0xffff));
        var dpi = VisualTreeHelper.GetDpi(window);
        var horizontalBorder = Math.Max(1, (int)Math.Ceiling(ResizeBorderThickness * dpi.DpiScaleX));
        var verticalBorder = Math.Max(1, (int)Math.Ceiling(ResizeBorderThickness * dpi.DpiScaleY));
        var hitTest = ResolveHitTest(
            windowRect.Left,
            windowRect.Top,
            windowRect.Right,
            windowRect.Bottom,
            pointerX,
            pointerY,
            horizontalBorder,
            verticalBorder);

        if (hitTest == 0)
        {
            return 0;
        }

        handled = true;
        return hitTest;
    }

    internal static int ResolveHitTest(
        int windowLeft,
        int windowTop,
        int windowRight,
        int windowBottom,
        int pointerX,
        int pointerY,
        int horizontalBorder,
        int verticalBorder)
    {
        if (pointerX < windowLeft
            || pointerX >= windowRight
            || pointerY < windowTop
            || pointerY >= windowBottom)
        {
            return 0;
        }

        var isLeft = pointerX < windowLeft + horizontalBorder;
        var isRight = pointerX >= windowRight - horizontalBorder;
        var isTop = pointerY < windowTop + verticalBorder;
        var isBottom = pointerY >= windowBottom - verticalBorder;

        return (isLeft, isRight, isTop, isBottom) switch
        {
            (true, _, true, _) => HitTestTopLeft,
            (_, true, true, _) => HitTestTopRight,
            (true, _, _, true) => HitTestBottomLeft,
            (_, true, _, true) => HitTestBottomRight,
            (true, _, _, _) => HitTestLeft,
            (_, true, _, _) => HitTestRight,
            (_, _, true, _) => HitTestTop,
            (_, _, _, true) => HitTestBottom,
            _ => 0
        };
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint windowHandle, out NativeRect windowRect);

    // Matches the Win32 rectangle layout used when computing resize edges.
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }
}
