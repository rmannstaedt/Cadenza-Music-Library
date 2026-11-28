namespace Cadenza.Presentation.Services;

// Lets view models schedule around input and painting without depending on WPF dispatcher priorities.
public interface IUiRenderScheduler
{
    // Allows already-queued rendering work to proceed before the view model continues.
    Task YieldForRenderAsync();

    // Allows higher-priority UI work to proceed before a deferred update.
    Task YieldForBackgroundAsync();
}
