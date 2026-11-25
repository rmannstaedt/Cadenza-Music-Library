using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

// Owns saved scan evidence that Folder Tree, the editor, and audio actions share through a snapshot.
/// <summary>
/// Persists catalog-adjacent audio location observations without adding them to
/// the Disc or Track domain object graph.
/// </summary>
public interface IAudioFileLocationRepository
{
    // Returns the last committed roots, observations, and repair evidence for a new session snapshot.
    Task<AudioLocationSnapshotState> LoadSnapshotAsync(
        CancellationToken cancellationToken = default);

    // Applies an observation within its requested scan scope and the root path that was actually inspected.
    Task ReconcileScanAsync(
        AudioLocationScanRequest request,
        AudioLocationScanResult result,
        string observedRootPath,
        CancellationToken cancellationToken = default);

    // Removes retained location evidence selected for maintenance so later scans can discover it afresh.
    Task<AudioLocationForgetResult> ForgetLocationsAsync(
        IReadOnlyCollection<AudioLocationForgetTarget> targets,
        CancellationToken cancellationToken = default);
}
