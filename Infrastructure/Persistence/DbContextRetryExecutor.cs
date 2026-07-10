using Microsoft.EntityFrameworkCore;

namespace MusicLibrary.Infrastructure.Persistence;

internal static class DbContextRetryExecutor
{
    public static async Task ExecuteAsync(
        IDbContextFactory<MusicLibraryDbContext> dbContextFactory,
        Func<MusicLibraryDbContext, Task> operation,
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
        IDbContextFactory<MusicLibraryDbContext> dbContextFactory,
        Func<MusicLibraryDbContext, Task<TResult>> operation,
        CancellationToken cancellationToken)
    {
        await using var strategyContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var executionStrategy = strategyContext.Database.CreateExecutionStrategy();

        return await executionStrategy.ExecuteAsync(async () =>
        {
            await using var attemptContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
            return await operation(attemptContext);
        });
    }
}
