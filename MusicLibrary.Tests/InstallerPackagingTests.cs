using FluentAssertions;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace MusicLibrary.Tests;

public sealed class InstallerPackagingTests
{
    [Fact]
    public void Installer_build_is_pinned_to_the_x64_publish_output()
    {
        var buildScript = File.ReadAllText(FindRepositoryFile("installer", "build-installer.ps1"));
        var innoScript = File.ReadAllText(FindRepositoryFile("installer", "MusicLibrary.iss"));

        buildScript.Should().Contain("$runtime = \"win-x64\"");
        buildScript.Should().NotContain("[string]$Runtime");
        innoScript.Should().Contain("#define PublishDir \"..\\artifacts\\publish\\win-x64\"");
        innoScript.Should().Contain("ArchitecturesAllowed=x64compatible");
        innoScript.Should().Contain("ArchitecturesInstallIn64BitMode=x64compatible");
    }

    [Fact]
    public void Installer_version_matches_the_application_version()
    {
        var buildProperties = XDocument.Load(FindRepositoryFile("Directory.Build.props"));
        var applicationVersion = buildProperties.Descendants("Version").Single().Value;
        var innoScript = File.ReadAllText(FindRepositoryFile("installer", "MusicLibrary.iss"));
        var installerVersion = Regex.Match(
            innoScript,
            "#define MyAppVersion \\\"(?<version>[^\\\"]+)\\\"")
            .Groups["version"]
            .Value;

        installerVersion.Should().Be(applicationVersion);
    }

    private static string FindRepositoryFile(params string[] relativePathParts)
    {
        var current = AppContext.BaseDirectory;

        while (!string.IsNullOrWhiteSpace(current))
        {
            var candidate = Path.Combine(new[] { current }.Concat(relativePathParts).ToArray());
            if (File.Exists(candidate))
            {
                return candidate;
            }

            current = Directory.GetParent(current)?.FullName;
        }

        throw new FileNotFoundException(
            $"Could not locate repository file '{Path.Combine(relativePathParts)}'.");
    }
}
