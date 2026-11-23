using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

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

    Task<IReadOnlyCollection<AudioFolderRecoveryIssue>> ReadRecoveryIssuesAsync(
        CancellationToken cancellationToken = default);
}
