using System.Windows;

namespace Cadenza;

// Shares the typed-jump buffer interval derived from the Windows keyboard repeat delay.
internal static class TypedJumpTiming
{
    public static TimeSpan BufferInterval =>
        TimeSpan.FromMilliseconds(Math.Max(500, (SystemParameters.KeyboardDelay + 1) * 250));
}
