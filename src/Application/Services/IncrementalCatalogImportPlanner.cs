using Cadenza.Application.Models;
using Cadenza.Domain.Entities;

namespace Cadenza.Application.Services;

// Plans incremental catalog changes without writing, using portable identities and recency evidence.
public static class IncrementalCatalogImportPlanner
{
    // Classifies each source disc and track, combining identity, timestamp, and reviewed match evidence into one preview.
    public static IncrementalImportPlan Create(
        CadenzaBackupDocument document,
        IReadOnlyCollection<Disc> catalogDiscs,
        IReadOnlySet<CadenzaLegacyImportMatch> confirmedMatches)
    {
        var discsByNumber = catalogDiscs.ToDictionary(disc => disc.DiscIndex);
        var usesPortableIds = document.FormatVersion >= 7;
        var catalog = new CatalogIndexes(catalogDiscs, discsByNumber, usesPortableIds);
        var plan = new IncrementalImportPlan(document, discsByNumber);
        var seenDiscNumbers = new HashSet<int>();
        var seenTrackNumbers = new HashSet<(int DiscIndex, int TrackIndex)>();

        foreach (var sourceDisc in document.Discs)
        {
            var hasDiscTimestamp = TryReadTimestamp(sourceDisc.LastModifiedUtc, out var discTimestamp);
            if (hasDiscTimestamp && !seenDiscNumbers.Add(sourceDisc.DiscIndex))
            {
                throw new InvalidDataException($"The backup contains duplicate import disc index {sourceDisc.DiscIndex}.");
            }

            var target = ResolveDisc(sourceDisc, catalog, plan);
            var discChange = target.BlockingChange
                ?? PlanDisc(sourceDisc, target.Disc, discTimestamp, catalog.UsesPortableIds, confirmedMatches);
            var discChangeIndex = plan.RowChanges.Count;
            plan.RowChanges.Add(discChange);
            var trackAdditionsBeforeDisc = plan.TrackAdditions.Count;
            foreach (var sourceTrack in sourceDisc.Tracks ?? [])
            {
                var hasTrackTimestamp = TryReadTimestamp(sourceTrack.LastModifiedUtc, out var trackTimestamp);
                if (hasTrackTimestamp && (sourceTrack.TrackIndex < 1
                    || !seenTrackNumbers.Add((sourceDisc.DiscIndex, sourceTrack.TrackIndex))))
                {
                    throw new InvalidDataException(
                        $"The backup contains an invalid or duplicate track number {sourceTrack.TrackIndex} on Disc ID {sourceDisc.DiscIndex}.");
                }

                PlanTrack(plan, catalog, sourceDisc, sourceTrack, target, discChange.Action,
                    trackTimestamp, confirmedMatches);
            }

            if (discChange.Action == CadenzaIncrementalImportChangeKind.Update)
            {
                plan.DiscUpdates.Add(new IncrementalDiscUpdate(sourceDisc, target.Disc!, discTimestamp));
            }
            else if (discChange.Action == CadenzaIncrementalImportChangeKind.Add)
            {
                if (plan.TrackAdditions.Count > trackAdditionsBeforeDisc)
                {
                    plan.DiscAdditions.Add(new IncrementalDiscImport(sourceDisc, discTimestamp));
                }
                else if (plan.BlockedInventoryDiscIndexes.Contains(sourceDisc.DiscIndex))
                {
                    plan.RowChanges[discChangeIndex] = discChange with
                    {
                        Action = CadenzaIncrementalImportChangeKind.ManualReview,
                        Description = "Review this new disc manually. All incoming tracks require manual handling or were skipped."
                    };
                }
                else
                {
                    throw new InvalidDataException(
                        $"The backup contains new disc {sourceDisc.DiscIndex}, but no importable tracks for that disc.");
                }
            }
        }

        foreach (var number in plan.BlockedInventoryDiscIndexes.Order())
        {
            plan.AddInventoryChange(number, "Keep the SQL inventory while the structural change or identity conflict is unresolved.");
        }

        return plan;
    }

    // Checks whether the backup disc's portable identity and number still identify the same catalog target.
    private static DiscTarget ResolveDisc(CadenzaBackupDisc source, CatalogIndexes catalog, IncrementalImportPlan plan)
    {
        catalog.DiscsByNumber.TryGetValue(source.DiscIndex, out var occupant);
        if (!catalog.UsesPortableIds)
        {
            return new DiscTarget(occupant, null);
        }

        catalog.DiscsByPortableId.TryGetValue(source.PortableId!.Value, out var match);
        if (match is not null && match.DiscIndex != source.DiscIndex)
        {
            plan.BlockedInventoryDiscIndexes.UnionWith([match.DiscIndex, source.DiscIndex]);
            return new DiscTarget(match, new(CadenzaIncrementalImportChangeKind.ManualReview, source.DiscIndex, null,
                $"'{source.Title}' has Disc ID {match.DiscIndex} in the catalog and {source.DiscIndex} in the backup. Handle the change in the editor."));
        }

        if (occupant is not null && occupant.PortableId != source.PortableId)
        {
            plan.BlockedInventoryDiscIndexes.Add(source.DiscIndex);
            return new DiscTarget(match, new(CadenzaIncrementalImportChangeKind.Conflict, source.DiscIndex, null,
                $"Disc ID {source.DiscIndex} belongs to '{occupant.Title}' in the catalog. The backup disc '{source.Title}' has a different identity."));
        }

        return new DiscTarget(match, null);
    }

    private static CadenzaIncrementalImportChange PlanDisc(
        CadenzaBackupDisc source,
        Disc? existing,
        DateTime timestamp,
        bool usesPortableIds,
        IReadOnlySet<CadenzaLegacyImportMatch> confirmedMatches)
    {
        var index = source.DiscIndex;
        if (timestamp == default || (existing is not null && timestamp <= existing.LastModified))
        {
            return Skip(index, null, timestamp == default
                ? "The backup disc has no modification date."
                : "The catalog disc is as recent or newer.");
        }

        if (existing is null)
        {
            return new(CadenzaIncrementalImportChangeKind.Add, index, null, source.Title);
        }

        var details = $"Update catalog disc '{existing.Title}' using backup disc '{source.Title}'.";
        var match = new CadenzaLegacyImportMatch(index, null, existing.PortableId, null);
        if (!usesPortableIds && !confirmedMatches.Contains(match))
        {
            return Skip(index, null, details + $" Legacy match requires confirmation. Catalog modified {existing.LastModified:u}.", match);
        }

        return new(CadenzaIncrementalImportChangeKind.Update, index, null, details);
    }

    // Matches a track by identity and detects moved or reused track numbers before considering its timestamp.
    private static void PlanTrack(
        IncrementalImportPlan plan,
        CatalogIndexes catalog,
        CadenzaBackupDisc sourceDisc,
        CadenzaBackupTrack sourceTrack,
        DiscTarget target,
        CadenzaIncrementalImportChangeKind discAction,
        DateTime timestamp,
        IReadOnlySet<CadenzaLegacyImportMatch> confirmedMatches)
    {
        var discIndex = sourceDisc.DiscIndex;
        var trackIndex = sourceTrack.TrackIndex;
        catalog.TracksByNumber.TryGetValue((discIndex, trackIndex), out var numberMatch);
        var track = numberMatch?.Track;
        if (catalog.UsesPortableIds)
        {
            catalog.TracksByPortableId.TryGetValue(sourceTrack.PortableId!.Value, out var portableMatch);
            if (portableMatch is not null && portableMatch.Disc.Id != target.Disc?.Id)
            {
                plan.BlockedInventoryDiscIndexes.UnionWith([portableMatch.Disc.DiscIndex, discIndex]);
                var details = $"'{sourceTrack.Title}' is track {portableMatch.Track.TrackIndex} on Disc ID "
                    + $"{portableMatch.Disc.DiscIndex} in the catalog and track {trackIndex} on Disc ID {discIndex} in the backup.";
                if (track is not null && track.PortableId != sourceTrack.PortableId)
                {
                    details += $" The destination number belongs to '{track.Title}' in the catalog.";
                }

                plan.RowChanges.Add(new(CadenzaIncrementalImportChangeKind.ManualReview, discIndex, trackIndex, details));
                return;
            }

            if (track is not null && track.PortableId != sourceTrack.PortableId)
            {
                plan.BlockedInventoryDiscIndexes.Add(discIndex);
                plan.RowChanges.Add(new(CadenzaIncrementalImportChangeKind.Conflict, discIndex, trackIndex,
                    $"The backup track '{sourceTrack.Title}' and catalog track '{track.Title}' have different identities at this number."));
                return;
            }

            track = portableMatch?.Track;
        }

        if (target.BlockingChange is not null)
        {
            plan.RowChanges.Add(Skip(discIndex, trackIndex, "Review the parent disc before importing its tracks."));
            return;
        }

        if (timestamp == default || (track is not null && timestamp <= track.LastModified))
        {
            plan.RowChanges.Add(Skip(discIndex, trackIndex, timestamp == default
                ? "The backup track has no modification date."
                : "The catalog track is as recent or newer."));
            return;
        }

        if (target.Disc is null && discAction != CadenzaIncrementalImportChangeKind.Add)
        {
            throw new InvalidDataException(
                $"The backup contains an importable track on disc {discIndex}, but the parent disc cannot be identified or imported.");
        }

        var detailsForReview = track is null
            ? target.Disc is null
                ? sourceTrack.Title
                : $"Add '{sourceTrack.Title}' by {sourceTrack.Composer} to catalog disc '{target.Disc.Title}'."
            : $"Update catalog track {track.TrackIndex} '{track.Title}' by {track.Composer} "
                + $"using backup track {trackIndex} '{sourceTrack.Title}' by {sourceTrack.Composer}.";
        if (!catalog.UsesPortableIds && target.Disc is not null)
        {
            var match = new CadenzaLegacyImportMatch(discIndex, trackIndex, target.Disc.PortableId, track?.PortableId);
            if (!confirmedMatches.Contains(match))
            {
                plan.RowChanges.Add(Skip(discIndex, trackIndex, detailsForReview + " Legacy match requires confirmation.", match));
                return;
            }
        }

        if (track is null)
        {
            plan.TrackAdditions.Add(new IncrementalTrackImport(sourceDisc, sourceTrack, timestamp));
            plan.RowChanges.Add(new(CadenzaIncrementalImportChangeKind.Add, discIndex, trackIndex, detailsForReview));
        }
        else
        {
            plan.TrackUpdates.Add(new IncrementalTrackUpdate(sourceDisc, sourceTrack, track, timestamp));
            plan.RowChanges.Add(new(CadenzaIncrementalImportChangeKind.Update, discIndex, trackIndex, detailsForReview));
        }
    }

    private static CadenzaIncrementalImportChange Skip(
        int discIndex, int? trackIndex, string description, CadenzaLegacyImportMatch? match = null) =>
        new(CadenzaIncrementalImportChangeKind.Skip, discIndex, trackIndex, description, match);

    private static bool TryReadTimestamp(DateTime? value, out DateTime timestamp)
    {
        timestamp = DateTime.SpecifyKind(value.GetValueOrDefault(), DateTimeKind.Utc);
        return timestamp != default;
    }

    // Carries the matched disc or the reason that applying its backup entry would be unsafe.
    private sealed record DiscTarget(Disc? Disc, CadenzaIncrementalImportChange? BlockingChange);
    // Keeps the track's disc context while resolving identity collisions and moves.
    private sealed record CatalogTrack(Disc Disc, Track Track);

    // Indexes the existing catalog by display numbers and portable identities for the preview.
    private sealed class CatalogIndexes(
        IReadOnlyCollection<Disc> discs,
        IReadOnlyDictionary<int, Disc> discsByNumber,
        bool usesPortableIds)
    {
        public bool UsesPortableIds { get; } = usesPortableIds;
        public IReadOnlyDictionary<int, Disc> DiscsByNumber { get; } = discsByNumber;
        public IReadOnlyDictionary<Guid, Disc> DiscsByPortableId { get; } =
            usesPortableIds ? discs.ToDictionary(disc => disc.PortableId) : new Dictionary<Guid, Disc>();
        public IReadOnlyDictionary<(int, int), CatalogTrack> TracksByNumber { get; } =
            Tracks(discs).ToDictionary(entry => (entry.Disc.DiscIndex, entry.Track.TrackIndex));
        public IReadOnlyDictionary<Guid, CatalogTrack> TracksByPortableId { get; } = usesPortableIds
            ? Tracks(discs).ToDictionary(entry => entry.Track.PortableId)
            : new Dictionary<Guid, CatalogTrack>();

        private static IEnumerable<CatalogTrack> Tracks(IEnumerable<Disc> catalogDiscs) =>
            catalogDiscs.SelectMany(disc => disc.Tracks.Select(track => new CatalogTrack(disc, track)));
    }
}
