using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

// Defines the admitted per-root scan that turns filesystem observations into durable evidence.
public interface IAudioLocationRootScanner
{
    // Scans one root and applies its observations while honoring the requested operation lease behavior.
    Task<AudioLocationScanResult> ScanAsync(
        AudioStorageRoot root,
        AudioLocationScanRequest request,
        CancellationToken cancellationToken = default,
        IProgress<AudioLocationScanProgress>? progress = null,
        bool waitForAvailability = false);
}
