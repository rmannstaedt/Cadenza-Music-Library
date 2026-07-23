using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Application.Abstractions;

public interface IAudioLocationMaintenanceService
{
    Task<AudioLocationForgetOperationResult> ForgetAsync(
        IReadOnlyCollection<AudioLocationForgetTarget> targets,
        CancellationToken cancellationToken = default);
}
