namespace Cadenza.Application.Models;

public sealed record CadenzaBackupImportResult(
    int AddedDiscCount,
    int UpdatedDiscCount,
    int AddedTrackCount,
    int UpdatedTrackCount,
    int SkippedDiscCount,
    int SkippedTrackCount)
{
    public AudioLocationPublicationResult? Publication { get; init; }

    public int AppliedCount => AddedDiscCount + UpdatedDiscCount + AddedTrackCount + UpdatedTrackCount;
}
