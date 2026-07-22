using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Infrastructure.Filesystem;

public sealed class WindowsPathRevealService : IPathRevealService
{
    private readonly IExternalProcessLauncher processLauncher;

    public WindowsPathRevealService(IExternalProcessLauncher processLauncher)
    {
        this.processLauncher = processLauncher;
    }

    public async Task<PathRevealResult> RevealAsync(
        PathRevealTarget target,
        CancellationToken cancellationToken = default)
    {
        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(target.Path);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return PathRevealResult.Failure(
                PathRevealFailureReason.InvalidTarget,
                $"The retained path is invalid: {exception.Message}");
        }

        var exists = target.Kind == PathRevealTargetKind.File
            ? File.Exists(fullPath)
            : Directory.Exists(fullPath);
        if (!exists)
        {
            return PathRevealResult.Failure(
                PathRevealFailureReason.TargetMissing,
                $"The retained {target.Kind.ToString().ToLowerInvariant()} no longer exists: {fullPath}");
        }

        var folderToOpen = target.Kind == PathRevealTargetKind.File
            ? Path.GetDirectoryName(fullPath)
            : fullPath;
        if (string.IsNullOrWhiteSpace(folderToOpen))
        {
            return PathRevealResult.Failure(
                PathRevealFailureReason.InvalidTarget,
                $"The retained file has no containing folder: {fullPath}");
        }

        var launch = await processLauncher.LaunchAsync(
            new ExternalProcessRequest(
                folderToOpen,
                [],
                ExternalProcessLaunchMode.ShellOpen),
            cancellationToken);
        return launch.Succeeded
            ? PathRevealResult.Success(target.Kind == PathRevealTargetKind.File
                ? "Opened the physical file's folder in the file manager"
                : "Opened the disc folder in the file manager")
            : PathRevealResult.Failure(
                PathRevealFailureReason.LaunchFailed,
                $"Windows could not open the folder: {launch.FailureMessage ?? "unknown process error"}");
    }
}
