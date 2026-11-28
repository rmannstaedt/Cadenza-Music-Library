using System.Data;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Cadenza.Infrastructure.Persistence;

// Rechecks and saves a complete configuration, its source handovers and track assignments as one SQL operation.
public sealed class GenreConfigurationStore(IDbContextFactory<CadenzaDbContext> factory) : IGenreConfigurationStore
{
    public Task<GenreConfigurationInventory> ReadInventoryAsync(CancellationToken cancellationToken) =>
        ReadUnderLockAsync(context => ReadInventoryAsync(context, cancellationToken), cancellationToken);

    public Task<GenreConfigurationReview> ReviewAsync(GenreConfiguration desired, CancellationToken cancellationToken)
    {
        var normalized = GenreConfigurationPlanner.Validate(desired);
        var operationId = Guid.NewGuid();
        return ReadUnderLockAsync(context => PrepareAsync(context, operationId, normalized, cancellationToken), cancellationToken);
    }

    public async Task<GenreCatalogSnapshot> ApplyAsync(GenreConfigurationApproval approved, CancellationToken cancellationToken)
    {
        var review = approved.Review;
        var commitUnconfirmed = false;
        try
        {
            return await DbContextRetryExecutor.ExecuteAsync(factory, async context =>
            {
                await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
                await AudioLocationSqlLock.AcquireAsync(context, "Exclusive", cancellationToken);
                if (await GenreChangeReceipt.IsConfirmedAsync(context, review.OperationId, approved.Signature, cancellationToken))
                {
                    return await GenrePresentationSettings.ReadCatalogAsync(context, cancellationToken);
                }

                commitUnconfirmed = false;
                var current = await PrepareAsync(context, review.OperationId, review.Desired, cancellationToken);
                if (!string.Equals(current.Signature, review.Signature, StringComparison.Ordinal)
                    || GenreConfigurationPlanner.Confirm(current, approved.Reassignments).Signature != approved.Signature)
                {
                    throw new InvalidOperationException("The catalog, sources, or affected tracks have changed. Review the configuration again.");
                }
                if (!current.HasChanges)
                {
                    return current.Saved.Catalog;
                }

                await ApplyConfigurationAsync(context, current, approved, cancellationToken);
                var committed = await GenrePresentationSettings.ReadCatalogAsync(context, cancellationToken);
                commitUnconfirmed = true;
                await transaction.CommitAsync(cancellationToken);
                commitUnconfirmed = false;
                return committed;
            }, cancellationToken);
        }
        catch (Exception) when (commitUnconfirmed)
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            var confirmed = await ReadUnderLockAsync(async context =>
                await GenreChangeReceipt.IsConfirmedAsync(context, review.OperationId, approved.Signature, deadline.Token)
                    ? await GenrePresentationSettings.ReadCatalogAsync(context, deadline.Token) : null, deadline.Token);
            return confirmed ?? throw new InvalidOperationException(
                "The configuration change could not be confirmed. Reopen Manage Genres to check the saved configuration.");
        }
    }

    private Task<T> ReadUnderLockAsync<T>(Func<CadenzaDbContext, Task<T>> read, CancellationToken cancellationToken) =>
        DbContextRetryExecutor.ExecuteAsync(factory, async context =>
        {
            await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            await AudioLocationSqlLock.AcquireAsync(context, "Shared", cancellationToken);
            var result = await read(context);
            await transaction.CommitAsync(cancellationToken);
            return result;
        }, cancellationToken);

    private static async Task<GenreConfigurationInventory> ReadInventoryAsync(
        CadenzaDbContext context, CancellationToken cancellationToken)
    {
        var catalog = await GenrePresentationSettings.ReadCatalogAsync(context, cancellationToken);
        var rows = await GenreSourceRows.Query(context).ToArrayAsync(cancellationToken);
        var bindings = rows.Select(row => new AudioStorageBinding(row.ToModel(), row.Root.IsEnabled)).ToArray();
        return new GenreConfigurationInventory(catalog, Array.AsReadOnly(bindings));
    }

    private static async Task<GenreConfigurationReview> PrepareAsync(CadenzaDbContext context, Guid operationId,
        GenreConfiguration desired, CancellationToken cancellationToken)
    {
        var inventory = await ReadInventoryAsync(context, cancellationToken);
        var affectedGenres = GenreConfigurationPlanner.GetAffectedGenres(inventory.Catalog, desired).ToArray();
        var tracks = affectedGenres.Length == 0 ? [] : await context.Tracks.AsNoTracking()
            .Where(track => affectedGenres.Contains(track.Genre))
            .Select(track => new GenreConfigurationTrack(track.Genre,
                new GenreChangeTrack(track.Id, track.DiscId, track.LastModified, track.Composer, track.PerformedBy)))
            .ToArrayAsync(cancellationToken);
        return GenreConfigurationPlanner.Prepare(operationId, desired, inventory, tracks);
    }

    private static async Task ApplyConfigurationAsync(CadenzaDbContext context, GenreConfigurationReview current,
        GenreConfigurationApproval approved, CancellationToken cancellationToken)
    {
        await ApplyDefinitionsAsync(context, current, cancellationToken);
        var released = current.ReleasedSources.Select(root => root.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var parents = current.Saved.Bindings.Where(binding => binding.IsEnabled && !released.Contains(binding.Root.Key)
                && current.AddedSources.Any(source => AudioSourceTopology.IsInsideOrSame(source.Folder.Path, binding.Root.RootPath)))
            .Select(binding => binding.Root).ToArray();
        await GenreSourceChanges.ApplyAsync(context, current.OperationId, current.ReleasedSources, current.AddedSources, parents,
            approved.Review.Availability, cancellationToken);

        var replacing = approved.Reassignments.Keys.ToArray();
        if (replacing.Length > 0)
        {
            var tracks = await context.Tracks.Where(track => replacing.Contains(track.Genre)).ToArrayAsync(cancellationToken);
            foreach (var track in tracks)
            {
                track.Genre = approved.Reassignments[track.Genre];
            }
        }
        var saved = current.Saved.Catalog;
        var desired = current.Desired;
        var tierNamesChanged = saved.TierLabels != desired.TierLabels;
        var layoutChanged = saved.CustomLayout is { } custom
            ? desired.UseDefaultLayout || !custom.SequenceEqual(desired.Layout)
            : !desired.Layout.SequenceEqual(GenreNavigationLayout.CreateDefault(desired.Genres));
        if (tierNamesChanged || layoutChanged)
        {
            var presentation = await GenrePresentationSettings.GetOrCreateAsync(context, cancellationToken);
            if (tierNamesChanged)
            {
                presentation.SetTierLabels(desired.TierLabels);
            }
            if (layoutChanged)
            {
                presentation.SetNavigation(desired.UseDefaultLayout ? null : desired.Layout);
            }
        }

        context.GenreChangeReceipts.Add(new GenreChangeReceipt { OperationId = current.OperationId, Signature = approved.Signature });
        await MusicIndexTrackPositionStore.SaveCatalogChangesAsync(context, cancellationToken);
    }

    private static async Task ApplyDefinitionsAsync(CadenzaDbContext context, GenreConfigurationReview review,
        CancellationToken cancellationToken)
    {
        var staged = review.Retirements.Select(retirement => retirement.Genre.Key)
            .Concat(review.ChangedGenres.Where(genre => review.Saved.Catalog.FindActive(genre.Key) is { } existing
                && !string.Equals(existing.Name, genre.Name, StringComparison.Ordinal)).Select(genre => genre.Key))
            .ToArray();
        if (staged.Length > 0)
        {
            // Release filtered name ownership first. Final updates can then exchange names within the same transaction.
            await context.Genres.Where(genre => !genre.IsRetired && staged.Contains(genre.Key))
                .ExecuteUpdateAsync(update => update.SetProperty(genre => genre.IsRetired, true), cancellationToken);
        }

        foreach (var definition in review.ChangedGenres)
        {
            if (review.Saved.Catalog.Find(definition.Key) is { } previous)
            {
                context.Genres.Update(definition with { Key = previous.Key });
            }
            else
            {
                context.Genres.Add(definition);
            }
        }
        await context.SaveChangesAsync(cancellationToken);
    }
}
