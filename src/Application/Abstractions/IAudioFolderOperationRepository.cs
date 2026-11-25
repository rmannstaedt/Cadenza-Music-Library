using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

// Persists rename progress so recovery can determine which moves and SQL path updates still need attention.
public interface IAudioFolderOperationRepository
{
    // Records the operation and intended entries before any filesystem move can start.
    Task CreateAsync(
        AudioFolderOperationJournal operation,
        CancellationToken cancellationToken = default);

    // Retrieves a specific operation and its entries for verification, recovery, or reverse planning.
    Task<AudioFolderOperationJournal?> LoadAsync(
        Guid operationId,
        CancellationToken cancellationToken = default);

    // Returns unfinished operations that startup recovery may need to inspect.
    Task<IReadOnlyCollection<AudioFolderOperationJournal>> LoadIncompleteAsync(
        CancellationToken cancellationToken = default);

    // Checks the journal guard before another operation can change filepath state.
    Task<bool> HasIncompleteAsync(CancellationToken cancellationToken = default);

    // Persists the overall outcome and diagnostic evidence for the operation.
    Task SetOperationStateAsync(
        Guid operationId,
        AudioFolderOperationState state,
        DateTime changedAtUtc,
        string? error = null,
        CancellationToken cancellationToken = default);

    // Records an entry transition so recovery knows the last durable step in its rename.
    Task SetEntryStateAsync(
        Guid operationId,
        string entryId,
        AudioFolderOperationEntryState state,
        DateTime changedAtUtc,
        string? error = null,
        CancellationToken cancellationToken = default);

    // Marks the verified entry complete in the same commit that reconciles its retained filepath evidence.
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
