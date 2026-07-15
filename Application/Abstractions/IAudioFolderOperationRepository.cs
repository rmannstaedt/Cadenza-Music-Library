using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Application.Abstractions;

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
