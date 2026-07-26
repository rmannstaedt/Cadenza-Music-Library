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
        var publishProfile = File.ReadAllText(
            FindRepositoryFile("Properties", "PublishProfiles", "MusicLibraryInstaller.pubxml"));

        buildScript.Should().Contain("$runtime = \"win-x64\"");
        buildScript.Should().NotContain("[string]$Runtime");
        publishProfile.Should().Contain("<RuntimeIdentifier>win-x64</RuntimeIdentifier>");
        publishProfile.Should().NotContain("-Runtime");
        buildScript.Should().Contain("-p:PublishReadyToRun=true");
        buildScript.Should().Contain("-p:PublishReadyToRunComposite=false");
        buildScript.Should().Contain("-p:PublishReadyToRunShowWarnings=true");
        buildScript.Should().Contain("/nodeReuse:false");
        publishProfile.Should().Contain("<PublishReadyToRun>true</PublishReadyToRun>");
        publishProfile.Should().Contain(
            "<PublishReadyToRunComposite>false</PublishReadyToRunComposite>");
        publishProfile.Should().Contain(
            "<PublishReadyToRunShowWarnings>true</PublishReadyToRunShowWarnings>");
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

    [Fact]
    public void Application_and_installer_share_the_original_multiresolution_icon()
    {
        var projectFile = File.ReadAllText(FindRepositoryFile("MusicLibrary.csproj"));
        var innoScript = File.ReadAllText(FindRepositoryFile("installer", "MusicLibrary.iss"));
        var svgSource = File.ReadAllText(FindRepositoryFile("Assets", "Icons", "MusicLibrary.svg"));

        projectFile.Should().Contain("<ApplicationIcon>Assets\\Icons\\MusicLibrary.ico</ApplicationIcon>");
        innoScript.Should().Contain("SetupIconFile=..\\Assets\\Icons\\MusicLibrary.ico");
        innoScript.Should().Contain("DestName: \"MusicLibrary-{#MyAppVersion}.ico\"");
        innoScript.Should().Contain("UninstallDisplayIcon={app}\\MusicLibrary-{#MyAppVersion}.ico");
        Regex.Matches(innoScript, "IconFilename: \"\\{app\\}\\\\MusicLibrary-\\{#MyAppVersion\\}\\.ico\"")
            .Should().HaveCount(3);
        svgSource.Should().Contain("#005967");
        svgSource.Should().Contain("#fff2dc");
        svgSource.Should().Contain("#ffa51b");
        svgSource.Should().NotContain("mdi-");

        using var iconStream = File.OpenRead(FindRepositoryFile("Assets", "Icons", "MusicLibrary.ico"));
        using var reader = new BinaryReader(iconStream);

        reader.ReadUInt16().Should().Be(0);
        reader.ReadUInt16().Should().Be(1);
        var imageCount = reader.ReadUInt16();
        var dimensions = new List<int>(imageCount);

        for (var index = 0; index < imageCount; index++)
        {
            var width = reader.ReadByte();
            var height = reader.ReadByte();
            dimensions.Add(width == 0 ? 256 : width);
            (height == 0 ? 256 : height).Should().Be(dimensions[^1]);
            reader.BaseStream.Position += 14;
        }

        dimensions.Should().Equal(16, 20, 24, 32, 40, 48, 64, 96, 128, 256);
    }

    [Fact]
    public void ReadyToRun_experiment_preserves_the_normal_installer_and_uses_non_composite_r2r()
    {
        var experimentScript = File.ReadAllText(
            FindRepositoryFile("scripts", "Build-ReadyToRunExperiment.ps1"));
        var innoScript = File.ReadAllText(FindRepositoryFile("installer", "MusicLibrary.iss"));

        experimentScript.Should().Contain("artifacts\\experiments\\readytorun\\$version");
        experimentScript.Should().Contain("-p:PublishReadyToRun=$($ReadyToRun.ToString().ToLowerInvariant())");
        experimentScript.Should().Contain("-p:PublishReadyToRunComposite=false");
        experimentScript.Should().Contain("-p:PublishReadyToRunShowWarnings=true");
        experimentScript.Should().Contain("/nodeReuse:false");
        experimentScript.Should().Contain("Tee-Object -FilePath $publishLogPath");
        experimentScript.Should().Contain("MusicLibrarySetup-$version-r2r-test");
        experimentScript.Should().NotContain("artifacts\\publish\\win-x64");
        innoScript.Should().Contain("#ifndef PublishDir");
        innoScript.Should().Contain("#ifndef OutputDir");
        innoScript.Should().Contain("#ifndef OutputBaseFilename");
        innoScript.Should().Contain("OutputBaseFilename={#OutputBaseFilename}");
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
