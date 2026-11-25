using System.Data;
using System.Globalization;
using System.Text.Json;
using Cadenza.Application.Services;
using Cadenza.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Cadenza.Infrastructure.Persistence;

// Maintains derived positions in a transaction with the catalog edits or with a bounded background rebuild.
public sealed class MusicIndexTrackPositionStore(IDbContextFactory<CadenzaDbContext> dbContextFactory)
{
    private const int DiscBatchSize = 128;

    // Finds missing or stale positions and rebuilds a bounded set of discs in each background transaction.
    public async Task RebuildMissingAsync(CultureInfo culture, CancellationToken cancellationToken = default)
    {
        var version = MusicIndexDisplayOrder.CreateVersion(culture);
        var discIds = await DbContextRetryExecutor.ExecuteAsync(dbContextFactory, context => context.Tracks
            .AsNoTracking()
            .Where(track => !context.MusicIndexTrackPositions.Any(position => position.TrackId == track.Id
                && position.DiscId == track.DiscId && position.TrackLastModified == track.LastModified
                && position.OrderVersion == version))
            .Select(track => track.DiscId)
            .Distinct()
            .OrderBy(discId => discId)
            .ToArrayAsync(cancellationToken), cancellationToken).ConfigureAwait(false);

        foreach (var batch in discIds.Chunk(DiscBatchSize))
        {
            await DbContextRetryExecutor.ExecuteAsync(dbContextFactory, async context =>
            {
                await using var transaction = await context.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable, cancellationToken);
                await ReplaceDiscsAsync(context, batch, culture, version, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }, cancellationToken).ConfigureAwait(false);
        }
    }

    // Call inside the catalog write attempt, before it commits, so existing SQL retries replay both writes.
    // Finds the changed discs before saving and updates their derived positions in the caller's transaction.
    internal static async Task SaveCatalogChangesAsync(CadenzaDbContext dbContext, CancellationToken cancellationToken)
    {
        var changedTracks = dbContext.ChangeTracker.Entries<Track>()
            .Where(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .ToArray();
        var touchedDiscs = changedTracks.Where(entry => entry.State != EntityState.Added)
            .Select(entry => entry.Property(track => track.DiscId).OriginalValue)
            .ToHashSet();

        await dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        foreach (var change in changedTracks)
        {
            touchedDiscs.Add(change.Entity.DiscId);
        }

        if (touchedDiscs.Count == 0)
        {
            return;
        }

        var culture = dbContext.MusicIndexOrderCulture;
        var version = MusicIndexDisplayOrder.CreateVersion(culture);
        foreach (var batch in touchedDiscs.Chunk(DiscBatchSize))
        {
            await ReplaceDiscsAsync(dbContext, batch, culture, version, cancellationToken)
                .ConfigureAwait(false);
        }
    }

    // Rebuilds complete disc orders and sends the derived positions to SQL as a batch.
    private static async Task ReplaceDiscsAsync(
        CadenzaDbContext dbContext,
        int[] discIds,
        CultureInfo culture,
        byte[] version,
        CancellationToken cancellationToken)
    {
        // Keep the source revisions and membership stable through the replacement, even with read-committed snapshots.
        var tracks = await dbContext.Tracks
            .FromSqlRaw("SELECT * FROM dbo.Tracks WITH (HOLDLOCK)")
            .AsNoTracking()
            .Where(track => discIds.Contains(track.DiscId))
            .Select(track => new Track
            {
                Id = track.Id,
                DiscId = track.DiscId,
                TrackIndex = track.TrackIndex,
                LastModified = track.LastModified,
                Composer = track.Composer,
                PerformedBy = track.PerformedBy,
                Title = track.Title,
                Opus = track.Opus
            })
            .ToArrayAsync(cancellationToken).ConfigureAwait(false);

        await dbContext.MusicIndexTrackPositions.Where(position => discIds.Contains(position.DiscId))
            .ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        if (tracks.Length == 0)
        {
            return;
        }

        var positions = tracks.GroupBy(track => track.DiscId)
            .SelectMany(disc => MusicIndexDisplayOrder.OrderDiscTracks(disc, culture)
                .Select((track, index) => new
                {
                    TrackId = track.Id,
                    track.DiscId,
                    DisplayPosition = index + 1,
                    TrackLastModified = track.LastModified
                }));
        var rows = JsonSerializer.Serialize(positions);
        await dbContext.Database.ExecuteSqlAsync(
            $"""
            INSERT dbo.MusicIndexTrackPositions (TrackId, DiscId, DisplayPosition, TrackLastModified, OrderVersion)
            SELECT p.TrackId, p.DiscId, p.DisplayPosition, p.TrackLastModified, {version}
            FROM OPENJSON({rows}) WITH (
                TrackId int, DiscId int, DisplayPosition int, TrackLastModified datetime2(7)) AS p;
            """, cancellationToken).ConfigureAwait(false);
    }
}
