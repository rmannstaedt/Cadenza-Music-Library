namespace MusicLibrary.Application.Models;

public sealed record MusicLibraryBackupImportResult(
    int AddedDiscCount,
    int UpdatedDiscCount,
    int AddedTrackCount,
    int UpdatedTrackCount,
    int SkippedDiscCount,
    int SkippedTrackCount)
{
    public int AppliedCount => AddedDiscCount + UpdatedDiscCount + AddedTrackCount + UpdatedTrackCount;
}
