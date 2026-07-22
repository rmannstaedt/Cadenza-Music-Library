namespace MusicLibrary.Application.Filesystem;

public enum PathRevealTargetKind
{
    Folder,
    File
}

public enum PathRevealFailureReason
{
    None,
    InvalidTarget,
    TargetMissing,
    LaunchFailed
}

public sealed record PathRevealTarget(string Path, PathRevealTargetKind Kind);

public sealed record PathRevealResult(
    bool Succeeded,
    PathRevealFailureReason FailureReason,
    string Message)
{
    public static PathRevealResult Success(string message) =>
        new(true, PathRevealFailureReason.None, message);

    public static PathRevealResult Failure(PathRevealFailureReason reason, string message) =>
        new(false, reason, message);
}

public enum ExternalProcessLaunchMode
{
    Direct,
    ShellOpen
}

public sealed record ExternalProcessRequest(
    string TargetPath,
    IReadOnlyCollection<string> Arguments,
    ExternalProcessLaunchMode LaunchMode = ExternalProcessLaunchMode.Direct);

public sealed record ExternalProcessLaunchResult(bool Succeeded, string? FailureMessage = null);

public enum AudioPlaybackFailureReason
{
    None,
    TargetMissing,
    LaunchFailed
}

public sealed record AudioPlaybackResult(
    bool Succeeded,
    AudioPlaybackFailureReason FailureReason,
    string Message)
{
    public static AudioPlaybackResult Success(string message) =>
        new(true, AudioPlaybackFailureReason.None, message);

    public static AudioPlaybackResult Failure(AudioPlaybackFailureReason reason, string message) =>
        new(false, reason, message);
}

public static class PathRevealEligibility
{
    public static bool CanReveal(AudioLocationStatus? status) => status is
        AudioLocationStatus.Known
        or AudioLocationStatus.Unverified
        or AudioLocationStatus.Stale;

    public static PathRevealTarget? Create(
        string folderPath,
        string? relativeFilePath,
        bool isPhysicalFile,
        AudioLocationStatus? status)
    {
        if (!CanReveal(status) || string.IsNullOrWhiteSpace(folderPath))
        {
            return null;
        }

        return isPhysicalFile && !string.IsNullOrWhiteSpace(relativeFilePath)
            ? new PathRevealTarget(
                Path.Combine(folderPath, relativeFilePath),
                PathRevealTargetKind.File)
            : new PathRevealTarget(folderPath, PathRevealTargetKind.Folder);
    }
}
