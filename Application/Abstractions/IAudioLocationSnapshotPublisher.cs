using MusicLibrary.Application.Models;

namespace MusicLibrary.Application.Abstractions;

public interface IAudioLocationSnapshotPublisher
{
    event EventHandler<AudioLocationPublicationWarningEventArgs>? PublicationWarning;

    Task<AudioLocationPublicationResult> PublishAsync(
        CancellationToken cancellationToken = default);
}
