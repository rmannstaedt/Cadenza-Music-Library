using System.IO;

namespace Cadenza.Presentation.Services;

// Locates the current workstation profile and handles one-way settings migration from the old product name.
public static class UserSettingsDirectory
{
    public const string ApplicationName = "Cadenza";
    public const string LegacyApplicationName = "MusicLibrary";
    private const string CompanyName = "visualtech.dk";
    private static readonly string[] SettingsFileNames =
        ["appsettings.json", "column-widths.json", "ui-state.json"];

    // Resolves the current settings directory under the supplied or active application-data root.
    public static string GetCurrentDirectoryPath(string? applicationDataPath = null) =>
        Path.Combine(
            applicationDataPath ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            CompanyName,
            ApplicationName);

    // Copies missing legacy settings into the current profile while preserving newer saved files.
    public static void MigrateLegacySettings(string? applicationDataPath = null)
    {
        var basePath = applicationDataPath
            ?? Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var legacyDirectory = Path.Combine(basePath, CompanyName, LegacyApplicationName);
        if (!Directory.Exists(legacyDirectory))
        {
            return;
        }

        var currentDirectory = GetCurrentDirectoryPath(basePath);
        foreach (var fileName in SettingsFileNames)
        {
            var sourcePath = Path.Combine(legacyDirectory, fileName);
            var targetPath = Path.Combine(currentDirectory, fileName);
            if (!File.Exists(sourcePath) || File.Exists(targetPath))
            {
                continue;
            }

            Directory.CreateDirectory(currentDirectory);
            var stagedPath = Path.Combine(currentDirectory, $".{fileName}.{Guid.NewGuid():N}.tmp");
            try
            {
                File.Copy(sourcePath, stagedPath, overwrite: false);
                // Publish only a complete copy and never replace newer Cadenza settings.
                File.Move(stagedPath, targetPath, overwrite: false);
            }
            catch (IOException) when (File.Exists(targetPath))
            {
                // Another startup may already have published this exact destination.
            }
            finally
            {
                if (File.Exists(stagedPath))
                {
                    File.Delete(stagedPath);
                }
            }
        }
    }
}
