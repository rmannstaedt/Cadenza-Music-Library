using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Cadenza;

// Applies an optional palette brush to a native Windows caption.
public static class WindowCaption
{
    private const uint CaptionColorAttribute = 35;
    private const uint SystemDefaultColor = uint.MaxValue;

    public static readonly DependencyProperty BackgroundProperty = DependencyProperty.RegisterAttached(
        "Background", typeof(SolidColorBrush), typeof(WindowCaption), new PropertyMetadata(null, OnBackgroundChanged));

    public static SolidColorBrush? GetBackground(Window window) =>
        (SolidColorBrush?)window.GetValue(BackgroundProperty);

    public static void SetBackground(Window window, SolidColorBrush? brush) =>
        window.SetValue(BackgroundProperty, brush);

    private static void OnBackgroundChanged(DependencyObject target, DependencyPropertyChangedEventArgs e)
    {
        if (target is not Window window || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            return;
        }

        window.SourceInitialized -= OnSourceInitialized;
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == 0)
        {
            window.SourceInitialized += OnSourceInitialized;
            return;
        }

        TryApplyBackground(window, handle);
    }

    private static void OnSourceInitialized(object? sender, EventArgs e)
    {
        if (sender is Window window)
        {
            window.SourceInitialized -= OnSourceInitialized;
            TryApplyBackground(window, new WindowInteropHelper(window).Handle);
        }
    }

    internal static bool TryApplyBackground(Window window, nint handle)
    {
        var color = !SystemParameters.HighContrast && GetBackground(window) is { Color: var configured }
            ? (uint)(configured.R | (configured.G << 8) | (configured.B << 16))
            : SystemDefaultColor;

        return DwmSetWindowAttribute(handle, CaptionColorAttribute, in color, sizeof(uint)) >= 0;
    }

    [DllImport("dwmapi.dll", ExactSpelling = true)]
    private static extern int DwmSetWindowAttribute(nint handle, uint attribute, in uint value, uint size);
}
