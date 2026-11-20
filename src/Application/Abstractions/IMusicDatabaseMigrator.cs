namespace Cadenza.Application.Abstractions;

public interface IMusicDatabaseMigrator
{
    Task MigrateAsync(CancellationToken cancellationToken = default);
}
