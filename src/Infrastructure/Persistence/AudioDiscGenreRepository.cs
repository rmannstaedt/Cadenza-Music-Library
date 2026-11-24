using System.Data;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Microsoft.EntityFrameworkCore;

namespace Cadenza.Infrastructure.Persistence;

// Commits only genre changes supported by the current scan bindings and catalog identity.
public sealed class AudioDiscGenreRepository(IDbContextFactory<CadenzaDbContext> dbContextFactory)
    : IAudioDiscGenreRepository
{
    public Task<int> ApplyVerifiedGenresAsync(
        IReadOnlyCollection<AudioGenreScanCoverage> coverage,
        IReadOnlyCollection<AudioDiscGenreCandidate> candidates,
        CancellationToken cancellationToken) =>
        DbContextRetryExecutor.ExecuteAsync(dbContextFactory,
            context => ApplyAsync(context, coverage, candidates, cancellationToken), cancellationToken);

    private static async Task<int> ApplyAsync(
        CadenzaDbContext context,
        IReadOnlyCollection<AudioGenreScanCoverage> coverage,
        IReadOnlyCollection<AudioDiscGenreCandidate> candidates,
        CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        await AudioLocationSqlLock.AcquireAsync(context, "Exclusive", cancellationToken);

        var enabledRoots = await context.AudioStorageRoots.AsNoTracking()
            .Where(root => root.IsEnabled).ToArrayAsync(cancellationToken);
        var scansByRoot = coverage.ToDictionary(scan => scan.RootKey, StringComparer.OrdinalIgnoreCase);
        if (enabledRoots.Length != scansByRoot.Count || enabledRoots.Any(root =>
                !scansByRoot.TryGetValue(root.Key, out var scan) || !IsCurrent(root, scan)))
        {
            return 0;
        }

        var candidatesByIndex = candidates.ToDictionary(candidate => candidate.DiscIndex);
        var indexes = candidatesByIndex.Keys.ToArray();
        var folderRows = await context.DiscFolderLocations.AsNoTracking()
            .Where(folder => folder.AudioStorageRoot.IsEnabled
                && folder.Disc != null && folder.Disc.DiscIndex == folder.ObservedDiscIndex
                && indexes.Contains(folder.ObservedDiscIndex)
                && (folder.Status == AudioLocationStatus.Known
                    || (folder.Status == AudioLocationStatus.Missing && folder.SegmentSuffix != null)))
            .Select(folder => new { DiscId = folder.DiscId!.Value, folder.ObservedDiscIndex, folder.Status })
            .ToArrayAsync(cancellationToken);

        // The filepath reconciliation retires proven moved parts. A remaining missing part
        // prevents the genre write until the rest of the split disc can be accounted for.
        var verified = folderRows.GroupBy(folder => folder.DiscId)
            .Where(group => group.All(folder => folder.Status == AudioLocationStatus.Known))
            .Select(group => (DiscId: group.Key, Candidate: candidatesByIndex[group.First().ObservedDiscIndex]))
            .Where(entry => entry.Candidate.SelectedCatalogDiscId is null
                || entry.Candidate.SelectedCatalogDiscId == entry.DiscId)
            .ToDictionary(entry => entry.DiscId, entry => entry.Candidate.Genre);

        var verifiedIds = verified.Keys.ToArray();
        var genres = await context.Tracks.AsNoTracking()
            .Where(track => verifiedIds.Contains(track.DiscId))
            .Select(track => new { track.DiscId, track.Genre })
            .Distinct()
            .ToArrayAsync(cancellationToken);
        var changes = genres.GroupBy(track => track.DiscId)
            .Where(disc => disc.Count() == 1 && disc.First().Genre != verified[disc.Key])
            .ToDictionary(disc => disc.Key, disc => verified[disc.Key]);
        if (changes.Count > 0)
        {
            var changedIds = changes.Keys.ToArray();
            var tracks = await context.Tracks.Where(track => changedIds.Contains(track.DiscId))
                .ToArrayAsync(cancellationToken);
            foreach (var track in tracks)
            {
                track.Genre = changes[track.DiscId];
            }

            await context.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return changes.Count;
    }

    private static bool IsCurrent(AudioStorageRootEntity root, AudioGenreScanCoverage scan) =>
        root.LastSuccessfulScanUtc == scan.CompletedAtUtc
        && root.LastFailedScanUtc is null
        && string.Equals(AudioStorageRootBinding.Normalize(root.RootPath),
            AudioStorageRootBinding.Normalize(scan.RootPath), StringComparison.OrdinalIgnoreCase);
}
