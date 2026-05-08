namespace MusicLibrary.Application.Abstractions;

public interface IMusicDatabaseMigrator
{
    Task MigrateAsync(CancellationToken cancellationToken = default);
}
