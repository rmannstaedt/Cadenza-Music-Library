using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace Cadenza.Infrastructure.Configuration;

// Lets connection settings protect SQL credentials through a user-scoped platform mechanism.
internal interface ISqlPasswordProtector
{
    // Protects the password for the supplied connection identity before settings are persisted.
    string Protect(SqlConnectionStringBuilder connection);
    // Resolves the saved password for the connection that originally owned it.
    string Unprotect(SqlConnectionStringBuilder connection, string protectedPassword);
}

// Uses Windows DPAPI to bind saved SQL passwords to the workstation user and connection identity.
internal sealed class WindowsUserSqlPasswordProtector : ISqlPasswordProtector
{
    // Protects the supplied password, including a deliberately empty password, for storage in JSON.
    public string Protect(SqlConnectionStringBuilder connection)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException();
        }

        // Include a format byte so an explicitly empty SQL password can also be migrated.
        var password = connection.Password;
        var plaintext = new byte[Encoding.UTF8.GetByteCount(password) + 1];
        try
        {
            Encoding.UTF8.GetBytes(password, plaintext.AsSpan(1));
            return Convert.ToBase64String(ProtectedData.Protect(plaintext, GetEntropy(connection), DataProtectionScope.CurrentUser));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    // Decodes a saved password only under the appropriate Windows user and connection context.
    public string Unprotect(SqlConnectionStringBuilder connection, string protectedPassword)
    {
        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException();
        }

        var plaintext = ProtectedData.Unprotect(
            Convert.FromBase64String(protectedPassword), GetEntropy(connection), DataProtectionScope.CurrentUser);
        try
        {
            if (plaintext.Length == 0 || plaintext[0] != 0)
            {
                throw new CryptographicException("The saved password format is unsupported.");
            }

            return Encoding.UTF8.GetString(plaintext.AsSpan(1));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private static byte[] GetEntropy(SqlConnectionStringBuilder connection) =>
        SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new[]
        {
            "visualtech.dk/Cadenza/SqlPassword",
            connection.DataSource.ToUpperInvariant(),
            connection.UserID,
            connection.Authentication.ToString()
        }));
}
