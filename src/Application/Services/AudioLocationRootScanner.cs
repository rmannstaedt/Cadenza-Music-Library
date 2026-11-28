using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Services;

// Coordinates one root enumeration and reconciliation while the filepath operation lease is held.
public sealed class AudioLocationRootScanner(
    IAudioFilesystemReader filesystemReader,
    IAudioFileLocationRepository repository,
    IAudioLocationOperationAdmission operationAdmission,
    IAudioStorageRootReader? rootReader = null) : IAudioLocationRootScanner
{
    // Verifies the request's root identity, then scans the filesystem and persists the resulting observation.
    public async Task<AudioLocationScanResult> ScanAsync(
        AudioStorageRoot root,
        AudioLocationScanRequest request,
        CancellationToken cancellationToken = default,
        IProgress<AudioLocationScanProgress>? progress = null,
        bool waitForAvailability = false)
    {
        if (!string.Equals(root.Key, request.RootKey, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The scan request must identify the supplied storage root.", nameof(request));
        }

        await using var lease = await operationAdmission.AcquireAsync(cancellationToken, waitForAvailability);
        if (rootReader is not null)
        {
            var effective = (await rootReader.LoadEnabledRootsAsync(cancellationToken))
                .SingleOrDefault(candidate => string.Equals(candidate.Key, root.Key, StringComparison.OrdinalIgnoreCase));
            if (effective is null || !AudioStorageRootBinding.HaveSameBindings([root], [effective]))
            {
                throw new InvalidOperationException("The audio source binding has changed. Refresh the folder view before scanning.");
            }

            root = effective;
        }
        var result = await filesystemReader.ScanAsync(root, request, cancellationToken, progress);
        if (result.GenreKey != root.GenreKey)
        {
            result = result with { GenreKey = root.GenreKey };
        }
        await repository.ReconcileScanAsync(request, result, root.RootPath, cancellationToken);
        return result;
    }
}
