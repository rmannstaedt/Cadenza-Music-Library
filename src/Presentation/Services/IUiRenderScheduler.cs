namespace Cadenza.Presentation.Services;

public interface IUiRenderScheduler
{
    Task YieldForRenderAsync();

    Task YieldForBackgroundAsync();
}
