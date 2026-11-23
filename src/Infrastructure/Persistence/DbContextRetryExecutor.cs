using Microsoft.EntityFrameworkCore;

namespace Cadenza.Infrastructure.Persistence;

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
