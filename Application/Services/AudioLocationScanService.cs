using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Application.Services;

public sealed class AudioLocationScanService : IAudioLocationScanService
{
    private readonly IAudioFilesystemReader filesystemReader;
    private readonly IAudioFileLocationRepository repository;
    private readonly IAudioLocationSnapshot snapshot;

    public AudioLocationScanService(
        IAudioFilesystemReader filesystemReader,
        IAudioFileLocationRepository repository,
        IAudioLocationSnapshot snapshot)
    {
        this.filesystemReader = filesystemReader;
        this.repository = repository;
        this.snapshot = snapshot;
    }

    public async Task<AudioLocationScanResult> ScanAsync(
        AudioLocationScanRequest request,
        CancellationToken cancellationToken = default,
        IProgress<AudioLocationScanProgress>? progress = null,
        AudioLocationSnapshotRefreshMode snapshotRefreshMode =
            AudioLocationSnapshotRefreshMode.AfterScan)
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

        var result = await filesystemReader.ScanAsync(root, request, cancellationToken, progress);
        await repository.ReconcileScanAsync(request, result, cancellationToken);
        if (snapshotRefreshMode == AudioLocationSnapshotRefreshMode.AfterScan)
        {
            await snapshot.RefreshAsync(cancellationToken);
        }

        return result;
    }
}
