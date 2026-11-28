using Cadenza.Application.Models;

namespace Cadenza.Infrastructure.Persistence;

// Keeps the approval signature and imported counts used to confirm an earlier incremental commit.
internal sealed class IncrementalImportReceipt
{
    public Guid OperationId { get; init; }
    public string PlanSignature { get; init; } = string.Empty;
    public int AddedDiscCount { get; init; }
    public int UpdatedDiscCount { get; init; }
    public int AddedTrackCount { get; init; }
    public int UpdatedTrackCount { get; init; }
    public int SkippedDiscCount { get; init; }
    public int SkippedTrackCount { get; init; }
    public int AddedGenreCount { get; init; }

    // Returns the durable counts when the importer has already committed the reviewed operation.
    public CadenzaBackupImportResult ToResult() =>
        new(AddedDiscCount, UpdatedDiscCount, AddedTrackCount, UpdatedTrackCount, SkippedDiscCount, SkippedTrackCount)
        {
            AddedGenreCount = AddedGenreCount
        };
}
