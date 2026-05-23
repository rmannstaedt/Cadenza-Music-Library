using System.IO;

namespace MusicLibrary;

internal static class UserConfigurationPaths
{
    public static string DirectoryPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "visualtech.dk",
        "MusicLibrary");

    public static string AppSettingsPath { get; } = Path.Combine(DirectoryPath, "appsettings.json");
}
