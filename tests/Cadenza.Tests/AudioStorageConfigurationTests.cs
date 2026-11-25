using FluentAssertions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Options;
using Cadenza.Presentation.Services;

namespace Cadenza.Tests;

// Checks that requested workstation bases map to valid genre bindings and enabled browse tiers.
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
        duplicateAct.Should().Throw<InvalidOperationException>()
            .WithMessage("*C:\\Audio\\MUSIC*PRIME*2nd SORT*");
    }

    [Fact]
    public void Handover_warning_uses_the_committed_tier_and_retained_assignment()
    {
        var original = CreateOptions();
        var roots = AudioGenreStorageCatalog.CreateConfiguredRoots(original);
        var request = new AudioStorageOptions { SecondaryBasePath = original.CuratedBasePath };
        var storage = new AudioStorageApplyResult(
            original, roots.Select(root => new AudioStorageBinding(root, root.Role != AudioStorageRootRole.Curated)).ToArray(), null);

        AudioStorageMessages.DescribeHandovers(storage, request).Should().ContainSingle().Which
            .Should().Contain(original.CuratedBasePath).And.Contain("2nd SORT").And.Contain("PRIME");
        AudioStorageMessages.DescribeEffectivePath(storage, AudioStorageRootRole.Curated).Should().Be("disabled");
    }

    [Fact]
    public void Blank_paths_disable_only_their_storage_tiers()
    {
        var options = CreateOptions();
        options.SecondaryBasePath = "  ";

        var roots = AudioGenreStorageCatalog.CreateConfiguredRoots(options);
        var enabledScopes = AudioGenreStorageCatalog.GetEnabledDataScopes(options);

        roots.Should().NotContain(root => root.Role == AudioStorageRootRole.Secondary);
        roots.Should().Contain(root => root.Role == AudioStorageRootRole.Curated);
        roots.Should().Contain(root => root.Role == AudioStorageRootRole.Staging);
        enabledScopes.Should().BeEquivalentTo(
            new[] { LibraryDataScope.All, LibraryDataScope.Prime, LibraryDataScope.New });
    }

    [Fact]
    public void All_blank_paths_leave_only_the_complete_catalog_scope()
    {
        var options = new AudioStorageOptions();

        AudioGenreStorageCatalog.CreateConfiguredRoots(options).Should().BeEmpty();
        AudioGenreStorageCatalog.GetEnabledDataScopes(options)
            .Should().Equal(LibraryDataScope.All);
    }

    private static AudioStorageOptions CreateOptions() => new()
    {
        CuratedBasePath = "C:\\Audio\\MUSIC",
        SecondaryBasePath = "D:\\Audio\\LESS GOOD",
        StagingBasePath = "E:\\Audio\\CD-RIP"
    };
}
