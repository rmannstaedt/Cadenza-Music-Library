using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

// Supplies committed audio source bindings and checks them against a started folder journal during recovery.
public interface IAudioStorageRootSynchronizer
{
    // Returns persisted bindings and enabled state for storage verification and recovery.
    Task<IReadOnlyList<AudioStorageBinding>> ReadCommittedBindingsAsync(CancellationToken cancellationToken = default);

    // During recovery, only restore configured bindings that match every started journal entry for that root.
    Task RestoreJournalBindingsAsync(
        IReadOnlyCollection<AudioStorageRoot> configuredRoots,
        IReadOnlyCollection<AudioFolderOperationJournal> operations,
        CancellationToken cancellationToken = default);
}
