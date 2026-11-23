using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace Cadenza.Infrastructure.Configuration;

internal interface ISqlPasswordProtector
{
    string Protect(SqlConnectionStringBuilder connection);
    string Unprotect(SqlConnectionStringBuilder connection, string protectedPassword);
}

internal sealed class WindowsUserSqlPasswordProtector : ISqlPasswordProtector
{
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
