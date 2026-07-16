using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Infrastructure.Filesystem;

public sealed class ResonicPlayerService : IExternalAudioPlayerService
{
    private readonly IExternalProcessLauncher processLauncher;

    public ResonicPlayerService(IExternalProcessLauncher processLauncher)
    {
        this.processLauncher = processLauncher;
    }

    public async Task<AudioPlaybackResult> PlayFileAsync(
        string? executablePath,
        string physicalFilePath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            return AudioPlaybackResult.Failure(
                AudioPlaybackFailureReason.PlayerNotConfigured,
                "Select the Resonic Player executable in Settings first");
        }

        if (!File.Exists(executablePath))
        {
            return AudioPlaybackResult.Failure(
                AudioPlaybackFailureReason.PlayerMissing,
                $"The configured Resonic Player executable no longer exists: {executablePath}");
        }

        if (!File.Exists(physicalFilePath))
        {
            return AudioPlaybackResult.Failure(
                AudioPlaybackFailureReason.TargetMissing,
                $"The retained physical file no longer exists: {physicalFilePath}");
        }

        var launch = await processLauncher.LaunchAsync(
            new ExternalProcessRequest(executablePath, [physicalFilePath]),
            cancellationToken);
        return launch.Succeeded
            ? AudioPlaybackResult.Success("Opened the physical file in Resonic Player")
            : AudioPlaybackResult.Failure(
                AudioPlaybackFailureReason.LaunchFailed,
                $"Resonic Player could not be started: {launch.FailureMessage ?? "unknown process error"}");
    }
}
