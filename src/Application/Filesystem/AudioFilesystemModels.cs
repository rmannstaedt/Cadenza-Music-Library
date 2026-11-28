using Cadenza.Application.Models;
using Cadenza.Domain.Enums;

namespace Cadenza.Application.Filesystem;

// Identifies the configured storage role behind the PRIME, 2nd SORT, and NEW views.
public enum AudioStorageRootRole
{
    Curated,
    Secondary,
    Staging
}

// Describes how much current evidence supports a folder or file association.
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

// Identifies which approved folder token encodes the catalog number and optional segment.
public enum AudioFolderNamingFormat
{
    Leading,
    TrailingHash
}

// Lets scanners distinguish an unrelated folder name from a bad or ambiguous catalog token.
public enum AudioFolderIdentityParseStatus
{
    Unrecognized,
    Parsed,
    Invalid,
    Ambiguous
}

// Controls whether a scan can update evidence for selected discs or the entire root.
public enum AudioLocationScanScope
{
    Selected,
    Root
}

// Lets a batch defer publication until its component scans have finished.
public enum AudioLocationSnapshotRefreshMode
{
    AfterScan,
    Deferred
}

// Specifies the naming convention the user chose for a folder rename preview.
public enum AudioFolderTransformationTarget
{
    TrailingHash,
    Leading
}

// Records the durable lifecycle of a folder rename batch for execution and recovery.
public enum AudioFolderOperationState
{
    Prepared,
    Running,
    Completed,
    Failed,
    Interrupted
}

// Records the durable lifecycle of an individual rename so recovery can interpret interrupted work.
public enum AudioFolderOperationEntryState
{
    Pending,
    Started,
    Completed,
    Failed,
    NotStarted
}

// Represents a stable genre and tier binding with the path and scan history used to interpret availability.
public sealed record AudioStorageRoot(
    string Key,
    string DisplayName,
    string RootPath,
    AudioStorageRootRole Role,
    int PreferencePriority,
    DateTime? LastSuccessfulScanUtc = null,
    DateTime? LastFailedScanUtc = null)
{
    public TrackGenre? GenreKey { get; init; }
    public string? LegacyFolderName { get; init; }
    public IReadOnlyList<string> NestedSourcePaths { get; init; } = [];

    public bool IsUnavailable =>
        LastFailedScanUtc.HasValue
        && (!LastSuccessfulScanUtc.HasValue || LastFailedScanUtc > LastSuccessfulScanUtc);
}

// Carries the catalog number and display title parsed from a physical folder name.
public sealed record AudioFolderIdentity(
    int DiscIndex,
    string Title,
    char? SegmentSuffix,
    AudioFolderNamingFormat Format);

// Carries both the inferred identity and the evidence explaining ambiguous or invalid names.
public sealed record AudioFolderIdentityParseResult(
    AudioFolderIdentityParseStatus Status,
    AudioFolderIdentity? Identity,
    IReadOnlyCollection<AudioFolderIdentity> Candidates,
    string? Reason)
{
    // Records a name with no supported token so the scanner can continue looking for a disc folder.
    public static AudioFolderIdentityParseResult Unrecognized() =>
        new(AudioFolderIdentityParseStatus.Unrecognized, null, [], null);

    // Returns the single supported identity for the scanner to associate with the catalog.
    public static AudioFolderIdentityParseResult Parsed(AudioFolderIdentity identity) =>
        new(AudioFolderIdentityParseStatus.Parsed, identity, [identity], null);

    // Keeps the reason a recognized token could not provide valid disc identity.
    public static AudioFolderIdentityParseResult Invalid(string reason) =>
        new(AudioFolderIdentityParseStatus.Invalid, null, [], reason);

    // Preserves competing token interpretations so the scanner can report an ambiguous folder.
    public static AudioFolderIdentityParseResult Ambiguous(
        IReadOnlyCollection<AudioFolderIdentity> candidates,
        string reason) =>
        new(AudioFolderIdentityParseStatus.Ambiguous, null, candidates, reason);
}

// Pairs the persisted disc identity with the visible number looked for in folder names.
public sealed record AudioCatalogDiscIdentity(
    int DiscId,
    int DiscIndex);

// Supplies the catalog identities and text needed to project Folder Tree and match candidate files.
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
    string? Opus = null)
{
    public TrackGenre? GenreKey { get; init; }
}

// Records a root-relative folder and the scan evidence connecting it to a catalog disc.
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

// Records a physical file under an observed disc folder, with its physical index independent of catalog track order.
public sealed record AudioFileLocationObservation(
    AudioDiscLocationObservation DiscLocation,
    string RelativeFilePath,
    int? PhysicalTrackIndex,
    AudioLocationStatus Status,
    DateTime? LastSeenUtc,
    DateTime? LastVerifiedUtc);

// Identifies a file or empty numbered folder whose source has supplied no matching catalog disc.
public sealed record UnmatchedAudioLocation(
    string RootKey,
    string RelativePath,
    int? ObservedDiscIndex,
    bool IsFolder,
    DateTime LastSeenUtc);

// Identifies which root and disc scope can be reconciled by the resulting scan.
public sealed record AudioLocationScanRequest(
    string RootKey,
    AudioLocationScanScope Scope,
    IReadOnlyCollection<AudioCatalogDiscIdentity> SelectedDiscs);

// Carries a path-specific diagnostic that can be surfaced alongside the scan outcome.
public sealed record AudioLocationScanIssue(
    string Code,
    string Path,
    AudioLocationStatus Status,
    string Message)
{
    public const string MissingRootCode = "unavailable-root";
}

// Reports lightweight inventory counts and the current path while a root is being scanned.
public sealed record AudioLocationScanProgress(
    string CurrentPath,
    int DiscLocationsFound,
    int AudioFilesFound);

// Carries observations and completion evidence used by reconciliation to decide what the scan proved.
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
    public TrackGenre? GenreKey { get; init; }

    public IReadOnlyCollection<int> AmbiguousDiscIndexes { get; init; } = [];

    public IReadOnlyCollection<string> LooseAudioFilePaths { get; init; } = [];
}

// Distinguishes the background startup scan's active state from its possible terminal outcomes.
public enum AudioLocationStartupScanPhase
{
    NotStarted,
    Running,
    Completed,
    CompletedWithIssues,
    Cancelled,
    Failed
}

// Keeps the root identity with its failure message so a batch can still report other roots.
public sealed record AudioLocationStartupScanFailure(
    string RootKey,
    string Message);

// Carries small per-root results across the worker boundary while observations stay in the catalog.
public sealed record AudioLocationStartupRootSummary(
    string RootKey,
    bool RootEnumerationSucceeded,
    int DiscLocationCount,
    int AudioFileCount,
    IReadOnlyCollection<AudioLocationScanIssue> Issues)
{
    // Reduces a reconciliation result to counts and issues for progress reporting.
    public static AudioLocationStartupRootSummary FromResult(AudioLocationScanResult result) =>
        new(result.RootKey, result.RootEnumerationSucceeded, result.DiscLocations.Count,
            result.AudioFileLocations.Count + result.LooseAudioFilePaths.Count, result.Issues);
}

// Publishes the latest startup scan progress and terminal evidence to the browser and Folder Tree.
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

    // Creates the initial running state before any root has completed.
    public static AudioLocationStartupScanState Running(int totalRootCount) =>
        new(AudioLocationStartupScanPhase.Running, 0, totalRootCount, null, [], [], null);
}

// Groups the committed roots, catalog keys, locations, and repair evidence that consumers must read together.
public sealed record AudioLocationSnapshotState(
    DateTime LoadedAtUtc,
    IReadOnlyCollection<AudioStorageRoot> Roots,
    IReadOnlyCollection<AudioCatalogTrack> CatalogTracks,
    IReadOnlyCollection<AudioDiscLocationObservation> DiscLocations,
    IReadOnlyCollection<AudioFileLocationObservation> AudioFileLocations)
{
    public long Version { get; init; }

    public GenreCatalogSnapshot Genres { get; init; } = GenreCatalogSnapshot.Default;

    public IReadOnlyCollection<CatalogRepairIssue> RepairIssues { get; init; } = [];

    public IReadOnlyCollection<AudioGenreMoveEvidence> GenreMoves { get; init; } = [];

    public IReadOnlyCollection<UnmatchedAudioLocation> UnmatchedLocations { get; init; } = [];

    public static AudioLocationSnapshotState Empty { get; } =
        new(DateTime.MinValue, [], [], [], []);
}

// Carries the exact immutable version made available by a successful refresh.
public sealed class AudioLocationSnapshotPublishedEventArgs(AudioLocationSnapshotState state) : EventArgs
{
    public AudioLocationSnapshotState State { get; } = state;
}

// Identifies the exact observations maintenance can clear, optionally limited to one file.
public sealed record AudioLocationForgetTarget(
    string RootKey,
    string RelativeFolderPath,
    int ObservedDiscIndex,
    string? RelativeFilePath = null);

// Reports how many folder and file observations the maintenance operation removed.
public sealed record AudioLocationForgetResult(
    int FolderObservationCount,
    int FileObservationCount);

// Separates committed observation removal from the subsequent session snapshot refresh.
public sealed record AudioLocationForgetOperationResult(
    AudioLocationForgetResult Forgotten,
    bool SnapshotPublished,
    string? WarningMessage);

// Identifies a selected folder independently of its current absolute path.
public sealed record AudioFolderTransformationSelection(
    string RootKey,
    string SourceRelativePath);

// Binds one planned folder to its effective root for read-only filesystem inspection.
public sealed record AudioFolderTransformationInspectionRequest(
    string RootKey,
    string RootPath,
    string SourceRelativePath);

// Captures the file or directory metadata used to detect a changed inventory before a rename.
public sealed record AudioFolderInventoryEntry(
    string RelativePath,
    bool IsDirectory,
    long? Length,
    DateTime LastWriteTimeUtc);

// Returns the inventory, containment, and sibling evidence that the pure planner uses to approve or block an entry.
public sealed record AudioFolderTransformationInspection(
    string RootKey,
    string SourceRelativePath,
    bool SourceExists,
    bool IsWithinRoot,
    bool ContainsReparsePoint,
    IReadOnlyCollection<string> SiblingDirectoryNames,
    IReadOnlyCollection<AudioFolderInventoryEntry> Inventory,
    string? FailureReason = null);

// Describes one proposed move and its evidence so the preview and executor can refer to the same entry.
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

// Groups a verified-input preview and links a reverse plan to its original journaled operation.
public sealed record AudioFolderTransformationPlan(
    Guid PlanId,
    DateTime CreatedAtUtc,
    AudioFolderTransformationTarget Target,
    IReadOnlyCollection<AudioFolderTransformationPlanEntry> Entries,
    Guid? ReverseOfOperationId = null)
{
    public int AcceptedCount => Entries.Count(entry => entry.IsAccepted);

    public int RejectedCount => Entries.Count - AcceptedCount;

    // Resolves the approved ready entries in the order used for execution and its journal.
    public IReadOnlyList<AudioFolderTransformationPlanEntry> ResolveApprovedEntries(
        IReadOnlyCollection<string> approvedEntryIds)
    {
        if (approvedEntryIds.Count == 0)
        {
            throw new InvalidOperationException("Select at least one accepted preview entry.");
        }

        var distinctIds = approvedEntryIds.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (distinctIds.Length != approvedEntryIds.Count)
        {
            throw new InvalidOperationException("Approved preview entry IDs must be unique.");
        }

        var entriesById = Entries.ToDictionary(entry => entry.EntryId, StringComparer.OrdinalIgnoreCase);
        var selected = new List<AudioFolderTransformationPlanEntry>();
        foreach (var entryId in distinctIds)
        {
            if (!entriesById.TryGetValue(entryId, out var entry))
            {
                throw new InvalidOperationException($"Preview entry '{entryId}' is not part of this plan.");
            }

            if (!entry.IsAccepted)
            {
                throw new InvalidOperationException($"Preview entry '{entryId}' was rejected and cannot be executed.");
            }

            selected.Add(entry);
        }

        return selected
            .OrderByDescending(entry => entry.SourcePath.Length)
            .ThenBy(entry => entry.SourcePath, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}

// Records one intended filesystem move and each durable step needed to resume or reconcile it safely.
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

// Keeps the plan, operation state, and entry evidence together across process restarts.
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

// Reports the terminal or deferred result for one approved rename entry.
public sealed record AudioFolderTransformationExecutionEntryResult(
    string EntryId,
    AudioFolderOperationEntryState State,
    string Message);

// Identifies the durable operation and paths that require recovery.
public sealed record AudioFolderRecoveryIssue(Guid OperationId, string SourcePath, string TargetPath, string Reason);

// Summarizes what a journaled rename accomplished and whether a reverse preview is available.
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
