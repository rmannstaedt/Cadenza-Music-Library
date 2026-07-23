using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Application.Abstractions;

public interface IAudioLocationScanService
{
    Task<AudioLocationScanResult> ScanAsync(
        AudioLocationScanRequest request,
        CancellationToken cancellationToken = default,
        IProgress<AudioLocationScanProgress>? progress = null,
        AudioLocationSnapshotRefreshMode snapshotRefreshMode =
            AudioLocationSnapshotRefreshMode.AfterScan);
}
