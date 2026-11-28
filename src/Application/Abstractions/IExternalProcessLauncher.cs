using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

// Lets platform-facing services request an external handoff while keeping process creation behind one boundary.
public interface IExternalProcessLauncher
{
    // Launches the executable or shell target using the request's argument and startup options.
    Task<ExternalProcessLaunchResult> LaunchAsync(
        ExternalProcessRequest request,
        CancellationToken cancellationToken = default);
}
