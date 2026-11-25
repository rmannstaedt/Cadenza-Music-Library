using Cadenza.Domain.Entities;
using Cadenza.Application.Services;
using Cadenza.Infrastructure.Persistence;

namespace Cadenza.Infrastructure.Backup;

// Converts an approved incremental plan into tracked EF mutations for the caller's transaction.
internal static class IncrementalCadenzaImportApplier
{
    // Stages disc changes before track changes so a new track can reference its imported or existing parent.
    public static void Apply(
        CadenzaDbContext dbContext,
        IncrementalImportPlan plan)
    {
        var addedDiscsByDiscIndex = new Dictionary<int, Disc>();

        foreach (var addedDisc in plan.AddedDiscs)
        {
            var disc = CadenzaBackupMapper.ToImportedDiscWithoutTracks(
                addedDisc.Source,
                addedDisc.LastModifiedUtc,
                addedDisc.Source.PortableId);
            dbContext.Discs.Add(disc);
            addedDiscsByDiscIndex[addedDisc.Source.DiscIndex] = disc;
        }

        foreach (var updatedDisc in plan.UpdatedDiscs)
        {
            CadenzaBackupMapper.ApplyDiscFields(
                updatedDisc.ExistingDisc,
                updatedDisc.Source,
                updatedDisc.LastModifiedUtc);
        }

        foreach (var addedTrack in plan.AddedTracks)
        {
            var track = CadenzaBackupMapper.ToImportedTrack(
                addedTrack.SourceTrack,
                addedTrack.LastModifiedUtc,
                addedTrack.SourceTrack.PortableId);

            if (addedDiscsByDiscIndex.TryGetValue(addedTrack.SourceDisc.DiscIndex, out var newDisc))
            {
                newDisc.Tracks.Add(track);
                continue;
            }

            var existingDisc = plan.FindExistingDisc(addedTrack.SourceDisc.DiscIndex);

            if (existingDisc is null)
            {
                throw new InvalidDataException(
                    $"The backup contains a new track on disc {addedTrack.SourceDisc.DiscIndex}, but the parent disc was not found.");
            }

            track.DiscId = existingDisc.Id;
            dbContext.Tracks.Add(track);
        }

        foreach (var updatedTrack in plan.UpdatedTracks)
        {
            CadenzaBackupMapper.ApplyTrackFields(
                updatedTrack.ExistingTrack,
                updatedTrack.SourceTrack,
                updatedTrack.LastModifiedUtc);
        }
    }
}
