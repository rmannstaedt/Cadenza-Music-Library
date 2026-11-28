using System.Data;
using Microsoft.EntityFrameworkCore;
using Cadenza.Domain.Entities;

namespace Cadenza.Infrastructure.Persistence;

// Maintains the persisted high-water mark used when assigning new catalog numbers.
internal static class DiscIndexAllocator
{
    // Reserves a catalog number in its own serializable transaction.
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

    // Stages the next assignment inside the caller's transaction so a rolled-back insert leaves the allocator consistent.
    public static async Task<int> StageNextDiscIndexAsync(
        CadenzaDbContext dbContext,
        CancellationToken cancellationToken)
    {
        var catalogState = await GetOrCreateCatalogStateAsync(dbContext, cancellationToken);
        return catalogState.NextDiscIndex++;
    }

    // Computes the replacement catalog's next number from the imported disc set.
    public static int GetNextDiscIndexAfter(IReadOnlyCollection<Disc> discs)
    {
        return discs.Count == 0
            ? 1
            : discs.Max(disc => disc.DiscIndex) + 1;
    }

    // Sets the allocation floor after a full catalog replacement.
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

    // Raises the allocation floor for additive imports while preserving any previously reserved range.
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
