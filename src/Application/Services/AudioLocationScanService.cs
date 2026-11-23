using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Services;

public sealed class AudioLocationScanService : IAudioLocationScanService
{
    private readonly IAudioLocationRootScanner scanner;
    private readonly IAudioLocationSnapshot snapshot;
    private readonly IAudioLocationSnapshotPublisher snapshotPublisher;

    public AudioLocationScanService(
        IAudioFilesystemReader filesystemReader,
        IAudioFileLocationRepository repository,
        IAudioLocationSnapshot snapshot,
        IAudioLocationOperationAdmission operationAdmission,
        IAudioLocationSnapshotPublisher? snapshotPublisher = null)
    {
        scanner = new AudioLocationRootScanner(filesystemReader, repository, operationAdmission);
        this.snapshot = snapshot;
        this.snapshotPublisher = snapshotPublisher ?? new AudioLocationSnapshotPublisher(snapshot);
    }

    public async Task<AudioLocationScanResult> ScanAsync(
        AudioLocationScanRequest request,
        CancellationToken cancellationToken = default,
        IProgress<AudioLocationScanProgress>? progress = null,
        AudioLocationSnapshotRefreshMode snapshotRefreshMode =
            AudioLocationSnapshotRefreshMode.AfterScan,
        bool waitForAvailability = false)
    {
        if (!Enum.IsDefined(snapshotRefreshMode))
        {
            throw new ArgumentOutOfRangeException(
                nameof(snapshotRefreshMode),
                snapshotRefreshMode,
                "Select a supported snapshot refresh mode.");
        }

        var root = snapshot.Current.Roots.SingleOrDefault(
            candidate => string.Equals(candidate.Key, request.RootKey, StringComparison.OrdinalIgnoreCase));

        if (root is null)
        {
            throw new InvalidOperationException($"Audio storage root '{request.RootKey}' is not configured.");
        }

        var result = await scanner.ScanAsync(root, request, cancellationToken, progress, waitForAvailability);
        if (snapshotRefreshMode == AudioLocationSnapshotRefreshMode.AfterScan)
        {
            await snapshotPublisher.PublishAsync(cancellationToken);
        }

        return result;
    }
}
