using Cadenza.Application.Models;

namespace Cadenza.Infrastructure.Persistence;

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

    public CadenzaBackupImportResult ToResult() =>
        new(AddedDiscCount, UpdatedDiscCount, AddedTrackCount, UpdatedTrackCount, SkippedDiscCount, SkippedTrackCount);
}
