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

    public Task<GenreCatalogSnapshot> ReadCatalogAsync(CancellationToken cancellationToken) =>
        DbContextRetryExecutor.ExecuteAsync(factory, async context =>
        {
            await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            await AudioLocationSqlLock.AcquireAsync(context, "Shared", cancellationToken);
            var catalog = await GenrePresentationSettings.ReadCatalogAsync(context, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return catalog;
        }, cancellationToken);

    public Task<GenreCatalogSnapshot> SetTierLabelsAsync(
        AudioTierLabels expected, AudioTierLabels desired, CancellationToken cancellationToken) =>
        EditPresentationAsync(saved =>
        {
            var labels = desired.Validate();
            if (saved.TierLabels != labels && saved.TierLabels != expected)
            {
                throw new InvalidOperationException("The tier names have changed. Reopen Manage Genres and review the names again.");
            }
            return saved.WithTierLabels(labels);
        }, cancellationToken);

    public Task<GenreCatalogSnapshot> SetNavigationAsync(IReadOnlyList<GenreNavigationEntry> expected,
        IReadOnlyList<GenreNavigationEntry> desired, CancellationToken cancellationToken) =>
        EditPresentationAsync(saved =>
        {
            if (!saved.NavigationLayout.SequenceEqual(desired) && !saved.NavigationLayout.SequenceEqual(expected))
            {
                throw new InvalidOperationException("The navigation order has changed. Reopen Manage Genres and review the order again.");
            }
            return saved.WithNavigation(GenreNavigationLayout.Validate(desired, saved.Active));
        }, cancellationToken);

    private Task<GenreCatalogSnapshot> EditPresentationAsync(
        Func<GenreCatalogSnapshot, GenreCatalogSnapshot> approve, CancellationToken cancellationToken) =>
        DbContextRetryExecutor.ExecuteAsync(factory, async context =>
        {
            await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            await AudioLocationSqlLock.AcquireAsync(context, "Exclusive", cancellationToken);
            var row = await context.GenrePresentation
                .SingleOrDefaultAsync(settings => settings.Id == GenrePresentationSettings.SingletonId, cancellationToken);
            var definitions = await ReadDefinitionsAsync(context, cancellationToken);
            var saved = new GenreCatalogSnapshot(definitions, row?.TierLabels, row?.NavigationLayout);
            var desired = approve(saved);
            if (row is null)
            {
                row = new GenrePresentationSettings();
                context.GenrePresentation.Add(row);
            }
            row.SetTierLabels(desired.TierLabels);
            row.SetNavigation(desired.CustomLayout);
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return desired;
        }, cancellationToken);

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
                if (await GenreChangeReceipt.IsConfirmedAsync(context, approved.OperationId, approved.Signature, cancellationToken))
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
                    if (definition.IsRetired != state.Catalog.Find(definition.Key)?.IsRetired)
                    {
                        var presentation = await context.GenrePresentation.FindAsync(
                            [GenrePresentationSettings.SingletonId], cancellationToken);
                        if (presentation?.NavigationLayout is { } layout)
                        {
                            var definitionsAfterEdit = state.Catalog.Definitions.Where(genre => genre.Key != definition.Key).Append(definition);
                            presentation.SetNavigation(GenreNavigationLayout.Fit(layout, definitionsAfterEdit));
                        }
                    }
                }

                if (definition is { IsRetired: true })
                {
                    await RetireAsync(context, definition.Key, current.Request.ReassignTo!.Value, cancellationToken);
                }
                else if (current.ReleasedSources.Count > 0 || current.AddedSources.Count > 0)
                {
                    var additions = current.AddedSources.Select(source => new GenreConfigurationSource(definition?.Key, source)).ToArray();
                    await GenreSourceChanges.ApplyAsync(context, current.OperationId, current.ReleasedSources, additions,
                        current.OverlappingSources, approved.SourceAvailability, cancellationToken);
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
                await GenreChangeReceipt.IsConfirmedAsync(context, approved.OperationId, approved.Signature, deadline.Token)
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

    private static async Task<IReadOnlyList<GenreDefinition>> ReadDefinitionsAsync(
        CadenzaDbContext context, CancellationToken cancellationToken) =>
        await context.Genres.AsNoTracking().ToArrayAsync(cancellationToken);
}
