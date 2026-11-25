using Cadenza.Infrastructure.Configuration;
using Microsoft.Data.SqlClient;

namespace Cadenza;

// Provides server-specific connection defaults for Database Setup.
internal static class DatabaseConnectionDefaults
{
    // Recognizes the LocalDB endpoint syntax used to distinguish local from network defaults.
    public static bool IsLocalDb(string server) =>
        server.Trim().StartsWith(@"(localdb)\", StringComparison.OrdinalIgnoreCase);

    // Builds the setup defaults with encryption appropriate to the endpoint type.
    public static SqlConnectionStringBuilder ForServer(string server) => new(SqlConnectionSettings.LocalDefault)
    {
        DataSource = server.Trim(),
        Encrypt = IsLocalDb(server) ? SqlConnectionEncryptOption.Optional : SqlConnectionEncryptOption.Mandatory,
        TrustServerCertificate = IsLocalDb(server),
        ConnectTimeout = 15
    };
}
