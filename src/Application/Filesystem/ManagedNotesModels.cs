namespace Cadenza.Application.Filesystem;

public enum ManagedNotesPlanDisposition
{
    Create,
    Replace,
    Blocked
}

public enum ManagedNotesWriteState
{
    Written,
    Failed,
    NotStarted
}

public sealed record ManagedNotesTargetSelection(int DiscId, string FolderPath);

public sealed record ManagedNotesCatalogEntry(
    int TrackIndex,
    string Title,
    string? Composer,
    string? Opus,
    string NotesMarkdown);

public sealed record ManagedNotesDocument(
    int DiscId,
    int DiscIndex,
    string DiscTitle,
    string DiscNotesMarkdown,
    IReadOnlyCollection<ManagedNotesCatalogEntry> CatalogEntries);

public sealed record ManagedNotesFileInspection(
    string FolderPath,
    string TargetPath,
    bool FolderExists,
    bool FileExists,
    bool IsManaged,
    string? ContentHash,
    string? FailureReason = null);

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

public sealed record ManagedNotesPlan(IReadOnlyCollection<ManagedNotesPlanEntry> Entries)
{
    public int ReadyCount => Entries.Count(entry => entry.IsReady);
    public int BlockedCount => Entries.Count - ReadyCount;
}

public sealed record ManagedNotesWriteRequest(
    string TargetPath,
    string Content,
    string? ExpectedExistingHash);

public sealed record ManagedNotesFileWriteResult(bool Succeeded, string Message);

public sealed record ManagedNotesWriteEntryResult(
    string EntryId,
    ManagedNotesWriteState State,
    string Message);

public sealed record ManagedNotesWriteBatchResult(IReadOnlyCollection<ManagedNotesWriteEntryResult> Entries)
{
    public int WrittenCount => Entries.Count(entry => entry.State == ManagedNotesWriteState.Written);
    public int FailedCount => Entries.Count(entry => entry.State == ManagedNotesWriteState.Failed);
    public int NotStartedCount => Entries.Count(entry => entry.State == ManagedNotesWriteState.NotStarted);
    public string Summary => $"Notes write complete: {WrittenCount} written, {FailedCount} failed, {NotStartedCount} not started";
}

public static class ManagedNotesContract
{
    public const string FileName = "Cadenza Notes.md";
    public const string Marker = "<!-- Cadenza managed notes; format-version: 1 -->";
    public const string LegacyFileName = "MusicLibrary Notes.md";
    public const string LegacyMarker = "<!-- MusicLibrary managed notes; format-version: 1 -->";

    public static bool IsManagedNotesFileName(string fileName) =>
        string.Equals(fileName, FileName, StringComparison.OrdinalIgnoreCase)
        || string.Equals(fileName, LegacyFileName, StringComparison.OrdinalIgnoreCase);

    public static bool HasManagedMarker(string content) =>
        content.StartsWith(Marker, StringComparison.Ordinal)
        || content.StartsWith(LegacyMarker, StringComparison.Ordinal);

    public static bool IsManagedNotesInventoryPath(string relativePath) =>
        IsManagedNotesFileName(Path.GetFileName(relativePath))
        || Path.GetFileName(relativePath).StartsWith(".Cadenza Notes.", StringComparison.OrdinalIgnoreCase)
        || Path.GetFileName(relativePath).StartsWith(".MusicLibrary Notes.", StringComparison.OrdinalIgnoreCase);
}
