using System.Windows;
using System.Windows.Threading;
using MusicLibrary.Presentation.Services;

namespace MusicLibrary;

public sealed class WpfUiRenderScheduler : IUiRenderScheduler
{
    public Task YieldForRenderAsync()
    {
        return YieldAsync(DispatcherPriority.Render, fallbackToTaskYield: true);
    }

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
