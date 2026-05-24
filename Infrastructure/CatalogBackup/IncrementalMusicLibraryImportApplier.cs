using MusicLibrary.Domain.Entities;
using MusicLibrary.Infrastructure.Persistence;

namespace MusicLibrary.Infrastructure.Backup;

internal static class IncrementalMusicLibraryImportApplier
{
    public static void Apply(
        MusicLibraryDbContext dbContext,
        IncrementalImportPlan plan)
    {
        var addedDiscsByDiscIndex = new Dictionary<int, Disc>();

        foreach (var addedDisc in plan.AddedDiscs)
        {
            var disc = MusicLibraryBackupMapper.ToImportedDiscWithoutTracks(
                addedDisc.Source,
                addedDisc.LastModifiedUtc);
            dbContext.Discs.Add(disc);
            addedDiscsByDiscIndex[addedDisc.Source.DiscIndex] = disc;
        }

        foreach (var updatedDisc in plan.UpdatedDiscs)
        {
            MusicLibraryBackupMapper.ApplyDiscFields(
                updatedDisc.ExistingDisc,
                updatedDisc.Source,
                updatedDisc.LastModifiedUtc);
        }

        foreach (var addedTrack in plan.AddedTracks)
        {
            var track = MusicLibraryBackupMapper.ToImportedTrack(
                addedTrack.SourceTrack,
                addedTrack.LastModifiedUtc);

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
            MusicLibraryBackupMapper.ApplyTrackFields(
                updatedTrack.ExistingTrack,
                updatedTrack.SourceTrack,
                updatedTrack.LastModifiedUtc);
        }
    }
}
