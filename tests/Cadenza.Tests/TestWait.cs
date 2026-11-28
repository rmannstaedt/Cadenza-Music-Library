using System.Diagnostics;

namespace Cadenza.Tests;

// Polls explicit test conditions with a deadline that can account for workstation speed.
internal static class TestWait
{
    private static readonly TimeSpan DefaultTimeout = Scale(TimeSpan.FromSeconds(10));
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(10);

    // Waits synchronously for an observable desktop or process condition before failing with context.
    public static void Until(
        Func<bool> condition,
        string failureMessage = "The expected state was not reached.",
        TimeSpan? timeout = null)
    {
        ArgumentNullException.ThrowIfNull(condition);

        var stopwatch = Stopwatch.StartNew();
        Exception? lastException = null;
        var effectiveTimeout = timeout ?? DefaultTimeout;

        while (stopwatch.Elapsed < effectiveTimeout)
        {
            try
            {
                if (condition())
                {
                    return;
                }
            }
            catch (Exception exception)
            {
                lastException = exception;
            }

            Thread.Sleep(PollInterval);
        }

        throw new TimeoutException(failureMessage, lastException);
    }

    // Waits asynchronously for a test condition while honoring the caller's cancellation token.
    public static async Task UntilAsync(
        Func<bool> condition,
        string failureMessage = "The expected state was not reached.",
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(condition);

        var stopwatch = Stopwatch.StartNew();
        var effectiveTimeout = timeout ?? DefaultTimeout;

        while (stopwatch.Elapsed < effectiveTimeout)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (condition())
            {
                return;
            }

            await Task.Delay(PollInterval, cancellationToken);
        }

        throw new TimeoutException(failureMessage);
    }

    private static TimeSpan Scale(TimeSpan timeout)
    {
        var configured = Environment.GetEnvironmentVariable("CADENZA_TEST_TIMEOUT_MULTIPLIER");
        return double.TryParse(
                configured,
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out var multiplier)
            && multiplier > 0
                ? TimeSpan.FromTicks((long)(timeout.Ticks * multiplier))
                : timeout;
    }
}
