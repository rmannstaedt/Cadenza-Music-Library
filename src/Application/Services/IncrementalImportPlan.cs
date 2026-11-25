using Cadenza.Application.Models;
using Cadenza.Domain.Entities;

namespace Cadenza.Application.Services;

// Carries planned mutations and review evidence between the pure planner, preview, and import transaction.
public sealed class IncrementalImportPlan
{
    internal IncrementalImportPlan(
        CadenzaBackupDocument document,
        IReadOnlyDictionary<int, Disc> existingDiscsByDiscIndex)
    {
        Document = document;
        ExistingDiscsByDiscIndex = existingDiscsByDiscIndex;
    }

    public CadenzaBackupDocument Document { get; }

    public IReadOnlyDictionary<int, Disc> ExistingDiscsByDiscIndex { get; }

    internal List<IncrementalDiscImport> DiscAdditions { get; } = [];

    internal List<IncrementalDiscUpdate> DiscUpdates { get; } = [];

    internal List<IncrementalTrackImport> TrackAdditions { get; } = [];

    internal List<IncrementalTrackUpdate> TrackUpdates { get; } = [];

    internal List<CadenzaIncrementalImportChange> RowChanges { get; } = [];

    internal HashSet<int> BlockedInventoryDiscIndexes { get; } = [];

    public IReadOnlyCollection<IncrementalDiscImport> AddedDiscs => DiscAdditions;
    public IReadOnlyCollection<IncrementalDiscUpdate> UpdatedDiscs => DiscUpdates;
    public IReadOnlyCollection<IncrementalTrackImport> AddedTracks => TrackAdditions;
    public IReadOnlyCollection<IncrementalTrackUpdate> UpdatedTracks => TrackUpdates;
    public IReadOnlyCollection<CadenzaIncrementalImportChange> Changes => RowChanges;

    // Identifies discs whose changed tracks may have corresponding inventory effects.
    public HashSet<int> GetAffectedDiscIndexes() => AddedTracks.Select(track => track.SourceDisc.DiscIndex)
        .Concat(UpdatedTracks.Select(track => track.SourceDisc.DiscIndex))
        .Where(index => !BlockedInventoryDiscIndexes.Contains(index))
        .ToHashSet();

    // Adds a preview item for inventory changes associated with a catalog disc.
    public void AddInventoryChange(int discIndex, string description, IReadOnlyCollection<CadenzaIncrementalInventoryEffect>? effects = null) =>
        RowChanges.Add(new(CadenzaIncrementalImportChangeKind.Inventory, discIndex, null, description)
        {
            InventoryEffects = effects ?? []
        });

    // Attaches before-and-after field evidence to additions and updates displayed in the review.
    public void SetFieldChanges(IReadOnlyDictionary<(int DiscIndex, int? TrackIndex),
        IReadOnlyCollection<CadenzaIncrementalFieldChange>> changes)
    {
        for (var index = 0; index < RowChanges.Count; index++)
        {
            var row = RowChanges[index];
            if (row.Action is CadenzaIncrementalImportChangeKind.Add or CadenzaIncrementalImportChangeKind.Update
                && changes.TryGetValue((row.DiscIndex, row.TrackIndex), out var fields))
            {
                RowChanges[index] = row with { FieldChanges = fields };
            }
        }
    }

    // Adds a repair notice alongside the import action so the owner can review both.
    public void AddRepairNotice(int discIndex, int? trackIndex, string reason) =>
        RowChanges.Add(new(CadenzaIncrementalImportChangeKind.RepairIssue, discIndex, trackIndex, reason));

    public void AddCatalogChange(CadenzaIncrementalImportChangeKind action, string description) =>
        RowChanges.Add(new(action, 0, null, description));

    // Leaves local observations intact when incoming paths for the disc could not be matched safely.
    public void PreserveLocalInventoryFor(int discIndex) => BlockedInventoryDiscIndexes.Add(discIndex);

    // Resolves a retained disc by catalog number when constructing inventory effects.
    public Disc? FindExistingDisc(int discIndex)
    {
        return ExistingDiscsByDiscIndex.TryGetValue(discIndex, out var existingDisc)
            ? existingDisc
            : null;
    }

    // Summarizes the plan in the same added, updated, and skipped counts used by import results.
    public CadenzaBackupImportResult ToResult()
    {
        return new CadenzaBackupImportResult(
            AddedDiscs.Count,
            UpdatedDiscs.Count,
            AddedTracks.Count,
            UpdatedTracks.Count,
            Changes.Count(change => WasSkipped(change) && change.TrackIndex is null),
            Changes.Count(change => WasSkipped(change) && change.TrackIndex.HasValue));
    }

    // Returns the next number implied by imported discs for updating the persisted allocation floor.
    public int NextDiscIndexAfterImportedDiscs()
    {
        var highestDiscIndex = AddedDiscs.Select(disc => disc.Source.DiscIndex)
            .Concat(UpdatedDiscs.Select(disc => disc.Source.DiscIndex))
            .DefaultIfEmpty(0)
            .Max();

        return highestDiscIndex + 1;
    }

    private static bool WasSkipped(CadenzaIncrementalImportChange change) =>
        change.DiscIndex > 0 && change.Action is (CadenzaIncrementalImportChangeKind.Skip
            or CadenzaIncrementalImportChangeKind.Conflict
            or CadenzaIncrementalImportChangeKind.ManualReview);
}

// Carries the source disc and its normalized revision for a planned addition.
public sealed record IncrementalDiscImport(
    CadenzaBackupDisc Source,
    DateTime LastModifiedUtc);

// Pairs the source revision with the existing catalog disc to update.
public sealed record IncrementalDiscUpdate(
    CadenzaBackupDisc Source,
    Disc ExistingDisc,
    DateTime LastModifiedUtc);

// Carries the parent disc and track payload needed for a planned track addition.
public sealed record IncrementalTrackImport(
    CadenzaBackupDisc SourceDisc,
    CadenzaBackupTrack SourceTrack,
    DateTime LastModifiedUtc);

// Pairs a proposed track revision with the persisted track it can update.
public sealed record IncrementalTrackUpdate(
    CadenzaBackupDisc SourceDisc,
    CadenzaBackupTrack SourceTrack,
    Track ExistingTrack,
    DateTime LastModifiedUtc)
{
    // Reuses the source payload shape when applying fields from an approved track update.
    public IncrementalTrackImport ToImport()
    {
        return new IncrementalTrackImport(
            SourceDisc,
            SourceTrack,
            LastModifiedUtc);
    }
}
