using Cadenza.Application.Abstractions;
using Cadenza.Application.Models;

namespace Cadenza.Application.Services;

// Turns a post-commit snapshot refresh failure into an independent warning for the caller and UI.
public sealed class AudioLocationSnapshotPublisher : IAudioLocationSnapshotPublisher
{
    private const string WarningPrefix = "The file-location display could not be refreshed.";

    private readonly IAudioLocationSnapshot snapshot;

    public AudioLocationSnapshotPublisher(IAudioLocationSnapshot snapshot)
    {
        this.snapshot = snapshot;
    }

    public event EventHandler<AudioLocationPublicationWarningEventArgs>? PublicationWarning;

    // Reports refresh success or publishes a warning while preserving the operation's durable outcome.
    public async Task<AudioLocationPublicationResult> PublishAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            await snapshot.RefreshAsync(cancellationToken);
            return AudioLocationPublicationResult.Success;
        }
        catch (Exception exception)
        {
            var message = $"{WarningPrefix} {exception.Message}";
            NotifyPublicationWarning(message);
            return AudioLocationPublicationResult.Warning(message);
        }
    }

    // Notifies listeners independently so one alert subscriber cannot hide a warning from the others.
    private void NotifyPublicationWarning(string message)
    {
        var handlers = PublicationWarning;

        if (handlers is null)
        {
            return;
        }

        var eventArgs = new AudioLocationPublicationWarningEventArgs(message);

        foreach (EventHandler<AudioLocationPublicationWarningEventArgs> handler in handlers.GetInvocationList())
        {
            try
            {
                handler(this, eventArgs);
            }
            catch (Exception)
            {
                // Warning observers must not turn an already-saved catalog operation into a failure
                // or prevent other observers from receiving the warning.
            }
        }
    }
}
