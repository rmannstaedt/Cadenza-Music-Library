using Microsoft.Data.SqlClient;

namespace Cadenza.Infrastructure.Configuration;

// Makes server-level probes for Database Setup independently of catalog migration.
public static class SqlServerSetupProbe
{
    // Opens a server connection to verify that the supplied login can reach the instance.
    public static async Task TestAsync(string connectionString, CancellationToken cancellationToken = default)
    {
        await using var connection = CreateServerConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
    }

    // Lists database names visible to the selected login for the setup dialog.
    public static async Task<IReadOnlyList<string>> ReadDatabaseNamesAsync(
        string connectionString, CancellationToken cancellationToken = default)
    {
        await using var connection = CreateServerConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT [name] FROM sys.databases WHERE [state] = 0 ORDER BY [name]";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var names = new List<string>();
        while (await reader.ReadAsync(cancellationToken))
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }

    private static SqlConnection CreateServerConnection(string connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString)
        {
            InitialCatalog = "master",
            PersistSecurityInfo = false
        };
        return new SqlConnection(builder.ConnectionString);
    }
}
