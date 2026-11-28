using System.Windows.Input;

namespace Cadenza;

// Recognizes the WPF and native representations of contextual media play and pause.
internal static class MediaKeyInputRouting
{
    internal const int AppCommandWindowMessage = 0x0319;
    internal const int MediaPlayPauseAppCommand = 14;
    private const int AppCommandMask = 0x0FFF;

    // Recognizes an unmodified WPF media key when standard routing is enabled.
    public static bool IsStandardMediaPlayPause(
        Key key,
        ModifierKeys modifiers,
        bool useAlternateHandling)
    {
        return !useAlternateHandling
            && modifiers == ModifierKeys.None
            && key == Key.MediaPlayPause;
    }

    // Recognizes the native application command used by both media-key configurations.
    public static bool IsNativeMediaPlayPause(
        int message,
        IntPtr lParam)
    {
        return message == AppCommandWindowMessage
            && DecodeAppCommand(lParam) == MediaPlayPauseAppCommand;
    }

    internal static int DecodeAppCommand(IntPtr lParam)
    {
        return (int)((lParam.ToInt64() >> 16) & AppCommandMask);
    }
}
