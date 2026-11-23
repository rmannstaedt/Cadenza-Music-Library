using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

public interface IAudioLocationRootScanner
{
    Task<AudioLocationScanResult> ScanAsync(
        AudioStorageRoot root,
        AudioLocationScanRequest request,
        CancellationToken cancellationToken = default,
        IProgress<AudioLocationScanProgress>? progress = null,
        bool waitForAvailability = false);
}
