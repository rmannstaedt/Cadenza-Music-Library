using Microsoft.Extensions.Configuration;
using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Models;
using MusicLibrary.Presentation.Services;

namespace MusicLibrary;

public sealed class WpfApplicationSettingsActions : IApplicationSettingsActions
{
    private const string DefaultLatestReleaseApiUrl = "https://api.github.com/repos/rmannstaedt/MusicLibrary/releases/latest";
    private const string DefaultReleasesUrl = "https://github.com/rmannstaedt/MusicLibrary/releases";

    private readonly IConfiguration configuration;
    private readonly IMusicLibraryBackupService backupService;
    private QuickReferenceWindow? quickReferenceWindow;

    public WpfApplicationSettingsActions(
        IConfiguration configuration,
        IMusicLibraryBackupService backupService)
    {
        this.configuration = configuration;
        this.backupService = backupService;
    }

    public async Task ExportLibraryBackupAsync()
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export Music Library Backup",
            Filter = "JSON files (*.json)|*.json",
            DefaultExt = ".musiclibrary.json",
            AddExtension = true,
            OverwritePrompt = true,
            FileName = $"MusicLibrary-{DateTime.Now:yyyyMMdd-HHmmss}.musiclibrary.json"
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            await backupService.ExportAsync(dialog.FileName);
            MessageBox.Show(
                "Music Library backup was exported successfully.",
                "Export Library Backup",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Music Library could not export the backup.\n\n{exception.Message}",
                "Export Library Backup",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    public async Task<bool> ReplaceLibraryFromBackupAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Replace Music Library From File",
            Filter = "CSV files (*.csv)|*.csv|JSON files (*.json)|*.json",
            CheckFileExists = true
        };

        if (dialog.ShowDialog() != true)
        {
            return false;
        }

        if (!ConfirmReplaceLibrary())
        {
            return false;
        }

        try
        {
            await backupService.ReplaceFromImportFileAsync(dialog.FileName);
            MessageBox.Show(
                "Music Library was replaced from the selected file.",
                "Replace Library From File",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return true;
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Music Library could not replace the library from the selected file.\n\n{exception.Message}",
                "Replace Library From File",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return false;
        }
    }

    public async Task<MusicLibraryBackupImportResult?> ImportNewOrModifiedLibraryBackupAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Import New Or Modified Library Data",
            Filter = "JSON files (*.json)|*.json",
            CheckFileExists = true
        };

        if (dialog.ShowDialog() != true)
        {
            return null;
        }

        try
        {
            var preview = await backupService.PreviewNewOrModifiedFromBackupAsync(dialog.FileName);

            if (!ConfirmImportNewOrModifiedLibraryData(preview))
            {
                return null;
            }

            var result = await backupService.ImportNewOrModifiedFromBackupAsync(dialog.FileName);
            MessageBox.Show(
                "Music Library import completed.",
                "Import New Or Modified Library Data",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return result;
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Music Library could not import new or modified data.\n\n{exception.Message}",
                "Import New Or Modified Library Data",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return null;
        }
    }

    public Task SelectSqlServerAsync()
    {
        var currentConnectionString = configuration.GetConnectionString("MusicLibrary")
            ?? DatabaseConnectionDefaults.ConnectionString;

        var dialog = new DatabaseSetupWindow(currentConnectionString, initialErrorMessage: null);

        if (dialog.ShowDialog() != true || string.IsNullOrWhiteSpace(dialog.ConnectionString))
        {
            return Task.CompletedTask;
        }

        try
        {
            UserConfigurationWriter.SaveMusicLibraryConnectionString(dialog.ConnectionString);
            MessageBox.Show(
                "Database settings were saved. Restart Music Library to use the new database connection.",
                "Database Setup",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(
                $"Music Library could not save the database settings.\n\n{exception.Message}",
                "Database Setup",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }

        return Task.CompletedTask;
    }

    public Task ShowQuickReferenceAsync()
    {
        if (quickReferenceWindow is not null)
        {
            if (quickReferenceWindow.WindowState == WindowState.Minimized)
            {
                quickReferenceWindow.WindowState = WindowState.Normal;
            }

            quickReferenceWindow.Activate();
            return Task.CompletedTask;
        }

        var window = new QuickReferenceWindow
        {
            Owner = System.Windows.Application.Current.MainWindow
        };
        window.Closed += OnQuickReferenceWindowClosed;
        quickReferenceWindow = window;
        window.Show();
        window.Activate();
        return Task.CompletedTask;
    }

    private void OnQuickReferenceWindowClosed(object? sender, EventArgs e)
    {
        if (sender is QuickReferenceWindow window)
        {
            window.Closed -= OnQuickReferenceWindowClosed;
        }

        quickReferenceWindow = null;
    }

    public Task ShowAboutAsync()
    {
        var assembly = GetApplicationAssembly();
        var version = GetApplicationVersion(assembly);
        var copyright = assembly
            .GetCustomAttribute<AssemblyCopyrightAttribute>()?
            .Copyright
            ?? string.Empty;

        MessageBox.Show(
            $"Music Library\n\nVersion {version}\n{copyright}",
            "About Music Library",
            MessageBoxButton.OK,
            MessageBoxImage.Information);

        return Task.CompletedTask;
    }

    public async Task CheckForUpdatesAsync()
    {
        var assembly = GetApplicationAssembly();
        var currentVersionText = GetApplicationVersion(assembly);
        var currentVersion = ParseVersion(currentVersionText);
        var latestReleaseApiUrl = configuration["UpdateCheck:LatestReleaseApiUrl"]
            ?? DefaultLatestReleaseApiUrl;
        var fallbackReleasesUrl = configuration["UpdateCheck:ReleasesUrl"]
            ?? DefaultReleasesUrl;

        try
        {
            var latestRelease = await GetLatestReleaseAsync(
                latestReleaseApiUrl,
                currentVersionText);

            if (latestRelease is null)
            {
                MessageBox.Show(
                    $"Music Library could not find a published release to compare against.\n\nCurrent version: {currentVersionText}\nRelease page: {fallbackReleasesUrl}",
                    "Check For Updates",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            var latestVersion = ParseVersion(latestRelease.TagName);

            if (latestVersion is null || currentVersion is null)
            {
                MessageBox.Show(
                    $"Latest release: {latestRelease.TagName}\nCurrent version: {currentVersionText}\n\nRelease page: {latestRelease.ReleaseUrl}",
                    "Check For Updates",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            if (latestVersion <= currentVersion)
            {
                MessageBox.Show(
                    $"Music Library is up to date.\n\nCurrent version: {currentVersionText}\nLatest version: {latestRelease.TagName}",
                    "Check For Updates",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            var result = MessageBox.Show(
                $"A newer Music Library version is available.\n\nCurrent version: {currentVersionText}\nLatest version: {latestRelease.TagName}\n\nOpen the download page?",
                "Check For Updates",
                MessageBoxButton.OKCancel,
                MessageBoxImage.Information,
                MessageBoxResult.OK);

            if (result == MessageBoxResult.OK)
            {
                OpenUrl(latestRelease.DownloadUrl ?? latestRelease.ReleaseUrl);
            }
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Music Library could not check for updates.\n\n{exception.Message}",
                "Check For Updates",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private static bool ConfirmReplaceLibrary()
    {
        var result = MessageBox.Show(
            "This will permanently replace the current Music Library database contents with the selected file.\n\nThe existing library cannot be restored from inside Music Library unless you have a separate backup.\n\nContinue?",
            "Replace Library From File",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Warning,
            MessageBoxResult.Cancel);

        return result == MessageBoxResult.OK;
    }

    private static bool ConfirmImportNewOrModifiedLibraryData(MusicLibraryBackupImportResult preview)
    {
        var result = MessageBox.Show(
            $"Music Library will import the following new or modified data.\n\n{FormatImportResult(preview)}\n\nContinue?",
            "Import New Or Modified Library Data",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Information,
            MessageBoxResult.Cancel);

        return result == MessageBoxResult.OK;
    }

    private static string FormatImportResult(MusicLibraryBackupImportResult result)
    {
        return $"Added discs: {result.AddedDiscCount}\nUpdated discs: {result.UpdatedDiscCount}\nAdded tracks: {result.AddedTrackCount}\nUpdated tracks: {result.UpdatedTrackCount}\nSkipped discs: {result.SkippedDiscCount}\nSkipped tracks: {result.SkippedTrackCount}";
    }

    private static async Task<GitHubRelease?> GetLatestReleaseAsync(
        string latestReleaseApiUrl,
        string currentVersionText)
    {
        using var httpClient = new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, latestReleaseApiUrl);
        request.Headers.UserAgent.ParseAdd($"MusicLibrary/{currentVersionText}");
        request.Headers.Accept.ParseAdd("application/vnd.github+json");

        using var response = await httpClient.SendAsync(request);

        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync();
        using var document = await JsonDocument.ParseAsync(stream);
        var root = document.RootElement;
        var tagName = GetStringProperty(root, "tag_name");

        if (string.IsNullOrWhiteSpace(tagName))
        {
            return null;
        }

        var releaseUrl = GetStringProperty(root, "html_url")
            ?? "https://github.com/rmannstaedt/MusicLibrary/releases";
        var downloadUrl = GetInstallerDownloadUrl(root);
        return new GitHubRelease(tagName, releaseUrl, downloadUrl);
    }

    private static string? GetInstallerDownloadUrl(JsonElement root)
    {
        if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        foreach (var asset in assets.EnumerateArray())
        {
            var name = GetStringProperty(asset, "name");

            if (name is null
                || !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                || !name.Contains("Setup", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            return GetStringProperty(asset, "browser_download_url");
        }

        return null;
    }

    private static string? GetStringProperty(JsonElement element, string propertyName)
    {
        return element.TryGetProperty(propertyName, out var property)
            && property.ValueKind == JsonValueKind.String
                ? property.GetString()
                : null;
    }

    private static Assembly GetApplicationAssembly()
    {
        return Assembly.GetEntryAssembly() ?? typeof(App).Assembly;
    }

    private static string GetApplicationVersion(Assembly assembly)
    {
        return assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion
            ?? assembly.GetName().Version?.ToString()
            ?? "unknown";
    }

    private static Version? ParseVersion(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var normalizedValue = value.Trim();

        if (normalizedValue.StartsWith('v') || normalizedValue.StartsWith('V'))
        {
            normalizedValue = normalizedValue[1..];
        }

        var metadataIndex = normalizedValue.IndexOfAny(new[] { '+', '-' });

        if (metadataIndex >= 0)
        {
            normalizedValue = normalizedValue[..metadataIndex];
        }

        if (!Version.TryParse(normalizedValue, out var version))
        {
            return null;
        }

        return new Version(
            version.Major,
            version.Minor,
            Math.Max(version.Build, 0),
            Math.Max(version.Revision, 0));
    }

    private static void OpenUrl(string url)
    {
        Process.Start(new ProcessStartInfo(url)
        {
            UseShellExecute = true
        });
    }

    private sealed record GitHubRelease(
        string TagName,
        string ReleaseUrl,
        string? DownloadUrl);
}
