using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Application.Abstractions;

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
        CancellationToken cancellationToken = default);

    Task SetPreferredTrackLocationAsync(
        int trackId,
        string rootKey,
        string discRelativeFolderPath,
        string relativeFilePath,
        CancellationToken cancellationToken = default);
}
