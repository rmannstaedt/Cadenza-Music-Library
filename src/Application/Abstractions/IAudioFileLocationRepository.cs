using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

/// <summary>
/// Persists catalog-adjacent audio location observations without adding them to
/// the Disc or Track domain object graph.
/// </summary>
public interface IAudioFileLocationRepository
{
    Task<AudioLocationSnapshotState> LoadSnapshotAsync(
        CancellationToken cancellationToken = default);

    Task ReconcileScanAsync(
        AudioLocationScanRequest request,
        AudioLocationScanResult result,
        string observedRootPath,
        CancellationToken cancellationToken = default);

    Task<AudioLocationForgetResult> ForgetLocationsAsync(
        IReadOnlyCollection<AudioLocationForgetTarget> targets,
        CancellationToken cancellationToken = default);
}
