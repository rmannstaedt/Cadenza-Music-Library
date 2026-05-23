using System.IO;
using Microsoft.Win32;
using MusicLibrary.Application.Abstractions;

namespace MusicLibrary;

public sealed class WpfStartupCsvImportPathProvider : IStartupCsvImportPathProvider
{
    public Task<string?> SelectCsvPathAsync(
        string configuredPath,
        CancellationToken cancellationToken = default)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select Music Library CSV file",
            Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false
        };

        var initialPath = ResolvePath(configuredPath);
        var initialDirectory = Path.GetDirectoryName(initialPath);

        if (File.Exists(initialPath))
        {
            dialog.InitialDirectory = initialDirectory;
            dialog.FileName = Path.GetFileName(initialPath);
        }
        else if (Directory.Exists(initialDirectory))
        {
            dialog.InitialDirectory = initialDirectory;
        }

        return Task.FromResult(dialog.ShowDialog() == true ? dialog.FileName : null);
    }

    private static string ResolvePath(string configuredPath)
    {
        if (Path.IsPathRooted(configuredPath))
        {
            return configuredPath;
        }

        return Path.Combine(AppContext.BaseDirectory, configuredPath);
    }
}
