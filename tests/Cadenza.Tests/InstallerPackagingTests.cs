using FluentAssertions;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Cadenza.Tests;

// Guards the Windows setup version, payload layout, and upgrade identity relied on by installed copies.
public sealed class InstallerPackagingTests
{
    [Fact]
    public void Cadenza_packaging_uses_the_built_executable_and_retains_the_upgrade_identity()
    {
        var applicationAssembly = typeof(App).Assembly;
        var executableName = applicationAssembly.GetName().Name + ".exe";
        var buildScript = File.ReadAllText(FindRepositoryFile("installer", "build-installer.ps1"));
        var innoScript = File.ReadAllText(FindRepositoryFile("installer", "Cadenza.iss"));

        executableName.Should().Be("Cadenza.exe");
        applicationAssembly.GetCustomAttribute<AssemblyTitleAttribute>()!.Title.Should().Be("Cadenza");
        applicationAssembly.GetCustomAttribute<AssemblyProductAttribute>()!.Product.Should().Be("Cadenza");
        buildScript.Should().Contain($"Join-Path $publishDir \"{executableName}\"");
        innoScript.Should().Contain($"#define MyAppExeName \"{executableName}\"");
        innoScript.Should().Contain("#define MyAppName \"Cadenza\"");
        innoScript.Should().Contain("#define OutputBaseFilename \"CadenzaSetup-\" + MyAppVersion");
        innoScript.Should().Contain("AppId={{6D02B0C2-778E-4E9A-9E87-1C7F4E3B8026}");
        innoScript.Should().Contain("DefaultDirName={autopf}\\Cadenza");
        innoScript.Should().Contain("UsePreviousGroup=no");
        innoScript.Should().Contain("Type: files; Name: \"{app}\\MusicLibrary.exe\"");
        innoScript.Should().Contain("Type: files; Name: \"{autodesktop}\\Music Library.lnk\"");
        innoScript.Should().Contain("Type: files; Name: \"{autoprograms}\\Music Library\\Music Library.lnk\"");
        innoScript.Should().Contain("Tasks: desktopicon");
        innoScript.Should().NotContain("Name: \"{appdata}");
    }

    [Fact]
    public void Installer_build_is_pinned_to_the_x64_publish_output()
    {
        var buildScript = File.ReadAllText(FindRepositoryFile("installer", "build-installer.ps1"));
        var innoScript = File.ReadAllText(FindRepositoryFile("installer", "Cadenza.iss"));
        var publishProfile = File.ReadAllText(
            FindRepositoryFile("src", "Cadenza", "Properties", "PublishProfiles", "CadenzaInstaller.pubxml"));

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
        var innoScript = File.ReadAllText(FindRepositoryFile("installer", "Cadenza.iss"));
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
        var projectFile = File.ReadAllText(FindRepositoryFile(Path.Combine("src", "Cadenza", "Cadenza.csproj")));
        var innoScript = File.ReadAllText(FindRepositoryFile("installer", "Cadenza.iss"));
        var svgSource = File.ReadAllText(FindRepositoryFile("src", "Cadenza", "Assets", "Icons", "Cadenza.svg"));

        projectFile.Should().Contain("<ApplicationIcon>Assets\\Icons\\Cadenza.ico</ApplicationIcon>");
        innoScript.Should().Contain("SetupIconFile=..\\src\\Cadenza\\Assets\\Icons\\Cadenza.ico");
        innoScript.Should().Contain("DestName: \"Cadenza-{#MyAppVersion}.ico\"");
        innoScript.Should().Contain("UninstallDisplayIcon={app}\\Cadenza-{#MyAppVersion}.ico");
        Regex.Matches(innoScript, "IconFilename: \"\\{app\\}\\\\Cadenza-\\{#MyAppVersion\\}\\.ico\"")
            .Should().HaveCount(3);
        svgSource.Should().Contain("#005967");
        svgSource.Should().Contain("#fff2dc");
        svgSource.Should().Contain("#ffa51b");
        svgSource.Should().NotContain("mdi-");

        using var iconStream = File.OpenRead(FindRepositoryFile("src", "Cadenza", "Assets", "Icons", "Cadenza.ico"));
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
        var innoScript = File.ReadAllText(FindRepositoryFile("installer", "Cadenza.iss"));

        experimentScript.Should().Contain("artifacts\\experiments\\readytorun\\$version");
        experimentScript.Should().Contain("-p:PublishReadyToRun=$($ReadyToRun.ToString().ToLowerInvariant())");
        experimentScript.Should().Contain("-p:PublishReadyToRunComposite=false");
        experimentScript.Should().Contain("-p:PublishReadyToRunShowWarnings=true");
        experimentScript.Should().Contain("/nodeReuse:false");
        experimentScript.Should().Contain("Tee-Object -FilePath $publishLogPath");
        experimentScript.Should().Contain("CadenzaSetup-$version-r2r-test");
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
