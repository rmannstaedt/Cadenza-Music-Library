using FluentAssertions;
using Cadenza.Application.Filesystem;
using Cadenza.Infrastructure.Filesystem;

namespace Cadenza.Tests;

// Checks real read-only inventory capture and containment validation over temporary Windows folders.
public sealed class WindowsAudioFolderTransformationInspectorTests
{
    [Fact]
    public async Task Captures_nested_inventory_and_sibling_names_without_mutating_the_folder()
    {
        var sandbox = CreateSandbox();
        try
        {
            var source = Path.Combine(sandbox, "Composer", "0006 Album");
            Directory.CreateDirectory(Path.Combine(source, "Parts"));
            Directory.CreateDirectory(Path.Combine(sandbox, "Composer", "Album #0006"));
            await File.WriteAllTextAsync(
                Path.Combine(source, "01 - Opening.flac"),
                "audio",
                TestContext.Current.CancellationToken);
            await File.WriteAllTextAsync(
                Path.Combine(source, "Parts", "notes.txt"),
                "notes",
                TestContext.Current.CancellationToken);
            var inspector = new WindowsAudioFolderTransformationInspector();

            var result = (await inspector.InspectAsync(
                [new AudioFolderTransformationInspectionRequest("Music", sandbox, @"Composer\0006 Album")],
                TestContext.Current.CancellationToken)).Single();

            result.SourceExists.Should().BeTrue();
            result.IsWithinRoot.Should().BeTrue();
            result.ContainsReparsePoint.Should().BeFalse();
            result.SiblingDirectoryNames.Should().BeEquivalentTo("0006 Album", "Album #0006");
            result.Inventory.Select(entry => entry.RelativePath).Should().BeEquivalentTo(
                "01 - Opening.flac",
                "Parts",
                Path.Combine("Parts", "notes.txt"));
            Directory.Exists(source).Should().BeTrue();
            File.Exists(Path.Combine(source, "01 - Opening.flac")).Should().BeTrue();
        }
        finally
        {
            Directory.Delete(sandbox, recursive: true);
        }
    }

    [Fact]
    public async Task Rejects_a_relative_path_that_escapes_the_configured_root()
    {
        var sandbox = CreateSandbox();
        try
        {
            var inspector = new WindowsAudioFolderTransformationInspector();

            var result = (await inspector.InspectAsync(
                [new AudioFolderTransformationInspectionRequest("Music", sandbox, @"..\outside")],
                TestContext.Current.CancellationToken)).Single();

            result.SourceExists.Should().BeFalse();
            result.IsWithinRoot.Should().BeFalse();
            result.FailureReason.Should().Contain("escapes its configured storage root");
        }
        finally
        {
            Directory.Delete(sandbox, recursive: true);
        }
    }

    private static string CreateSandbox()
    {
        var path = Path.Combine(Path.GetTempPath(), "CadenzaTransformationTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }
}
