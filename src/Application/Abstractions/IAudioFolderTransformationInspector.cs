using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

// Supplies real filesystem evidence to the pure rename planner and the execution verifier.
public interface IAudioFolderTransformationInspector
{
    // Inspects the planned folders and their relevant inventories as a batch.
    Task<IReadOnlyCollection<AudioFolderTransformationInspection>> InspectAsync(
        IReadOnlyCollection<AudioFolderTransformationInspectionRequest> requests,
        CancellationToken cancellationToken = default);
}
