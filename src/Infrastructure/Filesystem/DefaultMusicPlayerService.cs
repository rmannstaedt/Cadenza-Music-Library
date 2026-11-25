using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;

namespace Cadenza.Infrastructure.Filesystem;

// Hands a selected physical audio file to the current Windows association, including long paths.
public sealed class DefaultMusicPlayerService : IExternalAudioPlayerService
{
    internal const int LegacyMaximumPathLength = 260;
    private readonly IExternalProcessLauncher processLauncher;
    private readonly IFileAssociationExecutableResolver associationExecutableResolver;
    private readonly Func<string, bool> fileExists;

    public DefaultMusicPlayerService(
        IExternalProcessLauncher processLauncher,
        IFileAssociationExecutableResolver associationExecutableResolver)
        : this(processLauncher, associationExecutableResolver, File.Exists)
    {
    }

    internal DefaultMusicPlayerService(
        IExternalProcessLauncher processLauncher,
        IFileAssociationExecutableResolver associationExecutableResolver,
        Func<string, bool> fileExists)
    {
        this.processLauncher = processLauncher;
        this.associationExecutableResolver = associationExecutableResolver;
        this.fileExists = fileExists;
    }

    // Rechecks the file's existence before choosing an ordinary shell handoff or the long-path adapter.
    public async Task<AudioPlaybackResult> PlayFileAsync(
        string physicalFilePath,
        CancellationToken cancellationToken = default)
    {
        if (!fileExists(physicalFilePath))
        {
            return AudioPlaybackResult.Failure(
                AudioPlaybackFailureReason.TargetMissing,
                $"The retained physical file no longer exists: {physicalFilePath}");
        }

        return physicalFilePath.Length < LegacyMaximumPathLength
            ? await ShellOpenAsync(physicalFilePath, cancellationToken)
            : await OpenLongPathAsync(physicalFilePath, cancellationToken);
    }

    private async Task<AudioPlaybackResult> ShellOpenAsync(
        string physicalFilePath,
        CancellationToken cancellationToken)
    {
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

    // Resolves the active association at invocation and passes the exact long path as a single argument.
    private async Task<AudioPlaybackResult> OpenLongPathAsync(
        string physicalFilePath,
        CancellationToken cancellationToken)
    {
        // Shell-open can report a successful handoff even when a legacy player silently
        // rejects a path at the traditional MAX_PATH boundary. Resolve the current
        // association at call time and preserve the filename as one process argument.
        var playerExecutable = associationExecutableResolver.ResolveExecutable(
            Path.GetExtension(physicalFilePath));
        if (playerExecutable is null)
        {
            return AudioPlaybackResult.Failure(
                AudioPlaybackFailureReason.LaunchFailed,
                "The physical file path is too long for the normal Windows handoff, "
                + "and Windows did not expose an executable for the default music player. "
                + "Choose a desktop application as the default app for FLAC files.");
        }

        var launch = await processLauncher.LaunchAsync(
            new ExternalProcessRequest(
                playerExecutable,
                [physicalFilePath],
                ExternalProcessLaunchMode.Direct),
            cancellationToken);
        return launch.Succeeded
            ? AudioPlaybackResult.Success(
                "Opened the long-path physical file with the Windows default music player")
            : AudioPlaybackResult.Failure(
                AudioPlaybackFailureReason.LaunchFailed,
                "The Windows default music player could not open the long-path physical file. "
                + $"{launch.FailureMessage ?? "Unknown process error."}");
    }
}
