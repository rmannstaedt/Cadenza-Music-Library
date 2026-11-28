using FluentAssertions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Options;
using Cadenza.Presentation.Services;

namespace Cadenza.Tests;

// Checks legacy path interpretation and verifies browse tiers and warnings use committed sources.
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
    public void Intake_review_clears_as_soon_as_the_expected_path_is_committed_to_new()
    {
        const string path = @"D:\Audio\-incoming-";
        var primeSource = new AudioStorageRoot("source-prime", "PRIME", path, AudioStorageRootRole.Curated, 0);
        var state = new AudioSourceStartupState([new AudioStorageBinding(primeSource, true)],
            Review: new AudioSourceReview("Review the former NEW intake.", path));
        AudioStorageMessages.BuildPersistentErrors(state, null).Should().Be("Review the former NEW intake.");
        var reviewed = primeSource with { Key = "source-new", Role = AudioStorageRootRole.Staging };
        var snapshot = AudioLocationSnapshotState.Empty with { Roots = [reviewed] };
        AudioStorageMessages.BuildPersistentErrors(state, snapshot).Should().BeNull();
    }

    [Fact]
    public void Unavailable_source_with_an_unmatched_audio_file_warns_while_an_empty_folder_stays_quiet()
    {
        var now = DateTime.UtcNow;
        var used = new AudioStorageRoot("unmatched", "DUMP", @"D:\Archive\Loose", AudioStorageRootRole.Secondary, 1,
            LastFailedScanUtc: now);
        var empty = new AudioStorageRoot("empty", "DUMP", @"D:\Archive\Empty", AudioStorageRootRole.Secondary, 1,
            LastFailedScanUtc: now);
        var snapshot = new AudioLocationSnapshotState(now, [empty, used], [], [], [])
        {
            UnmatchedLocations =
            [
                new UnmatchedAudioLocation("UNMATCHED", "Saved.flac", null, IsFolder: false, now),
                new UnmatchedAudioLocation(empty.Key, "1234 Empty folder", 1234, IsFolder: true, now)
            ]
        };
        var labels = AudioTierLabels.Default with { Secondary = "DUMP" };

        AudioStorageMessages.BuildPersistentErrors(null, snapshot, labels)
            .Should().Be($"DUMP audio folder unavailable at '{used.RootPath}'.");
        AudioStorageMessages.BuildPersistentErrors(null, snapshot with { UnmatchedLocations = [] }, labels).Should().BeNull();
    }

    [Fact]
    public void Blank_paths_disable_only_their_storage_tiers()
    {
        var options = CreateOptions();
        options.SecondaryBasePath = "  ";

        var roots = AudioGenreStorageCatalog.CreateConfiguredRoots(options);
        var enabledScopes = AudioGenreStorageCatalog.GetEnabledDataScopes(roots);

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
        AudioGenreStorageCatalog.GetEnabledDataScopes(Array.Empty<AudioStorageRoot>())
            .Should().Equal(LibraryDataScope.All);
    }

    private static AudioStorageOptions CreateOptions() => new()
    {
        CuratedBasePath = "C:\\Audio\\MUSIC",
        SecondaryBasePath = "D:\\Audio\\LESS GOOD",
        StagingBasePath = "E:\\Audio\\CD-RIP"
    };
}
