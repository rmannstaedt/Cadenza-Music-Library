using Microsoft.Data.SqlClient;

namespace Cadenza.Infrastructure.Configuration;

public static class SqlServerSetupProbe
{
    public static async Task TestAsync(string connectionString)
    {
        await using var connection = CreateServerConnection(connectionString);
        await connection.OpenAsync();
    }

    public static async Task<IReadOnlyList<string>> ReadDatabaseNamesAsync(string connectionString)
    {
        await using var connection = CreateServerConnection(connectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT [name] FROM sys.databases WHERE [state] = 0 ORDER BY [name]";
        await using var reader = await command.ExecuteReaderAsync();

        var names = new List<string>();
        while (await reader.ReadAsync())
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
