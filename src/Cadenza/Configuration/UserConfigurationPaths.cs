using System.IO;
using Cadenza.Presentation.Services;

namespace Cadenza;

internal static class UserConfigurationPaths
{
    public static string DirectoryPath { get; } = UserSettingsDirectory.GetCurrentDirectoryPath();
    public static string AppSettingsPath { get; } = Path.Combine(DirectoryPath, "appsettings.json");
}
