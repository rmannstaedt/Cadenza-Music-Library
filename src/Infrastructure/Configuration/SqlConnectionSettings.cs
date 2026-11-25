using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Microsoft.Data.SqlClient;

namespace Cadenza.Infrastructure.Configuration;

// Reports unusable saved connection settings so the host can offer database setup.
public sealed class SqlConnectionSettingsException(string message) : Exception(message);

// Reads effective SQL settings and manages protected workstation credentials and legacy migration.
public sealed class SqlConnectionSettings
{
    public const string LocalDefault =
        @"Server=(localdb)\MSSQLLocalDB;Database=Cadenza;Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";

    private const string ConnectionStrings = "ConnectionStrings";
    private const string ProtectedPasswords = "ProtectedSqlPasswords";
    private const string PasswordKey = "Password";
    private const string CurrentName = "Cadenza";
    private static readonly string[] ConnectionNames = [CurrentName, "MusicLibrary"];
    private readonly UserConfigurationFile file;
    private readonly ISqlPasswordProtector protector;

    // Uses the Windows user-scoped protector for normal workstation settings.
    public SqlConnectionSettings(UserConfigurationFile file) : this(file, new WindowsUserSqlPasswordProtector())
    {
    }

    internal SqlConnectionSettings(UserConfigurationFile file, ISqlPasswordProtector protector)
    {
        this.file = file;
        this.protector = protector;
    }

    // Resolves the interactive connection and optionally upgrades legacy plaintext settings.
    public string? Resolve(bool migratePlaintext = true)
    {
        return ReadSettings(() =>
        {
            var root = file.Read();
            if (migratePlaintext && ConnectionNames.Any(name => ReadBuilder(root, name)?.ShouldSerialize(PasswordKey) == true))
            {
                root = WriteProtectedSettings();
            }

            var name = GetConnectionName(root);
            var builder = ReadBuilder(root, name);
            if (builder is null)
            {
                return null;
            }

            AttachPassword(root, name, builder);
            builder.PersistSecurityInfo = false;
            return builder.ConnectionString;
        });
    }

    // Builds the database setup dialog's editable connection values and any credential warning.
    public (SqlConnectionStringBuilder Connection, string? Message) ReadForSetup()
    {
        var builder = new SqlConnectionStringBuilder(LocalDefault);
        try
        {
            return ReadSettings(() =>
            {
                var root = file.Read();
                var name = GetConnectionName(root);
                var saved = ReadBuilder(root, name);
                if (saved is not null)
                {
                    builder = saved;
                    AttachPassword(root, name, builder);
                }

                return (builder, (string?)null);
            });
        }
        catch (SqlConnectionSettingsException exception)
        {
            builder.Remove(PasswordKey);
            return (builder, exception.Message);
        }
    }

    // Writes the selected SQL configuration through the verified, password-protected settings path.
    public void Save(string connectionString) =>
        ReadSettings(() => WriteProtectedSettings(new SqlConnectionStringBuilder(connectionString)));

    private JsonObject WriteProtectedSettings(SqlConnectionStringBuilder? replacement = null)
    {
        var migrated = new Dictionary<string, string>(StringComparer.Ordinal);
        return file.Update(root =>
        {
            foreach (var name in ConnectionNames)
            {
                var replacing = replacement is not null && name == CurrentName;
                var builder = replacing ? replacement : ReadBuilder(root, name);
                if (builder is null)
                {
                    continue;
                }

                var hasInlinePassword = builder.ShouldSerialize(PasswordKey);
                if (!replacing && !hasInlinePassword)
                {
                    continue;
                }

                (root[ProtectedPasswords] as JsonObject)?.Remove(name);
                // Setup also permits saving an empty password if the server accepted it.
                if (!builder.IntegratedSecurity && (hasInlinePassword || RequiresPassword(builder.Authentication)))
                {
                    migrated.Add(name, builder.Password);
                    GetOrCreateSection(root, ProtectedPasswords)[name] = protector.Protect(builder);
                }

                builder.Remove(PasswordKey);
                GetOrCreateSection(root, ConnectionStrings)[name] = builder.ConnectionString;
            }
        }, staged =>
        {
            foreach (var name in ConnectionNames)
            {
                var builder = ReadBuilder(staged, name);
                if (builder?.ShouldSerialize(PasswordKey) == true)
                {
                    throw new CryptographicException();
                }

                if (migrated.TryGetValue(name, out var expected)
                    && (builder is null || ReadProtectedPassword(staged, name, builder) != expected))
                {
                    throw new CryptographicException();
                }
            }
        });
    }

    private void AttachPassword(JsonObject root, string name, SqlConnectionStringBuilder builder)
    {
        if (builder.IntegratedSecurity)
        {
            builder.Remove(PasswordKey);
            return;
        }

        if (builder.ShouldSerialize(PasswordKey))
        {
            return;
        }

        var password = ReadProtectedPassword(root, name, builder);
        if (password is not null)
        {
            builder.Password = password;
        }
        else if (RequiresPassword(builder.Authentication))
        {
            throw PasswordUnavailable();
        }
    }

    private static bool RequiresPassword(SqlAuthenticationMethod authentication)
    {
        // Recognize the deprecated mode while reading an existing profile.
#pragma warning disable CS0618
        return authentication is SqlAuthenticationMethod.NotSpecified or SqlAuthenticationMethod.SqlPassword
            or SqlAuthenticationMethod.ActiveDirectoryPassword or SqlAuthenticationMethod.ActiveDirectoryServicePrincipal;
#pragma warning restore CS0618
    }

    private string? ReadProtectedPassword(JsonObject root, string name, SqlConnectionStringBuilder builder)
    {
        try
        {
            var protectedValue = ReadString(root, ProtectedPasswords, name);
            return protectedValue is null ? null : protector.Unprotect(builder, protectedValue);
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException or PlatformNotSupportedException)
        {
            throw PasswordUnavailable();
        }
    }

    private static SqlConnectionSettingsException PasswordUnavailable() =>
        new("Windows could not read the saved SQL password for this sign-in. Enter the password in Database Setup and save the connection again.");

    private static string GetConnectionName(JsonObject root) =>
        ConnectionNames.FirstOrDefault(name => !string.IsNullOrWhiteSpace(ReadString(root, ConnectionStrings, name)))
        ?? CurrentName;

    private static SqlConnectionStringBuilder? ReadBuilder(JsonObject root, string name)
    {
        var connectionString = ReadString(root, ConnectionStrings, name);
        return string.IsNullOrWhiteSpace(connectionString) ? null : new SqlConnectionStringBuilder(connectionString);
    }

    private static string? ReadString(JsonObject root, string section, string name)
    {
        if (root[section] is null)
        {
            return null;
        }

        if (root[section] is JsonObject values)
        {
            if (values[name] is null)
            {
                return null;
            }

            if (values[name] is JsonValue value && value.TryGetValue<string>(out var text))
            {
                return text;
            }
        }

        throw new SqlConnectionSettingsException("The SQL settings file has an invalid entry. Review the saved database connection in Database Setup.");
    }

    private static JsonObject GetOrCreateSection(JsonObject root, string section)
    {
        if (root[section] is JsonObject value)
        {
            return value;
        }

        value = new JsonObject(new JsonNodeOptions { PropertyNameCaseInsensitive = true });
        root[section] = value;
        return value;
    }

    private static T ReadSettings<T>(Func<T> action)
    {
        try
        {
            return action();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new SqlConnectionSettingsException("Cadenza could not read or update the workstation settings file. Check its permissions and try again.");
        }
        catch (Exception exception) when (exception is CryptographicException or PlatformNotSupportedException)
        {
            throw new SqlConnectionSettingsException("Windows could not protect and verify the SQL password. The existing settings file was kept.");
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or FormatException)
        {
            throw new SqlConnectionSettingsException("Cadenza could not read the SQL connection settings. Review the server and sign-in in Database Setup.");
        }
    }
}
