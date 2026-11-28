using System.Data;
using System.Text.Json;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Cadenza.Infrastructure.Persistence;

// Commits only genre changes supported by the current scan bindings and catalog identity.
public sealed class AudioDiscGenreRepository(IDbContextFactory<CadenzaDbContext> dbContextFactory)
    : IAudioDiscGenreRepository
{
    // Revalidates current placement under the SQL lock and records the genre change or repair with a retry receipt.
    public async Task<AudioDiscGenreApplyResult> ApplyVerifiedGenresAsync(
        Guid batchId,
        IReadOnlyCollection<AudioGenreScanCoverage> coverage,
        IReadOnlyCollection<AudioDiscGenreCandidate> candidates,
        CancellationToken cancellationToken)
    {
        var changedAt = DateTime.UtcNow;
        var commitUnconfirmed = false;
        try
        {
            return await DbContextRetryExecutor.ExecuteAsync(dbContextFactory, async context =>
            {
                await using var transaction = await context.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable, cancellationToken);
                await AudioLocationSqlLock.AcquireAsync(context, "Exclusive", cancellationToken);
                var persisted = await ReadOutcomeAsync(context, batchId, cancellationToken);
                if (persisted is not null)
                {
                    return persisted;
                }

                commitUnconfirmed = false;
                var outcome = await StageVerifiedChangesAsync(context, coverage, candidates, changedAt, cancellationToken);
                if (!context.ChangeTracker.HasChanges())
                {
                    return outcome;
                }

                context.AudioGenreBatchReceipts.Add(new AudioGenreBatchReceipt
                {
                    BatchId = batchId,
                    OutcomeJson = JsonSerializer.Serialize(outcome)
                });
                context.PreserveSuppliedLastModified = true;
                await MusicIndexTrackPositionStore.SaveCatalogChangesAsync(context, cancellationToken);
                commitUnconfirmed = true;
                await transaction.CommitAsync(cancellationToken);
                commitUnconfirmed = false;
                return outcome;
            }, cancellationToken);
        }
        catch (Exception) when (commitUnconfirmed)
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            AudioDiscGenreApplyResult? confirmed;
            try
            {
                confirmed = await DbContextRetryExecutor.ExecuteAsync(dbContextFactory,
                    context => ReadOutcomeAsync(context, batchId, deadline.Token), deadline.Token);
            }
            catch (Exception)
            {
                return new AudioDiscGenreApplyResult([], [],
                    "Cadenza could not confirm the genre changes from this scan.");
            }

            if (confirmed is not null)
            {
                return confirmed;
            }

            throw;
        }
    }

    private static async Task<AudioDiscGenreApplyResult?> ReadOutcomeAsync(
        CadenzaDbContext context, Guid batchId, CancellationToken cancellationToken)
    {
        var json = await context.AudioGenreBatchReceipts.AsNoTracking()
            .Where(receipt => receipt.BatchId == batchId).Select(receipt => receipt.OutcomeJson)
            .SingleOrDefaultAsync(cancellationToken);
        return json is null ? null : JsonSerializer.Deserialize<AudioDiscGenreApplyResult>(json)
            ?? throw new InvalidDataException("The saved genre scan outcome is unreadable.");
    }

    // Stages changes only when the binding, scan coverage, current placement, and catalog metadata still support them.
    private static async Task<AudioDiscGenreApplyResult> StageVerifiedChangesAsync(
        CadenzaDbContext context,
        IReadOnlyCollection<AudioGenreScanCoverage> coverage,
        IReadOnlyCollection<AudioDiscGenreCandidate> candidates,
        DateTime changedAt,
        CancellationToken cancellationToken)
    {
        var enabledSources = await GenreSourceRows.Query(context, enabledOnly: true).ToArrayAsync(cancellationToken);
        var enabledRoots = enabledSources.Select(source => source.Root).ToArray();
        var rootGenres = enabledSources.ToDictionary(source => source.Root.Key,
            source => source.ToModel().GenreKey, StringComparer.OrdinalIgnoreCase);
        var scansByRoot = coverage.ToDictionary(scan => scan.RootKey, StringComparer.OrdinalIgnoreCase);
        if (enabledRoots.Length != scansByRoot.Count || enabledRoots.Any(root =>
                !scansByRoot.TryGetValue(root.Key, out var scan) || !IsCurrent(root, scan)))
        {
            return AudioDiscGenreApplyResult.NoChanges;
        }

        var candidatesByIndex = candidates.ToDictionary(candidate => candidate.DiscIndex);
        var indexes = candidatesByIndex.Keys.ToArray();
        var folders = await context.DiscFolderLocations.AsNoTracking()
            .Where(folder => folder.AudioStorageRoot.IsEnabled
                && folder.Disc != null && folder.Disc.DiscIndex == folder.ObservedDiscIndex
                && EF.Parameter(indexes).Contains(folder.ObservedDiscIndex)
                && (folder.Status == AudioLocationStatus.Known
                    || (folder.Status == AudioLocationStatus.Missing && folder.SegmentSuffix != null)))
            .Select(folder => new GenreFolderRow(folder.DiscId!.Value, folder.ObservedDiscIndex, folder.Status,
                folder.AudioStorageRoot.Key, folder.AudioStorageRoot.RootPath, folder.RelativeFolderPath,
                folder.AudioFiles.Any(file => file.Status == AudioLocationStatus.Known)))
            .ToArrayAsync(cancellationToken);

        // An unaccounted-for split part still prevents replacing the saved genre.
        var verified = folders.GroupBy(folder => folder.DiscId)
            .Where(group => IsVerifiedPlacement(group, candidatesByIndex[group.First().DiscIndex], rootGenres))
            .ToDictionary(group => group.Key, group => group.ToArray());
        if (verified.Count == 0)
        {
            return AudioDiscGenreApplyResult.NoChanges;
        }

        var discIds = verified.Keys.ToArray();
        var tracks = await context.Tracks.Where(track => EF.Parameter(discIds).Contains(track.DiscId))
            .ToArrayAsync(cancellationToken);
        var previousIssues = await context.AudioGenreMoveIssues.Where(issue => EF.Parameter(discIds).Contains(issue.DiscId))
            .ToDictionaryAsync(issue => issue.DiscId, cancellationToken);
        var genres = new GenreCatalogSnapshot(await context.Genres.AsNoTracking().ToArrayAsync(cancellationToken));
        var updated = new List<int>();
        var blocked = new List<int>();
        foreach (var disc in tracks.GroupBy(track => track.DiscId).OrderBy(group => group.Key))
        {
            var oldGenre = disc.First().Genre;
            if (oldGenre == TrackGenre.Unassigned || disc.Any(track => track.Genre != oldGenre))
            {
                continue;
            }

            var placement = verified[disc.Key];
            var destination = candidatesByIndex[placement[0].DiscIndex].Genre;
            if (genres.FindActive(destination) is null)
            {
                continue;
            }

            var previous = previousIssues.GetValueOrDefault(disc.Key);
            if (destination != oldGenre && disc.Any(track =>
                CatalogRepairRules.GetGenreProblem(destination, track.Composer, track.PerformedBy, genres) is not null))
            {
                StageRepairIssue(context, disc.Key, destination, placement, previous);
                blocked.Add(disc.Key);
                continue;
            }

            if (previous is not null)
            {
                context.AudioGenreMoveIssues.Remove(previous);
            }
            if (destination == oldGenre)
            {
                continue;
            }

            foreach (var track in disc)
            {
                track.Genre = destination;
                track.LastModified = CadenzaDbContext.GetNextLastModified(changedAt, track.LastModified);
            }
            updated.Add(disc.Key);
        }

        return new AudioDiscGenreApplyResult(updated.ToArray(), blocked.ToArray());
    }

    private static void StageRepairIssue(
        CadenzaDbContext context, int discId, TrackGenre destination, GenreFolderRow[] placement, AudioGenreMoveIssue? previous)
    {
        var folders = placement.OrderBy(folder => folder.RootKey, StringComparer.OrdinalIgnoreCase)
            .ThenBy(folder => folder.RelativePath, StringComparer.OrdinalIgnoreCase)
            .Select(folder => new AudioGenreMoveFolder(folder.RootKey, folder.RootPath, folder.RelativePath));
        var issue = previous ?? new AudioGenreMoveIssue { DiscId = discId };
        issue.DestinationGenre = destination;
        issue.FoldersJson = JsonSerializer.Serialize(folders);
        if (previous is null)
        {
            context.AudioGenreMoveIssues.Add(issue);
        }
    }

    // Requires the current active placement to agree with the candidate and contain usable audio evidence.
    private static bool IsVerifiedPlacement(
        IEnumerable<GenreFolderRow> folders, AudioDiscGenreCandidate candidate,
        IReadOnlyDictionary<string, TrackGenre?> rootGenres) =>
        folders.All(folder =>
            folder.Status == AudioLocationStatus.Known && folder.HasAudio
            && (!candidate.SelectedCatalogDiscId.HasValue || candidate.SelectedCatalogDiscId == folder.DiscId)
            && rootGenres.GetValueOrDefault(folder.RootKey) == candidate.Genre);

    private static bool IsCurrent(AudioStorageRootEntity root, AudioGenreScanCoverage scan) =>
        root.LastSuccessfulScanUtc == scan.CompletedAtUtc
        && root.LastFailedScanUtc is null
        && string.Equals(AudioStorageRootBinding.Normalize(root.RootPath),
            AudioStorageRootBinding.Normalize(scan.RootPath), StringComparison.OrdinalIgnoreCase);

    // Carries the database evidence for checking a disc's current placement during a verified genre move.
    private sealed record GenreFolderRow(
        int DiscId, int DiscIndex, AudioLocationStatus Status, string RootKey, string RootPath, string RelativePath, bool HasAudio);
}
