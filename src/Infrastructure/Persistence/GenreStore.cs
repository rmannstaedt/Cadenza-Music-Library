using System.Data;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Cadenza.Infrastructure.Persistence;

// Uses the same SQL lock as physical reconciliation when genre changes affect catalog tracks and sources.
public sealed class GenreStore(IDbContextFactory<CadenzaDbContext> factory) : IGenreStore
{
    public Task<IReadOnlyList<GenreDefinition>> ReadDefinitionsAsync(CancellationToken cancellationToken) =>
        DbContextRetryExecutor.ExecuteAsync(factory, context => ReadDefinitionsAsync(context, cancellationToken), cancellationToken);

    public Task<GenreChangeState> ReadChangeStateAsync(TrackGenre? key, CancellationToken cancellationToken) =>
        DbContextRetryExecutor.ExecuteAsync(factory, async context =>
        {
            await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            await AudioLocationSqlLock.AcquireAsync(context, "Shared", cancellationToken);
            var state = await ReadStateAsync(context, key, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return state;
        }, cancellationToken);

    public async Task<IReadOnlyList<GenreDefinition>> ApplyAsync(
        GenreChangePreview approved, CancellationToken cancellationToken)
    {
        var commitUnconfirmed = false;
        try
        {
            return await DbContextRetryExecutor.ExecuteAsync(factory, async context =>
            {
                await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
                await AudioLocationSqlLock.AcquireAsync(context, "Exclusive", cancellationToken);
                if (await IsConfirmedAsync(context, approved, cancellationToken))
                {
                    return await ReadDefinitionsAsync(context, cancellationToken);
                }

                commitUnconfirmed = false;
                var key = approved.Request.Definition?.Key;
                var state = await ReadStateAsync(context, key, cancellationToken);
                var current = GenreChangePlanner.Prepare(approved.OperationId, approved.Request, state);
                if (!string.Equals(current.Signature, approved.Signature, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("The affected genre, tracks, or folders have changed. Review the change again.");
                }

                var definition = current.Request.Definition;
                if (definition is not null)
                {
                    if (state.Catalog.Find(definition.Key) is null)
                    {
                        context.Genres.Add(definition);
                    }
                    else
                    {
                        context.Genres.Update(definition);
                    }
                }

                if (definition is { IsRetired: true })
                {
                    await RetireAsync(context, definition.Key, current.Request.ReassignTo!.Value, cancellationToken);
                }
                else if (current.ReleasedSources.Count > 0 || current.AddedSources.Count > 0)
                {
                    await ApplySourcesAsync(context, current, approved.SourceAvailability, cancellationToken);
                }

                context.GenreChangeReceipts.Add(new GenreChangeReceipt
                {
                    OperationId = approved.OperationId,
                    Signature = approved.Signature
                });
                await MusicIndexTrackPositionStore.SaveCatalogChangesAsync(context, cancellationToken);
                var definitions = await ReadDefinitionsAsync(context, cancellationToken);
                commitUnconfirmed = true;
                await transaction.CommitAsync(cancellationToken);
                commitUnconfirmed = false;
                return definitions;
            }, cancellationToken);
        }
        catch (Exception) when (commitUnconfirmed)
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var confirmed = await DbContextRetryExecutor.ExecuteAsync(factory, async context =>
                await IsConfirmedAsync(context, approved, deadline.Token)
                    ? await ReadDefinitionsAsync(context, deadline.Token)
                    : null, deadline.Token);
            return confirmed ?? throw new InvalidOperationException("The genre change could not be confirmed. Review the saved genre before trying again.");
        }
    }

    private static async Task<GenreChangeState> ReadStateAsync(
        CadenzaDbContext context, TrackGenre? key, CancellationToken cancellationToken)
    {
        var definitions = await ReadDefinitionsAsync(context, cancellationToken);
        var tracks = key is { } genre
            ? await context.Tracks.AsNoTracking().Where(track => track.Genre == genre)
                .Select(track => new GenreChangeTrack(track.Id, track.DiscId, track.LastModified, track.Composer, track.PerformedBy))
                .ToArrayAsync(cancellationToken)
            : [];
        var rows = await GenreSourceRows.Query(context, enabledOnly: true).ToArrayAsync(cancellationToken);
        var roots = rows.Select(row => row.ToModel()).ToArray();
        return new GenreChangeState(new GenreCatalogSnapshot(definitions), tracks,
            roots.Where(root => root.GenreKey == key).ToArray(), roots.Where(root => root.GenreKey != key).ToArray());
    }

    private static async Task RetireAsync(
        CadenzaDbContext context, TrackGenre key, TrackGenre replacement, CancellationToken cancellationToken)
    {
        foreach (var track in await context.Tracks.Where(track => track.Genre == key).ToArrayAsync(cancellationToken))
        {
            track.Genre = replacement;
        }

        foreach (var root in await ReadActiveGenreRoots(context, key).ToArrayAsync(cancellationToken))
        {
            root.IsEnabled = false;
        }
    }

    private static IQueryable<AudioStorageRootEntity> ReadActiveGenreRoots(CadenzaDbContext context, TrackGenre key) =>
        from binding in context.GenreSourceBindings
        join root in context.AudioStorageRoots on binding.AudioStorageRootId equals root.Id
        where binding.Genre == key && root.IsEnabled
        select root;

    // A changed path or tier gets a fresh observation identity. The old root remains available to history and recovery.
    private static async Task ApplySourcesAsync(
        CadenzaDbContext context, GenreChangePreview change, GenreSourceAvailabilityCheck? availability,
        CancellationToken cancellationToken)
    {
        var releasedKeys = change.ReleasedSources.Select(source => source.Key).ToArray();
        var released = await context.AudioStorageRoots.Where(root => releasedKeys.Contains(root.Key))
            .ToArrayAsync(cancellationToken);
        var releasedIds = released.Select(root => root.Id).ToArray();
        var bindings = await context.GenreSourceBindings.Where(binding => releasedIds.Contains(binding.AudioStorageRootId))
            .ToArrayAsync(cancellationToken);
        foreach (var root in released)
        {
            root.IsEnabled = false;
        }
        foreach (var binding in bindings)
        {
            binding.LegacyFolderName = null;
        }
        await context.SaveChangesAsync(cancellationToken);

        var added = change.AddedSources.Select((source, index) => new AudioStorageRootEntity
        {
            Key = $"source-{change.OperationId:N}-{index}",
            RootPath = source.Path,
            Role = source.Tier,
            DisplayName = AudioGenreStorageCatalog.GetTierName(source.Tier),
            PreferencePriority = source.Tier switch
            {
                AudioStorageRootRole.Curated => 0,
                AudioStorageRootRole.Secondary => 1,
                _ => 2
            },
            IsEnabled = true,
            // An unreachable root fails before enumeration. A later scan can supersede this observation.
            LastFailedScanUtc = availability?.UnavailablePaths.Contains(source.Path) == true ? availability.CheckedAtUtc : null
        }).ToArray();
        context.AudioStorageRoots.AddRange(added);
        await context.SaveChangesAsync(cancellationToken);
        var overlappingKeys = change.OverlappingSources.Select(source => source.Key).ToArray();
        var retained = await context.AudioStorageRoots.AsNoTracking()
            .Where(root => root.IsEnabled && overlappingKeys.Contains(root.Key)).ToArrayAsync(cancellationToken);
        await NestedSourceObservations.MarkStaleAsync(context, added.Select(root => root.RootPath), retained, cancellationToken);
        if (change.Request.Definition is { } definition)
        {
            context.GenreSourceBindings.AddRange(added.Select(root => new GenreSourceBinding
            {
                AudioStorageRootId = root.Id,
                Genre = definition.Key
            }));
        }
    }

    private static async Task<bool> IsConfirmedAsync(
        CadenzaDbContext context, GenreChangePreview approved, CancellationToken cancellationToken)
    {
        var signature = await context.GenreChangeReceipts.AsNoTracking()
            .Where(receipt => receipt.OperationId == approved.OperationId)
            .Select(receipt => receipt.Signature)
            .SingleOrDefaultAsync(cancellationToken);
        if (signature is not null && !string.Equals(signature, approved.Signature, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The saved genre operation belongs to another review.");
        }

        return signature is not null;
    }

    private static async Task<IReadOnlyList<GenreDefinition>> ReadDefinitionsAsync(
        CadenzaDbContext context, CancellationToken cancellationToken) =>
        await context.Genres.AsNoTracking().ToArrayAsync(cancellationToken);
}
