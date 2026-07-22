using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Application.Abstractions;

public interface IAudioFolderTransformationExecutionService
{
    Task<AudioFolderTransformationExecutionResult> ExecuteAsync(
        AudioFolderTransformationPlan plan,
        IReadOnlyCollection<string> approvedEntryIds,
        CancellationToken cancellationToken = default);

    Task<AudioFolderTransformationPlan> CreateReversePlanAsync(
        Guid operationId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<AudioFolderTransformationExecutionResult>> RecoverIncompleteAsync(
        CancellationToken cancellationToken = default);
}
