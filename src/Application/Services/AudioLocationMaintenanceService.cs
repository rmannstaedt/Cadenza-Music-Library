using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Services;

public sealed class AudioLocationMaintenanceService : IAudioLocationMaintenanceService
{
    private readonly IAudioFileLocationRepository repository;
    private readonly IAudioLocationSnapshotPublisher snapshotPublisher;
    private readonly IAudioLocationOperationAdmission operationAdmission;

    public AudioLocationMaintenanceService(
        IAudioFileLocationRepository repository,
        IAudioLocationSnapshotPublisher snapshotPublisher,
        IAudioLocationOperationAdmission operationAdmission)
    {
        this.repository = repository;
        this.snapshotPublisher = snapshotPublisher;
        this.operationAdmission = operationAdmission;
    }

    public async Task<AudioLocationForgetOperationResult> ForgetAsync(
        IReadOnlyCollection<AudioLocationForgetTarget> targets,
        CancellationToken cancellationToken = default)
    {
        AudioLocationForgetResult forgotten;
        await using (await operationAdmission.AcquireAsync(cancellationToken))
        {
            forgotten = await repository.ForgetLocationsAsync(targets, cancellationToken);
        }
        var publication = await snapshotPublisher.PublishAsync(cancellationToken);
        return new AudioLocationForgetOperationResult(forgotten, publication.Succeeded, publication.WarningMessage);
    }
}
