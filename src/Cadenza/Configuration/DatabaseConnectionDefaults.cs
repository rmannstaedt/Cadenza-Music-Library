using Cadenza.Infrastructure.Configuration;
using Microsoft.Data.SqlClient;

namespace Cadenza;

internal static class DatabaseConnectionDefaults
{
    public static bool IsLocalDb(string server) =>
        server.Trim().StartsWith(@"(localdb)\", StringComparison.OrdinalIgnoreCase);

    public static SqlConnectionStringBuilder ForServer(string server) => new(SqlConnectionSettings.LocalDefault)
    {
        DataSource = server.Trim(),
        Encrypt = IsLocalDb(server) ? SqlConnectionEncryptOption.Optional : SqlConnectionEncryptOption.Mandatory,
        TrustServerCertificate = IsLocalDb(server),
        ConnectTimeout = 15
    };
}
