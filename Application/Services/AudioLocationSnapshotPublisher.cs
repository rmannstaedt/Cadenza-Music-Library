using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Models;

namespace MusicLibrary.Application.Services;

public sealed class AudioLocationSnapshotPublisher : IAudioLocationSnapshotPublisher
{
    private const string WarningPrefix =
        "The catalog change was saved, but the file-location display could not be refreshed.";

    private readonly IAudioLocationSnapshot snapshot;

    public AudioLocationSnapshotPublisher(IAudioLocationSnapshot snapshot)
    {
        this.snapshot = snapshot;
    }

    public event EventHandler<AudioLocationPublicationWarningEventArgs>? PublicationWarning;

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
            PublicationWarning?.Invoke(this, new AudioLocationPublicationWarningEventArgs(message));
            return AudioLocationPublicationResult.Warning(message);
        }
    }
}
