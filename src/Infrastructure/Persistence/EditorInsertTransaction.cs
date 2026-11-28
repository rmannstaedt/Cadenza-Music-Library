using System.Data;
using Cadenza.Application.Models;
using Microsoft.EntityFrameworkCore;

namespace Cadenza.Infrastructure.Persistence;

// Owns commit verification and retry for editor inserts whose portable IDs can identify a prior success.
internal static class EditorInsertTransaction
{
    // Checks before replay and after an uncertain commit so the editor can safely keep and retry the same draft.
    public static async Task<TEntity> ExecuteAsync<TEntity>(
        IDbContextFactory<CadenzaDbContext> dbContextFactory,
        Func<CadenzaDbContext, CancellationToken, Task<TEntity?>> readCommitted,
        Func<CadenzaDbContext, CancellationToken, Task<TEntity>> stageInsert,
        CancellationToken cancellationToken) where TEntity : class
    {
        var commitUnconfirmed = false;
        try
        {
            return await DbContextRetryExecutor.ExecuteAsync(
                dbContextFactory,
                async dbContext =>
                {
                    await using var transaction = await dbContext.Database.BeginTransactionAsync(
                        IsolationLevel.Serializable, cancellationToken);
                    var committed = await readCommitted(dbContext, cancellationToken);
                    if (committed is not null)
                    {
                        return committed;
                    }

                    // A successful read on a fresh connection rules out a previous commit for this draft.
                    commitUnconfirmed = false;
                    var result = await stageInsert(dbContext, cancellationToken);
                    await MusicIndexTrackPositionStore.SaveCatalogChangesAsync(dbContext, cancellationToken);
                    commitUnconfirmed = true;
                    await transaction.CommitAsync(cancellationToken);
                    commitUnconfirmed = false;
                    return result;
                },
                cancellationToken);
        }
        catch (Exception commitFailure) when (commitUnconfirmed)
        {
            TEntity? committed;
            using var verificationDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try
            {
                committed = await DbContextRetryExecutor.ExecuteAsync(
                    dbContextFactory,
                    dbContext => readCommitted(dbContext, verificationDeadline.Token),
                    verificationDeadline.Token);
            }
            catch (Exception verificationFailure)
            {
                throw new CadenzaEditorInsertUnconfirmedException(
                    new AggregateException(commitFailure, verificationFailure));
            }

            if (committed is not null)
            {
                return committed;
            }

            throw;
        }
    }
}
