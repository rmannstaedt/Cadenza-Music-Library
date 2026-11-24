using System.Data;
using Microsoft.EntityFrameworkCore;
using Cadenza.Domain.Entities;

namespace Cadenza.Infrastructure.Persistence;

internal static class DiscIndexAllocator
{
    public static async Task<int> AllocateNextDiscIndexAsync(
        IDbContextFactory<CadenzaDbContext> dbContextFactory,
        CancellationToken cancellationToken)
    {
        return await DbContextRetryExecutor.ExecuteAsync(
            dbContextFactory,
            async dbContext =>
            {
                await using var transaction = await dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken);

                var nextDiscIndex = await StageNextDiscIndexAsync(dbContext, cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return nextDiscIndex;
            },
            cancellationToken);
    }

    public static async Task<int> StageNextDiscIndexAsync(
        CadenzaDbContext dbContext,
        CancellationToken cancellationToken)
    {
        var catalogState = await GetOrCreateCatalogStateAsync(dbContext, cancellationToken);
        return catalogState.NextDiscIndex++;
    }

    public static int GetNextDiscIndexAfter(IReadOnlyCollection<Disc> discs)
    {
        return discs.Count == 0
            ? 1
            : discs.Max(disc => disc.DiscIndex) + 1;
    }

    public static async Task ResetNextDiscIndexAsync(
        CadenzaDbContext dbContext,
        int nextDiscIndex,
        CancellationToken cancellationToken)
    {
        var catalogState = await dbContext.CatalogStates
            .SingleOrDefaultAsync(state => state.Id == 1, cancellationToken);

        if (catalogState is null)
        {
            await dbContext.CatalogStates.AddAsync(
                new CatalogState
                {
                    Id = 1,
                    NextDiscIndex = nextDiscIndex
                },
                cancellationToken);
            return;
        }

        catalogState.NextDiscIndex = nextDiscIndex;
    }

    public static async Task EnsureNextDiscIndexAtLeastAsync(
        CadenzaDbContext dbContext,
        int minimumNextDiscIndex,
        CancellationToken cancellationToken)
    {
        var catalogState = await GetOrCreateCatalogStateAsync(dbContext, cancellationToken);

        if (catalogState.NextDiscIndex < minimumNextDiscIndex)
        {
            catalogState.NextDiscIndex = minimumNextDiscIndex;
        }
    }

    private static async Task<CatalogState> GetOrCreateCatalogStateAsync(
        CadenzaDbContext dbContext,
        CancellationToken cancellationToken)
    {
        var catalogState = await dbContext.CatalogStates
            .SingleOrDefaultAsync(state => state.Id == 1, cancellationToken);

        if (catalogState is not null)
        {
            return catalogState;
        }

        var highestDiscIndex = await dbContext.Discs
            .Select(disc => (int?)disc.DiscIndex)
            .MaxAsync(cancellationToken);
        catalogState = new CatalogState
        {
            Id = 1,
            NextDiscIndex = (highestDiscIndex ?? 0) + 1
        };
        await dbContext.CatalogStates.AddAsync(catalogState, cancellationToken);
        return catalogState;
    }
}
