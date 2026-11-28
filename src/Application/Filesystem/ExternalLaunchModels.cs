namespace Cadenza.Application.Filesystem;

// Distinguishes revealing a folder itself from revealing the directory containing a file.
public enum PathRevealTargetKind
{
    Folder,
    File
}

// Lets the UI describe why the request could not be handed to the file manager.
public enum PathRevealFailureReason
{
    None,
    InvalidTarget,
    TargetMissing,
    LaunchFailed
}

// Carries the selected physical location and the requested reveal interpretation across the platform boundary.
public sealed record PathRevealTarget(string Path, PathRevealTargetKind Kind);

// Reports the file-manager handoff outcome without exposing process or shell details to the caller.
public sealed record PathRevealResult(
    bool Succeeded,
    PathRevealFailureReason FailureReason,
    string Message)
{
    // Reports an accepted handoff to the workstation file manager.
    public static PathRevealResult Success(string message) =>
        new(true, PathRevealFailureReason.None, message);

    // Carries the target failure classification and its user-facing diagnostic.
    public static PathRevealResult Failure(PathRevealFailureReason reason, string message) =>
        new(false, reason, message);
}

// Selects platform association handling or direct execution with structured arguments.
public enum ExternalProcessLaunchMode
{
    Direct,
    ShellOpen
}

// Carries the target and arguments the Windows launcher receives for an explicit external handoff.
public sealed record ExternalProcessRequest(
    string TargetPath,
    IReadOnlyCollection<string> Arguments,
    ExternalProcessLaunchMode LaunchMode = ExternalProcessLaunchMode.Direct);

// Reports whether the platform accepted the launch request and supplies a message on failure.
public sealed record ExternalProcessLaunchResult(bool Succeeded, string? FailureMessage = null);

// Distinguishes a missing physical audio file from a failure to hand it to the default player.
public enum AudioPlaybackFailureReason
{
    None,
    TargetMissing,
    LaunchFailed
}

// Reports the outcome of handing one selected physical file to the workstation player.
public sealed record AudioPlaybackResult(
    bool Succeeded,
    AudioPlaybackFailureReason FailureReason,
    string Message)
{
    // Reports that the player handoff was accepted by the platform.
    public static AudioPlaybackResult Success(string message) =>
        new(true, AudioPlaybackFailureReason.None, message);

    // Carries the reason the selected file could not be handed to the player.
    public static AudioPlaybackResult Failure(AudioPlaybackFailureReason reason, string message) =>
        new(false, reason, message);
}

// Keeps the same reveal eligibility policy across browser, Folder Tree, and editor actions.
public static class PathRevealEligibility
{
    // Allows retained evidence that the platform adapter can recheck at invocation.
    public static bool CanReveal(AudioLocationStatus? status) => status is
        AudioLocationStatus.Known
        or AudioLocationStatus.Unverified
        or AudioLocationStatus.Stale;

    // Builds the folder or file target from eligible retained evidence for an explicit reveal action.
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
