using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Infrastructure.Filesystem;

public sealed class DefaultMusicPlayerService : IExternalAudioPlayerService
{
    private readonly IExternalProcessLauncher processLauncher;

    public DefaultMusicPlayerService(IExternalProcessLauncher processLauncher)
    {
        this.processLauncher = processLauncher;
    }

    public async Task<AudioPlaybackResult> PlayFileAsync(
        string physicalFilePath,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(physicalFilePath))
        {
            return AudioPlaybackResult.Failure(
                AudioPlaybackFailureReason.TargetMissing,
                $"The retained physical file no longer exists: {physicalFilePath}");
        }

        var launch = await processLauncher.LaunchAsync(
            new ExternalProcessRequest(
                physicalFilePath,
                [],
                ExternalProcessLaunchMode.ShellOpen),
            cancellationToken);
        return launch.Succeeded
            ? AudioPlaybackResult.Success("Handed the physical file to the Windows default music player")
            : AudioPlaybackResult.Failure(
                AudioPlaybackFailureReason.LaunchFailed,
                "Windows could not open the physical file with the default music player. "
                + $"Check the default app for FLAC files. {launch.FailureMessage ?? "Unknown process error."}");
    }
}
