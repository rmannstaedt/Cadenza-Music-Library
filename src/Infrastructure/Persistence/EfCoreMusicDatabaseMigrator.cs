using Microsoft.EntityFrameworkCore;
using Cadenza.Application.Abstractions;

namespace Cadenza.Infrastructure.Persistence;

public sealed class EfCoreMusicDatabaseMigrator : IMusicDatabaseMigrator
{
    private readonly IDbContextFactory<CadenzaDbContext> dbContextFactory;

    public EfCoreMusicDatabaseMigrator(IDbContextFactory<CadenzaDbContext> dbContextFactory)
    {
        this.dbContextFactory = dbContextFactory;
    }

    public async Task MigrateAsync(CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.Database.MigrateAsync(cancellationToken);
    }
}
