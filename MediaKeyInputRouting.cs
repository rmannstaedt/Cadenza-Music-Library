using System.Windows.Input;

namespace MusicLibrary;

internal static class MediaKeyInputRouting
{
    internal const int AppCommandWindowMessage = 0x0319;
    internal const int MediaPlayPauseAppCommand = 14;
    private const int AppCommandMask = 0x0FFF;

    public static bool IsStandardMediaPlayPause(
        Key key,
        ModifierKeys modifiers,
        bool useAlternateHandling)
    {
        return !useAlternateHandling
            && modifiers == ModifierKeys.None
            && key == Key.MediaPlayPause;
    }

    public static bool IsAlternateMediaPlayPause(
        int message,
        IntPtr lParam,
        bool useAlternateHandling)
    {
        return useAlternateHandling
            && message == AppCommandWindowMessage
            && DecodeAppCommand(lParam) == MediaPlayPauseAppCommand;
    }

    internal static int DecodeAppCommand(IntPtr lParam)
    {
        return (int)((lParam.ToInt64() >> 16) & AppCommandMask);
    }
}
