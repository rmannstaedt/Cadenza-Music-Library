using FluentAssertions;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Application.Options;

namespace MusicLibrary.Tests;

public sealed class AudioStorageConfigurationTests
{
    [Fact]
    public void Configured_roots_combine_each_logical_scope_with_workstation_base_paths()
    {
        var roots = AudioGenreStorageCatalog.CreateConfiguredRoots(CreateOptions());

        roots.Should().HaveCount(AudioGenreStorageCatalog.Scopes.Sum(scope => scope.Roots.Count));
        roots.Should().OnlyHaveUniqueItems(root => root.Key);
        roots.Should().OnlyHaveUniqueItems(root => root.RootPath);
        roots.Should().Contain(root =>
            root.Key == "ClassicalMusic"
            && root.RootPath == Path.Combine("C:\\Audio", "MUSIC", "CLASSICAL"));
        roots.Should().Contain(root =>
            root.Key == "ClassicalMusicLessGood"
            && root.RootPath == Path.Combine("D:\\Audio", "LESS GOOD", "CLASSICAL"));
        roots.Should().Contain(root =>
            root.Key == "ClassicalCdRip"
            && root.RootPath == Path.Combine("E:\\Audio", "CD-RIP", "CLASSICAL"));
    }

    [Fact]
    public void Configured_roots_reject_relative_or_duplicate_base_paths()
    {
        var relative = CreateOptions();
        relative.CuratedBasePath = "MUSIC";
        var duplicate = CreateOptions();
        duplicate.SecondaryBasePath = "C:\\Audio\\MUSIC\\";

        var relativeAct = () => AudioGenreStorageCatalog.CreateConfiguredRoots(relative);
        var duplicateAct = () => AudioGenreStorageCatalog.CreateConfiguredRoots(duplicate);

        relativeAct.Should().Throw<InvalidOperationException>();
        duplicateAct.Should().Throw<InvalidOperationException>();
    }

    private static AudioStorageOptions CreateOptions() => new()
    {
        CuratedBasePath = "C:\\Audio\\MUSIC",
        SecondaryBasePath = "D:\\Audio\\LESS GOOD",
        StagingBasePath = "E:\\Audio\\CD-RIP"
    };
}
