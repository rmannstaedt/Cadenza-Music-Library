using Microsoft.EntityFrameworkCore;
using MusicLibrary.Application.Abstractions;

namespace MusicLibrary.Infrastructure.Persistence;

public sealed class EfCoreMusicDatabaseMigrator : IMusicDatabaseMigrator
{
    private readonly IDbContextFactory<MusicLibraryDbContext> dbContextFactory;

    public EfCoreMusicDatabaseMigrator(IDbContextFactory<MusicLibraryDbContext> dbContextFactory)
    {
        this.dbContextFactory = dbContextFactory;
    }

    public async Task MigrateAsync(CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.Database.MigrateAsync(cancellationToken);
    }
}
