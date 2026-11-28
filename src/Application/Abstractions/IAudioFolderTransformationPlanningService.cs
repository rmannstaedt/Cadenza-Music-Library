using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

// Ties selected SQL observations to current inspection evidence before the user reviews a rename.
public interface IAudioFolderTransformationPlanningService
{
    // Builds a preview for the selected folders and the requested naming convention.
    Task<AudioFolderTransformationPlan> CreatePlanAsync(
        AudioLocationSnapshotState state,
        IReadOnlyCollection<AudioFolderTransformationSelection> selections,
        AudioFolderTransformationTarget target,
        CancellationToken cancellationToken = default);
}
