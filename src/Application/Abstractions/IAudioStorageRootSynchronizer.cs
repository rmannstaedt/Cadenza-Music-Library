using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

// Reconciles configured genre roots with stable SQL identities and reads back the effective bindings.
public interface IAudioStorageRootSynchronizer
{
    // Returns persisted bindings and enabled state for storage verification and recovery.
    Task<IReadOnlyList<AudioStorageBinding>> ReadCommittedBindingsAsync(CancellationToken cancellationToken = default);

    // Applies configured root changes while retaining historical observations associated with each stable key.
    Task SynchronizeAsync(
        IReadOnlyCollection<AudioStorageRoot> configuredRoots,
        CancellationToken cancellationToken = default);

    // During recovery, only restore configured bindings that match every started journal entry for that root.
    Task RestoreJournalBindingsAsync(
        IReadOnlyCollection<AudioStorageRoot> configuredRoots,
        IReadOnlyCollection<AudioFolderOperationJournal> operations,
        CancellationToken cancellationToken = default);
}
