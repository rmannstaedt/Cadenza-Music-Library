using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Application.Abstractions;

public interface IExternalProcessLauncher
{
    Task<ExternalProcessLaunchResult> LaunchAsync(
        ExternalProcessRequest request,
        CancellationToken cancellationToken = default);
}
