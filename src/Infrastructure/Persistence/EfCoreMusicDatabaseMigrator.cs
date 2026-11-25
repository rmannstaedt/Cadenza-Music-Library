using Microsoft.EntityFrameworkCore;
using Cadenza.Application.Abstractions;

namespace Cadenza.Infrastructure.Persistence;

// Applies EF schema upgrades only after the configured profile and operation lease admit the writer.
public sealed class EfCoreMusicDatabaseMigrator : IMusicDatabaseMigrator
{
    private readonly IDbContextFactory<CadenzaDbContext> dbContextFactory;
    private readonly ICatalogWriterAdmission writerAdmission;
    private readonly IAudioLocationOperationAdmission operationAdmission;

    // Connects schema upgrades to writer identity and the shared location operation lease.
    public EfCoreMusicDatabaseMigrator(
        IDbContextFactory<CadenzaDbContext> dbContextFactory,
        ICatalogWriterAdmission writerAdmission,
        IAudioLocationOperationAdmission operationAdmission)
    {
        this.dbContextFactory = dbContextFactory;
        this.writerAdmission = writerAdmission;
        this.operationAdmission = operationAdmission;
    }

    // Verifies the catalog writer and serializes migration against filepath operations.
    public async Task MigrateAsync(CancellationToken cancellationToken = default)
    {
        await writerAdmission.ClaimOrVerifyAsync(cancellationToken);
        // The schema has to exist before the admission policy can read the journal.
        await using var lease = await operationAdmission.AcquireAsync(
            cancellationToken, waitForAvailability: true, allowIncompleteJournal: true);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var needsFreshSourceSetup = await DbContextRetryExecutor.ExecuteAsync(dbContextFactory,
            context => AudioSourceAdoptionStore.RecordOriginAsync(context, cancellationToken), cancellationToken);
        await dbContext.Database.MigrateAsync(cancellationToken);
        if (needsFreshSourceSetup)
        {
            await DbContextRetryExecutor.ExecuteAsync(dbContextFactory,
                context => AudioSourceAdoptionStore.CompleteFreshCatalogAsync(context, cancellationToken), cancellationToken);
        }
    }
}
