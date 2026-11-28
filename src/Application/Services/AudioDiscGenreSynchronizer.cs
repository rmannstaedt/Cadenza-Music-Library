using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Domain.Enums;

namespace Cadenza.Application.Services;

// Interprets a batch of physical observations before the repository verifies and applies it.
public sealed class AudioDiscGenreSynchronizer(
    IAudioDiscGenreRepository repository,
    IAudioLocationOperationAdmission operationAdmission)
{
    // Limits a scoped follow-up to discs whose folder disappeared or whose physical genre differs.
    public static IReadOnlyCollection<AudioCatalogDiscIdentity> FindDiscsToVerify(
        AudioLocationSnapshotState beforeRefresh,
        IReadOnlyCollection<AudioLocationScanResult> results,
        IReadOnlyCollection<AudioCatalogDiscIdentity>? selectedDiscs)
    {
        if (results.Count == 0 || results.Any(result => !HasVerifiedRoot(result)))
        {
            return [];
        }

        var observedPartsByRoot = results.ToDictionary(
            result => result.RootKey,
            result => result.DiscLocations.Where(folder => folder.Status == AudioLocationStatus.Known)
                .Select(folder => (folder.ObservedDiscIndex, folder.SegmentSuffix)).ToHashSet(),
            StringComparer.OrdinalIgnoreCase);
        // Keep an already missing path eligible so a later refresh can finish an earlier move.
        var missingDiscIds = beforeRefresh.DiscLocations
            .Where(folder => folder.Status is AudioLocationStatus.Known or AudioLocationStatus.Missing
                && observedPartsByRoot.TryGetValue(folder.RootKey, out var found)
                && !found.Contains((folder.ObservedDiscIndex, folder.SegmentSuffix)))
            .Select(folder => folder.CatalogDiscId).OfType<int>().ToHashSet();
        var foundGenres = FindCandidates(results, selectedDiscs).ToDictionary(
            candidate => candidate.DiscIndex, candidate => candidate.Genre);
        var pendingMoves = beforeRefresh.GenreMoves.Select(move => move.DiscId).ToHashSet();
        var selection = selectedDiscs?.ToHashSet();

        return beforeRefresh.CatalogTracks
            .GroupBy(track => new AudioCatalogDiscIdentity(track.DiscId, track.DiscIndex))
            .Where(disc => (selection is null || selection.Contains(disc.Key))
                && (missingDiscIds.Contains(disc.Key.DiscId)
                    || (foundGenres.TryGetValue(disc.Key.DiscIndex, out var foundGenre)
                        && (pendingMoves.Contains(disc.Key.DiscId) || HasDifferentCatalogGenre(disc, foundGenre)))))
            .Select(disc => disc.Key).ToArray();
    }

    // A null selection represents a full-root scan. The repository checks coverage against current SQL bindings.
    public async Task<AudioDiscGenreApplyResult> SynchronizeAsync(
        IReadOnlyCollection<AudioLocationScanResult> results,
        IReadOnlyCollection<AudioCatalogDiscIdentity>? selectedDiscs,
        CancellationToken cancellationToken)
    {
        if (results.Count == 0 || results.Any(result => !HasVerifiedRoot(result)))
        {
            return AudioDiscGenreApplyResult.NoChanges;
        }

        var candidates = FindCandidates(results, selectedDiscs).ToArray();
        if (candidates.Length == 0)
        {
            return AudioDiscGenreApplyResult.NoChanges;
        }

        var coverage = results.Select(result => new AudioGenreScanCoverage(
            result.RootKey, result.ScannedRootPath!, result.CompletedAtUtc)).ToArray();
        await using var lease = await operationAdmission.AcquireAsync(cancellationToken, waitForAvailability: true);
        return await repository.ApplyVerifiedGenresAsync(Guid.NewGuid(), coverage, candidates, cancellationToken);
    }

    // Requires evidence of a usable complete root before its observations can support a genre move.
    private static bool HasVerifiedRoot(AudioLocationScanResult result) =>
        result.RootEnumerationSucceeded && result.ScannedRootPath is not null
        && result.Issues.All(issue => issue.Status != AudioLocationStatus.Excluded);

    private static bool HasDifferentCatalogGenre(IEnumerable<AudioCatalogTrack> tracks, TrackGenre foundGenre)
    {
        var catalogGenre = GetCatalogGenre(tracks.First());
        return catalogGenre != foundGenre && catalogGenre != TrackGenre.Unassigned
            && tracks.All(track => catalogGenre == GetCatalogGenre(track));
    }

    private static TrackGenre GetCatalogGenre(AudioCatalogTrack track) =>
        track.GenreKey ?? EnumDisplay.ToTrackGenre(track.Genre);

    // Groups observations by disc number and passes only unambiguous destination evidence to the repository.
    private static IEnumerable<AudioDiscGenreCandidate> FindCandidates(
        IReadOnlyCollection<AudioLocationScanResult> results,
        IReadOnlyCollection<AudioCatalogDiscIdentity>? selectedDiscs)
    {
        var selectedIds = selectedDiscs?.ToDictionary(disc => disc.DiscIndex, disc => disc.DiscId);
        var ambiguous = results.SelectMany(result => result.AmbiguousDiscIndexes).ToHashSet();
        var genres = results.ToDictionary(result => result.RootKey, result => result.GenreKey ?? (
            AudioGenreStorageCatalog.TryGetByRootKey(result.RootKey, out var scope)
                && EnumDisplay.TryParseTrackGenre(scope!.GenreFilter, out var genre)
                ? genre
                : TrackGenre.Unknown), StringComparer.OrdinalIgnoreCase);
        var foldersWithAudio = results.SelectMany(result => result.AudioFileLocations)
            .Where(file => file.Status == AudioLocationStatus.Known)
            .Select(file => file.DiscLocation)
            .ToHashSet();
        var discs = results.SelectMany(result => result.DiscLocations)
            .Where(folder => folder.Status == AudioLocationStatus.Known)
            .GroupBy(folder => folder.ObservedDiscIndex);

        foreach (var disc in discs)
        {
            int? selectedDiscId = null;
            if (selectedIds is not null)
            {
                if (!selectedIds.TryGetValue(disc.Key, out var id))
                {
                    continue;
                }

                selectedDiscId = id;
            }

            if (ambiguous.Contains(disc.Key) || disc.Any(folder => !foldersWithAudio.Contains(folder)))
            {
                continue;
            }

            var discGenres = disc.Select(folder => genres[folder.RootKey]).Distinct().Take(2).ToArray();
            if (discGenres.Length == 1 && discGenres[0] != TrackGenre.Unknown)
            {
                yield return new AudioDiscGenreCandidate(disc.Key, discGenres[0], selectedDiscId);
            }
        }
    }
}
