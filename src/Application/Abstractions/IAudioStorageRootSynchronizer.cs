using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

public interface IAudioStorageRootSynchronizer
{
    Task<IReadOnlyList<AudioStorageBinding>> ReadCommittedBindingsAsync(CancellationToken cancellationToken = default);

    Task SynchronizeAsync(
        IReadOnlyCollection<AudioStorageRoot> configuredRoots,
        CancellationToken cancellationToken = default);

    // During recovery, only restore configured bindings that match every started journal entry for that root.
    Task RestoreJournalBindingsAsync(
        IReadOnlyCollection<AudioStorageRoot> configuredRoots,
        IReadOnlyCollection<AudioFolderOperationJournal> operations,
        CancellationToken cancellationToken = default);
}
