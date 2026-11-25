namespace Cadenza.Application.Models;

// Classifies preview entries so the import review can distinguish changes, conflicts, and repair evidence.
public enum CadenzaIncrementalImportChangeKind
{
    Add,
    Update,
    Skip,
    Conflict,
    ManualReview,
    Inventory,
    RepairIssue
}

// Describes whether retained folder or file evidence will be added, kept, or retired.
public enum CadenzaIncrementalInventoryAction
{
    Add,
    Keep,
    Retire
}

// Makes the before and proposed catalog field values visible during review.
public sealed record CadenzaIncrementalFieldChange(string Field, string? PreviousValue, string? ProposedValue);

// Shows the planned change to one retained inventory item alongside the catalog changes.
public sealed record CadenzaIncrementalInventoryEffect(
    CadenzaIncrementalInventoryAction Action,
    string RootKey,
    string RootPath,
    string RelativeFolderPath,
    string? RelativeFilePath,
    string? PreviousStatus,
    string ProposedStatus)
{
    public IReadOnlyCollection<CadenzaIncrementalFieldChange> FieldChanges { get; init; } = [];
}

// Links an ambiguous legacy backup entry to the portable identity explicitly chosen during review.
public sealed record CadenzaLegacyImportMatch(
    int DiscIndex,
    int? TrackIndex,
    Guid CatalogDiscPortableId,
    Guid? CatalogTrackPortableId);

// Associates a preview action and its evidence with one catalog disc or track.
public sealed record CadenzaIncrementalImportChange(
    CadenzaIncrementalImportChangeKind Action,
    int DiscIndex,
    int? TrackIndex,
    string Description,
    CadenzaLegacyImportMatch? LegacyMatch = null)
{
    public IReadOnlyCollection<CadenzaIncrementalFieldChange> FieldChanges { get; init; } = [];

    public IReadOnlyCollection<CadenzaIncrementalInventoryEffect> InventoryEffects { get; init; } = [];
}

// Keeps the reviewed operation identity and changes together until application or another review.
public abstract class CadenzaIncrementalImportApproval(
    Guid operationId,
    CadenzaBackupImportResult summary,
    IReadOnlyList<CadenzaIncrementalImportChange> changes)
{
    public Guid OperationId { get; } = operationId;
    public CadenzaBackupImportResult Summary { get; } = summary;
    public IReadOnlyList<CadenzaIncrementalImportChange> Changes { get; } = changes;
}

// Distinguishes a durable import outcome from an expired approval or an unconfirmed result.
public enum CadenzaIncrementalImportStatus
{
    Committed,
    StalePreview,
    Indeterminate
}

// Carries the result and message appropriate to the approval's durable outcome.
public sealed record CadenzaIncrementalImportOutcome(
    CadenzaIncrementalImportStatus Status,
    CadenzaBackupImportResult? Result = null,
    string? Message = null);
