using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

// Gives the scan use case a platform-independent source of physical folder and file observations.
/// <summary>
/// Read-only boundary for enumerating configured audio roots. Implementations
/// must not create, rename, overwrite, or delete filesystem content.
/// </summary>
public interface IAudioFilesystemReader
{
    // Collects the requested subset of a configured root, with progress available to the scan coordinator.
    Task<AudioLocationScanResult> ScanAsync(
        AudioStorageRoot root,
        AudioLocationScanRequest request,
        CancellationToken cancellationToken = default,
        IProgress<AudioLocationScanProgress>? progress = null);
}
