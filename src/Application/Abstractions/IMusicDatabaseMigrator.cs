namespace Cadenza.Application.Abstractions;

// Lets catalog initialization apply the required schema through the configured persistence implementation.
public interface IMusicDatabaseMigrator
{
    // Brings the selected catalog schema to the supported version before use-case reads and writes.
    Task MigrateAsync(CancellationToken cancellationToken = default);
}
