namespace Cadenza.Application.Models;

// Reports the applied and skipped catalog changes and any subsequent snapshot publication warning.
public sealed record CadenzaBackupImportResult(
    int AddedDiscCount,
    int UpdatedDiscCount,
    int AddedTrackCount,
    int UpdatedTrackCount,
    int SkippedDiscCount,
    int SkippedTrackCount)
{
    public AudioLocationPublicationResult? Publication { get; init; }
    public int AddedGenreCount { get; init; }

    public int AppliedCount => AddedDiscCount + UpdatedDiscCount + AddedTrackCount + UpdatedTrackCount + AddedGenreCount;
}
