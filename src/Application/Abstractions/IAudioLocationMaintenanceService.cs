using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

// Defines the user-initiated maintenance path for clearing retained audio observations.
public interface IAudioLocationMaintenanceService
{
    // Forgets the requested observations and reports whether the shared snapshot could be refreshed.
    Task<AudioLocationForgetOperationResult> ForgetAsync(
        IReadOnlyCollection<AudioLocationForgetTarget> targets,
        CancellationToken cancellationToken = default);
}
