using System.IO;
using Cadenza.Presentation.Services;

namespace Cadenza;

internal static class UserConfigurationPaths
{
    public static string DirectoryPath { get; } = UserSettingsDirectory.GetCurrentDirectoryPath();
    public static string AppSettingsPath { get; } = Path.Combine(DirectoryPath, "appsettings.json");

    public static string GetLocalCoordinationDirectory()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!Path.IsPathFullyQualified(localAppData))
        {
            throw new InvalidOperationException("Cadenza could not locate the local Windows profile.");
        }

        return Path.Combine(UserSettingsDirectory.GetCurrentDirectoryPath(localAppData), "Coordination");
    }
}
