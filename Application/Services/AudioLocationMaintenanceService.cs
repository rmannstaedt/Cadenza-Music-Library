using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Application.Services;

public sealed class AudioLocationMaintenanceService : IAudioLocationMaintenanceService
{
    private readonly IAudioFileLocationRepository repository;
    private readonly IAudioLocationSnapshotPublisher snapshotPublisher;

    public AudioLocationMaintenanceService(
        IAudioFileLocationRepository repository,
        IAudioLocationSnapshotPublisher snapshotPublisher)
    {
        this.repository = repository;
        this.snapshotPublisher = snapshotPublisher;
    }

    public async Task<AudioLocationForgetOperationResult> ForgetAsync(
        IReadOnlyCollection<AudioLocationForgetTarget> targets,
        CancellationToken cancellationToken = default)
    {
        var forgotten = await repository.ForgetLocationsAsync(targets, cancellationToken);
        var publication = await snapshotPublisher.PublishAsync(cancellationToken);
        return new AudioLocationForgetOperationResult(forgotten, publication.Succeeded, publication.WarningMessage);
    }
}
