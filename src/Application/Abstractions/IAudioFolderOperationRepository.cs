using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

public interface IAudioFolderOperationRepository
{
    Task CreateAsync(
        AudioFolderOperationJournal operation,
        CancellationToken cancellationToken = default);

    Task<AudioFolderOperationJournal?> LoadAsync(
        Guid operationId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<AudioFolderOperationJournal>> LoadIncompleteAsync(
        CancellationToken cancellationToken = default);

    Task<bool> HasIncompleteAsync(CancellationToken cancellationToken = default);

    Task SetOperationStateAsync(
        Guid operationId,
        AudioFolderOperationState state,
        DateTime changedAtUtc,
        string? error = null,
        CancellationToken cancellationToken = default);

    Task SetEntryStateAsync(
        Guid operationId,
        string entryId,
        AudioFolderOperationEntryState state,
        DateTime changedAtUtc,
        string? error = null,
        CancellationToken cancellationToken = default);

    Task CompleteEntryAndReconcileAsync(
        Guid operationId,
        string entryId,
        DateTime verifiedAtUtc,
        bool recovered,
        CancellationToken cancellationToken = default);
}

// Reports a mismatch between durable journal evidence and the current SQL location state.
public sealed class AudioFolderReconciliationConflictException(string message) : InvalidOperationException(message)
{
}
