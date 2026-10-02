using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cadenza.Application.Options;

namespace Cadenza;

internal static class UserConfigurationWriter
{
    public static void SaveCadenzaConnectionString(string connectionString)
    {
        Directory.CreateDirectory(UserConfigurationPaths.DirectoryPath);

        JsonObject root = ReadExistingConfiguration();
        var connectionStrings = root["ConnectionStrings"] as JsonObject;
        if (connectionStrings is null)
        {
            connectionStrings = new JsonObject();
            root["ConnectionStrings"] = connectionStrings;
        }

        connectionStrings["Cadenza"] = connectionString;
        connectionStrings.Remove(CadenzaConfiguration.LegacyConnectionStringName);

        WriteConfiguration(root);
    }

    public static void SaveAudioStorageOptions(AudioStorageOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        Directory.CreateDirectory(UserConfigurationPaths.DirectoryPath);

        JsonObject root = ReadExistingConfiguration();
        root[AudioStorageOptions.SectionName] = new JsonObject
        {
            [nameof(AudioStorageOptions.CuratedBasePath)] = options.CuratedBasePath,
            [nameof(AudioStorageOptions.SecondaryBasePath)] = options.SecondaryBasePath,
            [nameof(AudioStorageOptions.StagingBasePath)] = options.StagingBasePath
        };

        WriteConfiguration(root);
    }

    private static JsonObject ReadExistingConfiguration()
    {
        if (!File.Exists(UserConfigurationPaths.AppSettingsPath))
        {
            return new JsonObject();
        }

        try
        {
            var json = File.ReadAllText(UserConfigurationPaths.AppSettingsPath);
            return JsonNode.Parse(json) as JsonObject ?? new JsonObject();
        }
        catch (JsonException exception)
        {
            throw new IOException(
                "The existing Cadenza settings file is not valid JSON and was not overwritten.",
                exception);
        }
    }

    private static void WriteConfiguration(JsonObject root)
    {
        var jsonOptions = new JsonSerializerOptions { WriteIndented = true };
        var temporaryPath = Path.Combine(
            UserConfigurationPaths.DirectoryPath,
            $".{Path.GetFileName(UserConfigurationPaths.AppSettingsPath)}.{Guid.NewGuid():N}.tmp");

        try
        {
            File.WriteAllText(temporaryPath, root.ToJsonString(jsonOptions));
            File.Move(temporaryPath, UserConfigurationPaths.AppSettingsPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }
}
