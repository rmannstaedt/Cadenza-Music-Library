using Microsoft.EntityFrameworkCore;
using MusicLibrary.Application.Models;
using MusicLibrary.Domain.Entities;
using MusicLibrary.Infrastructure.Persistence;

namespace MusicLibrary.Infrastructure.Backup;

internal static class IncrementalMusicLibraryImportPlanner
{
    public static async Task<IncrementalImportPlan> BuildPlanAsync(
        MusicLibraryDbContext dbContext,
        MusicLibraryBackupDocument document,
        CancellationToken cancellationToken)
    {
        var existingDiscs = await dbContext.Discs
            .Include(disc => disc.Tracks)
            .ToDictionaryAsync(disc => disc.DiscIndex, cancellationToken);
        var existingTracks = existingDiscs.Values
            .SelectMany(disc => disc.Tracks.Select(track => new ExistingTrack(disc.DiscIndex, track)))
            .ToDictionary(track => new TrackKey(track.DiscIndex, track.Track.TrackIndex), track => track.Track);
        var plan = new IncrementalImportPlan(document, existingDiscs);
        var seenDiscIndexes = new HashSet<int>();
        var seenTrackKeys = new HashSet<TrackKey>();

        foreach (var sourceDisc in document.Discs)
        {
            var eligibleDisc = TryGetEligibleRow(
                sourceDisc.LastModifiedUtc,
                isDisc: true,
                plan,
                out var sourceDiscLastModified);

            if (eligibleDisc && !seenDiscIndexes.Add(sourceDisc.DiscIndex))
            {
                throw new InvalidDataException($"The backup contains duplicate import disc index {sourceDisc.DiscIndex}.");
            }

            existingDiscs.TryGetValue(sourceDisc.DiscIndex, out var existingDisc);
            var discIsNew = eligibleDisc && existingDisc is null;
            var discIsUpdated = eligibleDisc
                && existingDisc is not null
                && sourceDiscLastModified > MusicLibraryBackupMapper.NormalizeUtc(existingDisc.LastModified);

            if (discIsNew)
            {
                plan.AddedDiscs.Add(new IncrementalDiscImport(sourceDisc, sourceDiscLastModified));
            }
            else if (discIsUpdated)
            {
                plan.UpdatedDiscs.Add(new IncrementalDiscUpdate(sourceDisc, existingDisc!, sourceDiscLastModified));
            }

            foreach (var sourceTrack in sourceDisc.Tracks ?? [])
            {
                var eligibleTrack = TryGetEligibleRow(
                    sourceTrack.LastModifiedUtc,
                    isDisc: false,
                    plan,
                    out var sourceTrackLastModified);

                if (!eligibleTrack)
                {
                    continue;
                }

                if (sourceTrack.TrackIndex < 1)
                {
                    throw new InvalidDataException(
                        $"The backup contains an importable track on disc {sourceDisc.DiscIndex} without a valid track index.");
                }

                var trackKey = new TrackKey(sourceDisc.DiscIndex, sourceTrack.TrackIndex);
                if (!seenTrackKeys.Add(trackKey))
                {
                    throw new InvalidDataException(
                        $"The backup contains duplicate track index {sourceTrack.TrackIndex} on disc {sourceDisc.DiscIndex}.");
                }

                if (!eligibleDisc && existingDisc is null)
                {
                    throw new InvalidDataException(
                        $"The backup contains an importable track on disc {sourceDisc.DiscIndex}, but the parent disc cannot be identified or imported.");
                }

                existingTracks.TryGetValue(trackKey, out var existingTrack);

                if (existingTrack is null)
                {
                    plan.AddedTracks.Add(new IncrementalTrackImport(
                        sourceDisc,
                        sourceTrack,
                        sourceTrackLastModified));
                }
                else if (sourceTrackLastModified > MusicLibraryBackupMapper.NormalizeUtc(existingTrack.LastModified))
                {
                    plan.UpdatedTracks.Add(new IncrementalTrackUpdate(
                        sourceDisc,
                        sourceTrack,
                        existingTrack,
                        sourceTrackLastModified));
                }
                else
                {
                    plan.SkippedTrackCount++;
                }
            }

            if (eligibleDisc && !discIsNew && !discIsUpdated)
            {
                plan.SkippedDiscCount++;
            }
        }

        foreach (var addedDisc in plan.AddedDiscs.ToArray())
        {
            var addedTrackCount = plan.AddedTracks.Count(track => track.SourceDisc.DiscIndex == addedDisc.Source.DiscIndex);

            if (addedTrackCount == 0)
            {
                throw new InvalidDataException(
                    $"The backup contains new disc {addedDisc.Source.DiscIndex}, but no importable tracks for that disc.");
            }
        }

        return plan;
    }

    private static bool TryGetEligibleRow(
        DateTime? lastModified,
        bool isDisc,
        IncrementalImportPlan plan,
        out DateTime rowLastModified)
    {
        rowLastModified = default;

        if (!lastModified.HasValue || lastModified.Value == default)
        {
            if (isDisc)
            {
                plan.SkippedDiscCount++;
            }
            else
            {
                plan.SkippedTrackCount++;
            }

            return false;
        }

        rowLastModified = MusicLibraryBackupMapper.NormalizeUtc(lastModified.Value);
        return true;
    }

    private readonly record struct ExistingTrack(int DiscIndex, Track Track);

    private readonly record struct TrackKey(int DiscIndex, int TrackIndex);
}
