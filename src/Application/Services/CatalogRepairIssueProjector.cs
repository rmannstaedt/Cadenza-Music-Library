using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Domain.Entities;

namespace Cadenza.Application.Services;

// Turns captured catalog metadata and pending move evidence into the repair issues shared by views.
public static class CatalogRepairIssueProjector
{
    // Keeps restored evidence first and adds current metadata and destination issues in snapshot order.
    public static IReadOnlyCollection<CatalogRepairIssue> Project(
        IReadOnlyCollection<CatalogRepairIssue> restoredIssues,
        IReadOnlyCollection<CatalogSnapshotTrack> tracks,
        IReadOnlyCollection<Disc> discCandidates,
        IReadOnlyCollection<AudioGenreMoveEvidence> moves,
        GenreCatalogSnapshot? catalog = null)
    {
        catalog ??= GenreCatalogSnapshot.Default;
        var metadataIssues = new List<CatalogRepairIssue>(restoredIssues);
        foreach (var track in tracks)
        {
            foreach (var reason in CatalogRepairRules.GetTrackProblems(
                track.Title, track.Genre, track.Composer, track.PerformedBy, catalog))
            {
                metadataIssues.Add(new CatalogRepairIssue(reason, track.DiscIndex, track.TrackIndex,
                    catalog.FindActive(track.Genre)?.Name, DiscId: track.DiscId, TrackId: track.TrackId));
            }
        }

        foreach (var disc in discCandidates)
        {
            metadataIssues.AddRange(ProjectDiscIssues(disc));
        }

        return metadataIssues.Distinct().Concat(ProjectGenreMoveIssues(moves, tracks, catalog)).ToArray();
    }

    // Projects disc metadata problems consistently for native restore and committed snapshot reads.
    public static IEnumerable<CatalogRepairIssue> ProjectDiscIssues(Disc disc) =>
        CatalogRepairRules.GetDiscProblems(disc).Select(reason =>
            new CatalogRepairIssue(reason, disc.DiscIndex, DiscId: disc.Id == 0 ? null : disc.Id));

    // Reports blocking tracks in the destination genre or asks for a new scan after their data is repaired.
    private static IEnumerable<CatalogRepairIssue> ProjectGenreMoveIssues(
        IReadOnlyCollection<AudioGenreMoveEvidence> moves,
        IReadOnlyCollection<CatalogSnapshotTrack> tracks,
        GenreCatalogSnapshot catalog)
    {
        if (moves.Count == 0)
        {
            yield break;
        }

        var tracksByDisc = tracks.ToLookup(track => track.DiscId);
        foreach (var move in moves)
        {
            if (catalog.FindActive(move.DestinationGenre) is not { } genre)
            {
                continue;
            }

            var folder = move.Folders.FirstOrDefault();
            var destination = genre.Name;
            var reported = false;
            foreach (var track in tracksByDisc[move.DiscId].Where(track =>
                CatalogRepairRules.GetGenreProblem(move.DestinationGenre, track.Composer, track.PerformedBy, catalog) is not null))
            {
                reported = true;
                yield return new CatalogRepairIssue($"{destination} requires a composer or performer for this track.",
                    move.DiscIndex, track.TrackIndex, destination, folder?.RootKey, folder?.RelativeFolderPath,
                    move.DiscId, track.TrackId, IsGenreMove: true);
            }

            if (!reported)
            {
                yield return new CatalogRepairIssue($"Refresh the audio folders to verify the move to {destination}.",
                    move.DiscIndex, Genre: destination, RootKey: folder?.RootKey, RelativePath: folder?.RelativeFolderPath,
                    DiscId: move.DiscId, IsGenreMove: true);
            }
        }
    }
}
