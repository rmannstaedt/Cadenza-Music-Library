using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace MusicLibrary;

internal static class UserConfigurationWriter
{
    public static void SaveMusicLibraryConnectionString(string connectionString)
    {
        Directory.CreateDirectory(UserConfigurationPaths.DirectoryPath);

        JsonObject root = ReadExistingConfiguration();
        var connectionStrings = root["ConnectionStrings"] as JsonObject;
        if (connectionStrings is null)
        {
            connectionStrings = new JsonObject();
            root["ConnectionStrings"] = connectionStrings;
        }

        connectionStrings["MusicLibrary"] = connectionString;

        var options = new JsonSerializerOptions
        {
            WriteIndented = true
        };

        File.WriteAllText(UserConfigurationPaths.AppSettingsPath, root.ToJsonString(options));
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
        catch (JsonException)
        {
            return new JsonObject();
        }
    }
}
