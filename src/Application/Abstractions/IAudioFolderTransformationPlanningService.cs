using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

public interface IAudioFolderTransformationPlanningService
{
    Task<AudioFolderTransformationPlan> CreatePlanAsync(
        AudioLocationSnapshotState state,
        IReadOnlyCollection<AudioFolderTransformationSelection> selections,
        AudioFolderTransformationTarget target,
        CancellationToken cancellationToken = default);
}
