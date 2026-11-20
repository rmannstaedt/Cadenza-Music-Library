using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

public interface IExternalProcessLauncher
{
    Task<ExternalProcessLaunchResult> LaunchAsync(
        ExternalProcessRequest request,
        CancellationToken cancellationToken = default);
}
