namespace Cadenza.Presentation.Services;

// Supplies completed scheduling tasks for callers that have no dispatcher work to yield to.
public sealed class ImmediateUiRenderScheduler : IUiRenderScheduler
{
    public static ImmediateUiRenderScheduler Instance { get; } = new();

    private ImmediateUiRenderScheduler()
    {
    }

    public Task YieldForRenderAsync()
    {
        return Task.CompletedTask;
    }

    public Task YieldForBackgroundAsync()
    {
        return Task.CompletedTask;
    }
}
