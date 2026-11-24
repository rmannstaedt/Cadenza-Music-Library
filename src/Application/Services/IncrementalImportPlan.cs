using Cadenza.Application.Models;
using Cadenza.Domain.Entities;

namespace Cadenza.Application.Services;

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

    public HashSet<int> GetAffectedDiscIndexes() => AddedTracks.Select(track => track.SourceDisc.DiscIndex)
        .Concat(UpdatedTracks.Select(track => track.SourceDisc.DiscIndex))
        .Where(index => !BlockedInventoryDiscIndexes.Contains(index))
        .ToHashSet();

    public void AddInventoryChange(int discIndex, string description, IReadOnlyCollection<CadenzaIncrementalInventoryEffect>? effects = null) =>
        RowChanges.Add(new(CadenzaIncrementalImportChangeKind.Inventory, discIndex, null, description)
        {
            InventoryEffects = effects ?? []
        });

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

    public void AddRepairNotice(int discIndex, int? trackIndex, string reason) =>
        RowChanges.Add(new(CadenzaIncrementalImportChangeKind.RepairIssue, discIndex, trackIndex, reason));

    public Disc? FindExistingDisc(int discIndex)
    {
        return ExistingDiscsByDiscIndex.TryGetValue(discIndex, out var existingDisc)
            ? existingDisc
            : null;
    }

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

    public int NextDiscIndexAfterImportedDiscs()
    {
        var highestDiscIndex = AddedDiscs.Select(disc => disc.Source.DiscIndex)
            .Concat(UpdatedDiscs.Select(disc => disc.Source.DiscIndex))
            .DefaultIfEmpty(0)
            .Max();

        return highestDiscIndex + 1;
    }

    private static bool WasSkipped(CadenzaIncrementalImportChange change) =>
        change.Action is CadenzaIncrementalImportChangeKind.Skip
            or CadenzaIncrementalImportChangeKind.Conflict
            or CadenzaIncrementalImportChangeKind.ManualReview;
}

public sealed record IncrementalDiscImport(
    CadenzaBackupDisc Source,
    DateTime LastModifiedUtc);

public sealed record IncrementalDiscUpdate(
    CadenzaBackupDisc Source,
    Disc ExistingDisc,
    DateTime LastModifiedUtc);

public sealed record IncrementalTrackImport(
    CadenzaBackupDisc SourceDisc,
    CadenzaBackupTrack SourceTrack,
    DateTime LastModifiedUtc);

public sealed record IncrementalTrackUpdate(
    CadenzaBackupDisc SourceDisc,
    CadenzaBackupTrack SourceTrack,
    Track ExistingTrack,
    DateTime LastModifiedUtc)
{
    public IncrementalTrackImport ToImport()
    {
        return new IncrementalTrackImport(
            SourceDisc,
            SourceTrack,
            LastModifiedUtc);
    }
}
