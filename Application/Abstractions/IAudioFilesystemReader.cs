using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Application.Abstractions;

/// <summary>
/// Read-only boundary for enumerating configured audio roots. Implementations
/// must not create, rename, overwrite, or delete filesystem content.
/// </summary>
public interface IAudioFilesystemReader
{
    Task<AudioLocationScanResult> ScanAsync(
        AudioStorageRoot root,
        AudioLocationScanRequest request,
        CancellationToken cancellationToken = default,
        IProgress<AudioLocationScanProgress>? progress = null);
}
