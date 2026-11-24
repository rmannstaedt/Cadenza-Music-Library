using Cadenza.Application.Models;

namespace Cadenza.Application.Filesystem;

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
    TrailingHash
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

public enum AudioLocationSnapshotRefreshMode
{
    AfterScan,
    Deferred
}

public enum AudioFolderTransformationTarget
{
    TrailingHash,
    Leading
}

public enum AudioFolderOperationState
{
    Prepared,
    Running,
    Completed,
    Failed,
    Interrupted
}

public enum AudioFolderOperationEntryState
{
    Pending,
    Started,
    Completed,
    Failed,
    NotStarted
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
    string? PerformedBy = null,
    string? Opus = null);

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
    IReadOnlyCollection<AudioLocationScanIssue> Issues)
{
    public string? ScannedRootPath { get; init; }

    public IReadOnlyCollection<int> AmbiguousDiscIndexes { get; init; } = [];
}

public enum AudioLocationStartupScanPhase
{
    NotStarted,
    Running,
    Completed,
    CompletedWithIssues,
    Cancelled,
    Failed
}

public sealed record AudioLocationStartupScanFailure(
    string RootKey,
    string Message);

public sealed record AudioLocationStartupRootSummary(
    string RootKey,
    bool RootEnumerationSucceeded,
    int DiscLocationCount,
    int AudioFileCount,
    IReadOnlyCollection<AudioLocationScanIssue> Issues)
{
    public static AudioLocationStartupRootSummary FromResult(AudioLocationScanResult result) =>
        new(result.RootKey, result.RootEnumerationSucceeded, result.DiscLocations.Count,
            result.AudioFileLocations.Count, result.Issues);
}

public sealed record AudioLocationStartupScanState(
    AudioLocationStartupScanPhase Phase,
    int CompletedRootCount,
    int TotalRootCount,
    string? CurrentRootKey,
    IReadOnlyCollection<AudioLocationStartupRootSummary> Results,
    IReadOnlyCollection<AudioLocationStartupScanFailure> Failures,
    string? FailureMessage)
{
    public string? SnapshotWarning { get; init; }

    public int UpdatedGenreDiscCount { get; init; }

    public int RepairGenreDiscCount { get; init; }

    public string? GenreOutcomeWarning { get; init; }

    public static AudioLocationStartupScanState NotStarted { get; } =
        new(AudioLocationStartupScanPhase.NotStarted, 0, 0, null, [], [], null);

    public bool IsRunning => Phase == AudioLocationStartupScanPhase.Running;

    public static AudioLocationStartupScanState Running(int totalRootCount) =>
        new(AudioLocationStartupScanPhase.Running, 0, totalRootCount, null, [], [], null);
}

public sealed record AudioLocationSnapshotState(
    DateTime LoadedAtUtc,
    IReadOnlyCollection<AudioStorageRoot> Roots,
    IReadOnlyCollection<AudioCatalogTrack> CatalogTracks,
    IReadOnlyCollection<AudioDiscLocationObservation> DiscLocations,
    IReadOnlyCollection<AudioFileLocationObservation> AudioFileLocations)
{
    public long Version { get; init; }

    public IReadOnlyCollection<CatalogRepairIssue> RepairIssues { get; init; } = [];

    public IReadOnlyCollection<AudioGenreMoveEvidence> GenreMoves { get; init; } = [];

    public static AudioLocationSnapshotState Empty { get; } =
        new(DateTime.MinValue, [], [], [], []);
}

// Carries the exact immutable version made available by a successful refresh.
public sealed class AudioLocationSnapshotPublishedEventArgs(AudioLocationSnapshotState state) : EventArgs
{
    public AudioLocationSnapshotState State { get; } = state;
}

public sealed record AudioLocationForgetTarget(
    string RootKey,
    string RelativeFolderPath,
    int ObservedDiscIndex,
    string? RelativeFilePath = null);

public sealed record AudioLocationForgetResult(
    int FolderObservationCount,
    int FileObservationCount);

public sealed record AudioLocationForgetOperationResult(
    AudioLocationForgetResult Forgotten,
    bool SnapshotPublished,
    string? WarningMessage);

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
    IReadOnlyCollection<AudioFolderTransformationPlanEntry> Entries,
    Guid? ReverseOfOperationId = null)
{
    public int AcceptedCount => Entries.Count(entry => entry.IsAccepted);

    public int RejectedCount => Entries.Count - AcceptedCount;
}

public sealed record AudioFolderOperationJournalEntry(
    string EntryId,
    int Sequence,
    string RootKey,
    int? CatalogDiscId,
    int ObservedDiscIndex,
    string SourceRelativePath,
    string TargetRelativePath,
    string SourcePath,
    string TargetPath,
    AudioFolderNamingFormat TargetNamingFormat,
    string InventoryFingerprint,
    IReadOnlyCollection<string> PhysicalFilePaths,
    AudioFolderOperationEntryState State,
    DateTime? StartedAtUtc = null,
    DateTime? CompletedAtUtc = null,
    string? Error = null,
    bool Recovered = false);

public sealed record AudioFolderOperationJournal(
    Guid OperationId,
    Guid PlanId,
    Guid? ReverseOfOperationId,
    AudioFolderTransformationTarget Target,
    AudioFolderOperationState State,
    DateTime CreatedAtUtc,
    DateTime? StartedAtUtc,
    DateTime? CompletedAtUtc,
    string? Error,
    IReadOnlyCollection<AudioFolderOperationJournalEntry> Entries);

public sealed record AudioFolderTransformationExecutionEntryResult(
    string EntryId,
    AudioFolderOperationEntryState State,
    string Message);

// Identifies the durable operation and paths that require recovery.
public sealed record AudioFolderRecoveryIssue(Guid OperationId, string SourcePath, string TargetPath, string Reason);

public sealed record AudioFolderTransformationExecutionResult(
    Guid OperationId,
    AudioFolderOperationState State,
    IReadOnlyCollection<AudioFolderTransformationExecutionEntryResult> Entries,
    string Summary)
{
    public string? SnapshotWarning { get; init; }

    public bool CanReverse => State == AudioFolderOperationState.Completed
        && Entries.Count > 0
        && Entries.All(entry => entry.State == AudioFolderOperationEntryState.Completed);
}
