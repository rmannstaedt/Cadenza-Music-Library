namespace Cadenza.Application.Filesystem;

// Describes the action a managed-notes preview can approve for a target file.
public enum ManagedNotesPlanDisposition
{
    Create,
    Replace,
    Blocked
}

// Distinguishes a completed write, its failure, and later entries skipped after a failure.
public enum ManagedNotesWriteState
{
    Written,
    Failed,
    NotStarted
}

// Binds a catalog disc to the physical folder selected for generated notes.
public sealed record ManagedNotesTargetSelection(int DiscId, string FolderPath);

// Supplies the catalog entry fields rendered into a managed disc notes document.
public sealed record ManagedNotesCatalogEntry(
    int TrackIndex,
    string Title,
    string? Composer,
    string? Opus,
    string NotesMarkdown);

// Carries the saved disc and track notes before they are rendered to disk.
public sealed record ManagedNotesDocument(
    int DiscId,
    int DiscIndex,
    string DiscTitle,
    string DiscNotesMarkdown,
    IReadOnlyCollection<ManagedNotesCatalogEntry> CatalogEntries);

// Captures target ownership and content hash so preview and execution can agree on what may be replaced.
public sealed record ManagedNotesFileInspection(
    string FolderPath,
    string TargetPath,
    bool FolderExists,
    bool FileExists,
    bool IsManaged,
    string? ContentHash,
    string? FailureReason = null);

// Carries approved content and the expected file evidence for one target in the notes preview.
public sealed record ManagedNotesPlanEntry(
    string EntryId,
    int DiscId,
    int DiscIndex,
    string DiscTitle,
    string FolderPath,
    string TargetPath,
    ManagedNotesPlanDisposition Disposition,
    string Content,
    string? ExpectedExistingHash,
    string? BlockedReason)
{
    public bool IsReady => Disposition is ManagedNotesPlanDisposition.Create or ManagedNotesPlanDisposition.Replace;
}

// Groups per-folder decisions and content for the user to review before writing.
public sealed record ManagedNotesPlan(IReadOnlyCollection<ManagedNotesPlanEntry> Entries)
{
    public int ReadyCount => Entries.Count(entry => entry.IsReady);
    public int BlockedCount => Entries.Count - ReadyCount;
}

// Carries the content and expected previous hash needed for verified publication.
public sealed record ManagedNotesWriteRequest(
    string TargetPath,
    string Content,
    string? ExpectedExistingHash);

// Returns the file store's outcome for one attempted publication.
public sealed record ManagedNotesFileWriteResult(bool Succeeded, string Message);

// Reports the outcome for one preview entry and keeps its identity for the UI.
public sealed record ManagedNotesWriteEntryResult(
    string EntryId,
    ManagedNotesWriteState State,
    string Message);

// Collects per-entry outcomes so the UI can report partial execution accurately.
public sealed record ManagedNotesWriteBatchResult(IReadOnlyCollection<ManagedNotesWriteEntryResult> Entries)
{
    public int WrittenCount => Entries.Count(entry => entry.State == ManagedNotesWriteState.Written);
    public int FailedCount => Entries.Count(entry => entry.State == ManagedNotesWriteState.Failed);
    public int NotStartedCount => Entries.Count(entry => entry.State == ManagedNotesWriteState.NotStarted);
    public string Summary => $"Notes write complete: {WrittenCount} written, {FailedCount} failed, {NotStartedCount} not started";
}

// Defines the names and ownership markers shared by notes publication and folder rename inspection.
public static class ManagedNotesContract
{
    public const string FileName = "Cadenza Notes.md";
    public const string Marker = "<!-- Cadenza managed notes; format-version: 1 -->";
    public const string LegacyFileName = "MusicLibrary Notes.md";
    public const string LegacyMarker = "<!-- MusicLibrary managed notes; format-version: 1 -->";

    // Recognizes both the current and historical managed notes filenames.
    public static bool IsManagedNotesFileName(string fileName) =>
        string.Equals(fileName, FileName, StringComparison.OrdinalIgnoreCase)
        || string.Equals(fileName, LegacyFileName, StringComparison.OrdinalIgnoreCase);

    // Checks the ownership marker used to decide whether an existing file may be managed by Cadenza.
    public static bool HasManagedMarker(string content) =>
        content.StartsWith(Marker, StringComparison.Ordinal)
        || content.StartsWith(LegacyMarker, StringComparison.Ordinal);

    // Identifies generated notes and staging files that should stay outside audio inventory fingerprints.
    public static bool IsManagedNotesInventoryPath(string relativePath) =>
        IsManagedNotesFileName(Path.GetFileName(relativePath))
        || Path.GetFileName(relativePath).StartsWith(".Cadenza Notes.", StringComparison.OrdinalIgnoreCase)
        || Path.GetFileName(relativePath).StartsWith(".MusicLibrary Notes.", StringComparison.OrdinalIgnoreCase);
}
