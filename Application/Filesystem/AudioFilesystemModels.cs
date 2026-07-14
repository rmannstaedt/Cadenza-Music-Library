namespace MusicLibrary.Application.Filesystem;

public enum AudioStorageRootRole
{
    Curated,
    Secondary,
    Staging
}

public enum AudioLocationStatus
{
    Unknown,
    Unverified,
    Known,
    Conflict,
    Stale,
    Missing,
    Ambiguous,
    Excluded,
    UnavailableRoot
}

public enum AudioFolderNamingFormat
{
    Leading,
    TrailingHash,
    LegacyParenthetical
}

public enum AudioFolderIdentityParseStatus
{
    Unrecognized,
    Parsed,
    Invalid,
    Ambiguous
}

public enum AudioLocationScanScope
{
    Selected,
    Root
}

public enum AudioFolderTransformationTarget
{
    TrailingHash,
    Leading
}

public sealed record AudioStorageRoot(
    string Key,
    string DisplayName,
    string RootPath,
    AudioStorageRootRole Role,
    int PreferencePriority,
    DateTime? LastSuccessfulScanUtc = null,
    DateTime? LastFailedScanUtc = null)
{
    public bool IsUnavailable =>
        LastFailedScanUtc.HasValue
        && (!LastSuccessfulScanUtc.HasValue || LastFailedScanUtc > LastSuccessfulScanUtc);
}

public sealed record AudioFolderIdentity(
    int DiscIndex,
    string Title,
    char? SegmentSuffix,
    AudioFolderNamingFormat Format);

public sealed record AudioFolderIdentityParseResult(
    AudioFolderIdentityParseStatus Status,
    AudioFolderIdentity? Identity,
    IReadOnlyCollection<AudioFolderIdentity> Candidates,
    string? Reason)
{
    public static AudioFolderIdentityParseResult Unrecognized() =>
        new(AudioFolderIdentityParseStatus.Unrecognized, null, [], null);

    public static AudioFolderIdentityParseResult Parsed(AudioFolderIdentity identity) =>
        new(AudioFolderIdentityParseStatus.Parsed, identity, [identity], null);

    public static AudioFolderIdentityParseResult Invalid(string reason) =>
        new(AudioFolderIdentityParseStatus.Invalid, null, [], reason);

    public static AudioFolderIdentityParseResult Ambiguous(
        IReadOnlyCollection<AudioFolderIdentity> candidates,
        string reason) =>
        new(AudioFolderIdentityParseStatus.Ambiguous, null, candidates, reason);
}

public sealed record AudioCatalogDiscIdentity(
    int DiscId,
    int DiscIndex);

public sealed record AudioCatalogTrack(
    int DiscId,
    int DiscIndex,
    string DiscTitle,
    int TrackId,
    int TrackIndex,
    string Title,
    string Genre,
    string? Composer = null,
    string? PerformedBy = null);

public sealed record AudioDiscLocationObservation(
    string RootKey,
    string RelativeFolderPath,
    int ObservedDiscIndex,
    char? SegmentSuffix,
    AudioFolderNamingFormat NamingFormat,
    AudioLocationStatus Status,
    int? CatalogDiscId,
    DateTime? LastSeenUtc,
    DateTime? LastVerifiedUtc);

public sealed record AudioFileLocationObservation(
    AudioDiscLocationObservation DiscLocation,
    string RelativeFilePath,
    int? PhysicalTrackIndex,
    AudioLocationStatus Status,
    DateTime? LastSeenUtc,
    DateTime? LastVerifiedUtc);

public sealed record AudioLocationScanRequest(
    string RootKey,
    AudioLocationScanScope Scope,
    IReadOnlyCollection<AudioCatalogDiscIdentity> SelectedDiscs);

public sealed record AudioLocationScanIssue(
    string Code,
    string Path,
    AudioLocationStatus Status,
    string Message);

public sealed record AudioLocationScanProgress(
    string CurrentPath,
    int DiscLocationsFound,
    int AudioFilesFound);

public sealed record AudioLocationScanResult(
    string RootKey,
    DateTime StartedAtUtc,
    DateTime CompletedAtUtc,
    bool RootEnumerationSucceeded,
    IReadOnlyCollection<AudioDiscLocationObservation> DiscLocations,
    IReadOnlyCollection<AudioFileLocationObservation> AudioFileLocations,
    IReadOnlyCollection<AudioLocationScanIssue> Issues);

public sealed record AudioLocationSnapshotState(
    DateTime LoadedAtUtc,
    IReadOnlyCollection<AudioStorageRoot> Roots,
    IReadOnlyCollection<AudioCatalogTrack> CatalogTracks,
    IReadOnlyCollection<AudioDiscLocationObservation> DiscLocations,
    IReadOnlyCollection<AudioFileLocationObservation> AudioFileLocations)
{
    public static AudioLocationSnapshotState Empty { get; } =
        new(DateTime.MinValue, [], [], [], []);
}

public sealed record AudioFolderTransformationSelection(
    string RootKey,
    string SourceRelativePath);

public sealed record AudioFolderTransformationInspectionRequest(
    string RootKey,
    string RootPath,
    string SourceRelativePath);

public sealed record AudioFolderInventoryEntry(
    string RelativePath,
    bool IsDirectory,
    long? Length,
    DateTime LastWriteTimeUtc);

public sealed record AudioFolderTransformationInspection(
    string RootKey,
    string SourceRelativePath,
    bool SourceExists,
    bool IsWithinRoot,
    bool ContainsReparsePoint,
    IReadOnlyCollection<string> SiblingDirectoryNames,
    IReadOnlyCollection<AudioFolderInventoryEntry> Inventory,
    string? FailureReason = null);

public sealed record AudioFolderTransformationPlanEntry(
    string EntryId,
    string RootKey,
    AudioStorageRootRole RootRole,
    string SourceRelativePath,
    string TargetRelativePath,
    string SourcePath,
    string TargetPath,
    AudioFolderIdentity? Identity,
    int? CatalogDiscId,
    int ObservedDiscIndex,
    IReadOnlyCollection<string> PhysicalFilePaths,
    string InventoryFingerprint,
    int SourceComponentLength,
    int TargetComponentLength,
    int LongestSourcePathLength,
    int LongestTargetPathLength,
    IReadOnlyCollection<string> Warnings,
    IReadOnlyCollection<string> RejectionReasons)
{
    public bool IsAccepted => RejectionReasons.Count == 0;

    public string RejectionReason => string.Join("; ", RejectionReasons);
}

public sealed record AudioFolderTransformationPlan(
    Guid PlanId,
    DateTime CreatedAtUtc,
    AudioFolderTransformationTarget Target,
    IReadOnlyCollection<AudioFolderTransformationPlanEntry> Entries)
{
    public int AcceptedCount => Entries.Count(entry => entry.IsAccepted);

    public int RejectedCount => Entries.Count - AcceptedCount;
}
