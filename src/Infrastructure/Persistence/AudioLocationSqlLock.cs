using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Cadenza.Infrastructure.Persistence;

// Orders snapshot reads and scan-related writes before they touch any tables.
internal static class AudioLocationSqlLock
{
    private const string Resource = "Cadenza.AudioLocationSnapshot";

    // SQL releases this lock on commit or rollback, including cancelled or retried attempts.
    public static async Task AcquireAsync(
        CadenzaDbContext dbContext,
        string lockMode,
        CancellationToken cancellationToken)
    {
        var result = new SqlParameter("@lockResult", SqlDbType.Int) { Direction = ParameterDirection.Output };
        await dbContext.Database.ExecuteSqlAsync(
            $"""
            EXEC {result} = sys.sp_getapplock
                @Resource = {Resource},
                @LockMode = {lockMode},
                @LockOwner = 'Transaction';
            """,
            cancellationToken);
        if (result.Value is int lockResult && lockResult >= 0)
        {
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (result.Value is -1 or -3)
        {
            throw new TimeoutException("The SQL lock for the filepath snapshot and storage scan was unavailable.");
        }

        throw new InvalidOperationException("SQL Server could not acquire the lock for the filepath snapshot and storage scan.");
    }
}
