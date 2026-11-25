using Microsoft.EntityFrameworkCore;

namespace Cadenza.Infrastructure.Persistence;

// Runs explicit EF execution-strategy attempts with a fresh context for each retry.
internal static class DbContextRetryExecutor
{
    public static async Task ExecuteAsync(
        IDbContextFactory<CadenzaDbContext> dbContextFactory,
        Func<CadenzaDbContext, Task> operation,
        CancellationToken cancellationToken)
    {
        await ExecuteAsync<object?>(
            dbContextFactory,
            async dbContext =>
            {
                await operation(dbContext);
                return null;
            },
            cancellationToken);
    }

    // Gets the provider strategy from one context and creates a new context inside every write or read attempt.
    public static async Task<TResult> ExecuteAsync<TResult>(
        IDbContextFactory<CadenzaDbContext> dbContextFactory,
        Func<CadenzaDbContext, Task<TResult>> operation,
        CancellationToken cancellationToken)
    {
        await using var strategyContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var executionStrategy = strategyContext.Database.CreateExecutionStrategy();

        return await executionStrategy.ExecuteAsync(async token =>
        {
            await using var attemptContext = await dbContextFactory.CreateDbContextAsync(token);
            return await operation(attemptContext);
        }, cancellationToken);
    }
}
