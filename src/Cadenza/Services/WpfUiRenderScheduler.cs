using System.Windows;
using System.Windows.Threading;
using Cadenza.Presentation.Services;

namespace Cadenza;

// Implements the Presentation scheduling boundary with WPF dispatcher priorities.
public sealed class WpfUiRenderScheduler : IUiRenderScheduler
{
    // Lets the dispatcher render pending visible state before the calling view model continues.
    public Task YieldForRenderAsync()
    {
        return YieldAsync(DispatcherPriority.Render, fallbackToTaskYield: true);
    }

    // Defers heavier row publication behind dispatcher work of higher priority.
    public Task YieldForBackgroundAsync()
    {
        return YieldAsync(DispatcherPriority.Background, fallbackToTaskYield: false);
    }

    private static async Task YieldAsync(DispatcherPriority priority, bool fallbackToTaskYield)
    {
        var dispatcher = global::System.Windows.Application.Current?.Dispatcher;

        if (dispatcher is null || dispatcher.HasShutdownStarted)
        {
            if (fallbackToTaskYield)
            {
                await Task.Yield();
            }

            return;
        }

        await dispatcher.InvokeAsync(static () => { }, priority);
    }
}
