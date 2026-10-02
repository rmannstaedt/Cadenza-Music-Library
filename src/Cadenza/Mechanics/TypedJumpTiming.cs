using System.Windows;

namespace Cadenza;

internal static class TypedJumpTiming
{
    public static TimeSpan BufferInterval =>
        TimeSpan.FromMilliseconds(Math.Max(500, (SystemParameters.KeyboardDelay + 1) * 250));
}
