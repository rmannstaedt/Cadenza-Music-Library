using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

public interface IAudioLocationMaintenanceService
{
    Task<AudioLocationForgetOperationResult> ForgetAsync(
        IReadOnlyCollection<AudioLocationForgetTarget> targets,
        CancellationToken cancellationToken = default);
}
