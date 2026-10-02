namespace Cadenza.Application.Models;

public sealed record CadenzaBackupImportResult(
    int AddedDiscCount,
    int UpdatedDiscCount,
    int AddedTrackCount,
    int UpdatedTrackCount,
    int SkippedDiscCount,
    int SkippedTrackCount)
{
    public int AppliedCount => AddedDiscCount + UpdatedDiscCount + AddedTrackCount + UpdatedTrackCount;
}
