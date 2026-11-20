using Cadenza.Application.Models;

namespace Cadenza.Application.Abstractions;

public interface IAudioLocationSnapshotPublisher
{
    event EventHandler<AudioLocationPublicationWarningEventArgs>? PublicationWarning;

    Task<AudioLocationPublicationResult> PublishAsync(
        CancellationToken cancellationToken = default);
}
