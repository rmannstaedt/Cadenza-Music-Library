using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

// Defines the orchestration for interactive scans, SQL reconciliation, and optional snapshot publication.
public interface IAudioLocationScanService
{
    // Refreshes the requested scan scope and lets a larger batch defer snapshot refresh until it finishes.
    Task<AudioLocationScanResult> ScanAsync(
        AudioLocationScanRequest request,
        CancellationToken cancellationToken = default,
        IProgress<AudioLocationScanProgress>? progress = null,
        AudioLocationSnapshotRefreshMode snapshotRefreshMode =
            AudioLocationSnapshotRefreshMode.AfterScan,
        bool waitForAvailability = false);
}
