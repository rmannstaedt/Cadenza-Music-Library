using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

// Defines the journaled rename lifecycle used by the preview, execution, and startup recovery flows.
public interface IAudioFolderTransformationExecutionService
{
    // Executes the approved entries from the preview under the location operation guard.
    Task<AudioFolderTransformationExecutionResult> ExecuteAsync(
        AudioFolderTransformationPlan plan,
        IReadOnlyCollection<string> approvedEntryIds,
        CancellationToken cancellationToken = default);

    // Builds a fresh preview for reversing a recorded rename using current filesystem evidence.
    Task<AudioFolderTransformationPlan> CreateReversePlanAsync(
        Guid operationId,
        CancellationToken cancellationToken = default);

    // Examines interrupted operations and reconciles outcomes that current evidence can verify.
    Task<IReadOnlyCollection<AudioFolderTransformationExecutionResult>> RecoverIncompleteAsync(
        CancellationToken cancellationToken = default);

    // Reports unresolved recovery items while leaving the operation state available for later recovery.
    Task<IReadOnlyCollection<AudioFolderRecoveryIssue>> ReadRecoveryIssuesAsync(
        CancellationToken cancellationToken = default);
}
