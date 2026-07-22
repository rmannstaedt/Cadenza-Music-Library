using Microsoft.Extensions.Configuration;
using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using MusicLibrary.Presentation.Services;

namespace MusicLibrary;

public sealed class WpfUpdateCheckActions : IUpdateCheckActions
{
    private const string DefaultLatestReleaseApiUrl = "https://api.github.com/repos/rmannstaedt/MusicLibrary/releases/latest";
    private const string DefaultReleasesUrl = "https://github.com/rmannstaedt/MusicLibrary/releases";
    private readonly IConfiguration configuration;

    public WpfUpdateCheckActions(IConfiguration configuration)
    {
        this.configuration = configuration;
    }

    public async Task CheckForUpdatesAsync()
    {
        var assembly = Assembly.GetEntryAssembly() ?? typeof(App).Assembly;
        var currentVersionText = GetApplicationVersion(assembly);
        var currentVersion = ParseVersion(currentVersionText);
        var latestReleaseApiUrl = configuration["UpdateCheck:LatestReleaseApiUrl"] ?? DefaultLatestReleaseApiUrl;
        var fallbackReleasesUrl = configuration["UpdateCheck:ReleasesUrl"] ?? DefaultReleasesUrl;

        try
        {
            var latestRelease = await GetLatestReleaseAsync(latestReleaseApiUrl, currentVersionText);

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

        var releaseUrl = GetStringProperty(root, "html_url") ?? DefaultReleasesUrl;
        return new GitHubRelease(tagName, releaseUrl, GetInstallerDownloadUrl(root));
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

            if (name is not null
                && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                && name.Contains("Setup", StringComparison.OrdinalIgnoreCase))
            {
                return GetStringProperty(asset, "browser_download_url");
            }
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

    private static string GetApplicationVersion(Assembly assembly)
    {
        return assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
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
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    private sealed record GitHubRelease(string TagName, string ReleaseUrl, string? DownloadUrl);
}
