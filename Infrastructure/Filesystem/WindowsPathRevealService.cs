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

        var arguments = target.Kind == PathRevealTargetKind.File
            ? new[] { "/select,", fullPath }
            : new[] { fullPath };
        var launch = await processLauncher.LaunchAsync(
            new ExternalProcessRequest("explorer.exe", arguments),
            cancellationToken);
        return launch.Succeeded
            ? PathRevealResult.Success(target.Kind == PathRevealTargetKind.File
                ? "Selected the physical file in Explorer"
                : "Opened the disc folder in Explorer")
            : PathRevealResult.Failure(
                PathRevealFailureReason.LaunchFailed,
                $"Explorer could not be opened: {launch.FailureMessage ?? "unknown process error"}");
    }
}
