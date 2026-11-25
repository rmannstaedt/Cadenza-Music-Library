using Cadenza.Application.Models;

namespace Cadenza.Application.Abstractions;

// Keeps snapshot publication separate from the mutation that has already committed.
public interface IAudioLocationSnapshotPublisher
{
    event EventHandler<AudioLocationPublicationWarningEventArgs>? PublicationWarning;

    // Refreshes the session snapshot and returns the publication outcome independently of the database write.
    Task<AudioLocationPublicationResult> PublishAsync(
        CancellationToken cancellationToken = default);
}
