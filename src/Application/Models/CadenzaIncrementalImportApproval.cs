namespace Cadenza.Application.Models;

public enum CadenzaIncrementalImportChangeKind
{
    Add,
    Update,
    Skip,
    Conflict,
    ManualReview,
    Inventory
}

public sealed record CadenzaLegacyImportMatch(
    int DiscIndex,
    int? TrackIndex,
    Guid CatalogDiscPortableId,
    Guid? CatalogTrackPortableId);

public sealed record CadenzaIncrementalImportChange(
    CadenzaIncrementalImportChangeKind Action,
    int DiscIndex,
    int? TrackIndex,
    string Description,
    CadenzaLegacyImportMatch? LegacyMatch = null);

public abstract class CadenzaIncrementalImportApproval(
    Guid operationId,
    CadenzaBackupImportResult summary,
    IReadOnlyList<CadenzaIncrementalImportChange> changes)
{
    public Guid OperationId { get; } = operationId;
    public CadenzaBackupImportResult Summary { get; } = summary;
    public IReadOnlyList<CadenzaIncrementalImportChange> Changes { get; } = changes;
}

public enum CadenzaIncrementalImportStatus
{
    Committed,
    StalePreview,
    Indeterminate
}

public sealed record CadenzaIncrementalImportOutcome(
    CadenzaIncrementalImportStatus Status,
    CadenzaBackupImportResult? Result = null,
    string? Message = null);
