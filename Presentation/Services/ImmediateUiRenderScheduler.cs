namespace MusicLibrary.Presentation.Services;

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
