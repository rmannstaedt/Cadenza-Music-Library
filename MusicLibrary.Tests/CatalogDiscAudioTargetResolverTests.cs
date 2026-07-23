using FluentAssertions;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Presentation.Services;

namespace MusicLibrary.Tests;

public sealed class CatalogDiscAudioTargetResolverTests
{
    [Fact]
    public void Playable_target_prefers_music_and_uses_the_first_ordered_physical_file()
    {
        var staging = Root(
            "NeoclassicalCdRip",
            "INCOMING",
            @"F:\CD-RIP\NEOCLASSICAL",
            AudioStorageRootRole.Staging,
            2);
        var music = Root(
            "NeoclassicalMusic",
            "MUSIC",
            @"F:\MUSIC\NEOCLASSICAL",
            AudioStorageRootRole.Curated,
            0);
        var stagingLocation = Location(staging.Key, "Glass\\1570 Piano Works", 42);
        var musicLocation = Location(music.Key, "Glass\\Philip Glass - Piano Works #1570", 42);
        var state = State(
            [staging, music],
            [stagingLocation, musicLocation],
            [
                File(musicLocation, "10 - Etude.flac", 10),
                File(stagingLocation, "01 - Opening.flac", 1),
                File(musicLocation, "02 - Opening.flac", 2),
                File(musicLocation, "01 - Glassworks.flac", 1)
            ]);

        var target = CatalogDiscAudioTargetResolver.ResolvePlayable(state, 42);

        target.Should().NotBeNull();
        target!.RootKey.Should().Be(music.Key);
        target.GenreFilter.Should().Be("Neoclassical");
        target.FolderPath.Should().Be(
            @"F:\MUSIC\NEOCLASSICAL\Glass\Philip Glass - Piano Works #1570");
        target.FirstRelativeFilePath.Should().Be("01 - Glassworks.flac");
        target.FirstFilePath.Should().Be(
            @"F:\MUSIC\NEOCLASSICAL\Glass\Philip Glass - Piano Works #1570\01 - Glassworks.flac");
    }

    [Fact]
    public void Playable_target_skips_a_preferred_folder_without_eligible_files()
    {
        var music = Root(
            "BaroqueMusic",
            "MUSIC",
            @"F:\MUSIC\BAROQUE",
            AudioStorageRootRole.Curated,
            0);
        var secondary = Root(
            "BaroqueMusicLessGood",
            "LESS GOOD",
            @"F:\MUSIC - LESS GOOD\BAROQUE",
            AudioStorageRootRole.Secondary,
            1);
        var musicLocation = Location(music.Key, "Bach\\Bach #0008", 8);
        var secondaryLocation = Location(secondary.Key, "Bach\\Bach #0008", 8);
        var state = State(
            [music, secondary],
            [musicLocation, secondaryLocation],
            [File(secondaryLocation, "01 - Concerto.flac", 1)]);

        CatalogDiscAudioTargetResolver.ResolvePlayable(state, 8)!
            .RootKey.Should().Be(secondary.Key);
        CatalogDiscAudioTargetResolver.ResolveFolder(state, 8)!
            .RootKey.Should().Be(music.Key);
    }

    [Fact]
    public void Unknown_or_missing_inventory_has_no_external_action_target()
    {
        var music = Root(
            "BaroqueMusic",
            "MUSIC",
            @"F:\MUSIC\BAROQUE",
            AudioStorageRootRole.Curated,
            0);
        var unknownLocation = Location(music.Key, "Bach\\Bach #0008", 8) with
        {
            Status = AudioLocationStatus.Unknown
        };
        var state = State([music], [unknownLocation], []);

        CatalogDiscAudioTargetResolver.ResolveFolder(state, 8).Should().BeNull();
        CatalogDiscAudioTargetResolver.ResolvePlayable(state, 8).Should().BeNull();
        CatalogDiscAudioTargetResolver.ResolveFolder(state, 999).Should().BeNull();
    }

    [Fact]
    public void Scoped_targets_use_only_the_selected_storage_role()
    {
        var music = Root(
            "NeoclassicalMusic",
            "MUSIC",
            @"F:\MUSIC\NEOCLASSICAL",
            AudioStorageRootRole.Curated,
            0);
        var staging = Root(
            "NeoclassicalCdRip",
            "INCOMING",
            @"F:\CD-RIP\NEOCLASSICAL",
            AudioStorageRootRole.Staging,
            2);
        var secondary = Root(
            "NeoclassicalMusicLessGood",
            "LESS GOOD",
            @"F:\MUSIC - LESS GOOD\NEOCLASSICAL",
            AudioStorageRootRole.Secondary,
            1);
        var musicLocation = Location(music.Key, "Music folder", 42);
        var stagingLocation = Location(staging.Key, "Incoming folder", 42);
        var secondaryLocation = Location(secondary.Key, "Second folder", 42);
        var state = State(
            [music, staging, secondary],
            [musicLocation, stagingLocation, secondaryLocation],
            [
                File(musicLocation, "01 - Music.flac", 1),
                File(stagingLocation, "01 - Incoming.flac", 1),
                File(secondaryLocation, "01 - Second.flac", 1)
            ]);

        CatalogDiscAudioTargetResolver.ResolvePlayable(state, 42, LibraryDataScope.Prime)!
            .RootKey.Should().Be(music.Key);
        CatalogDiscAudioTargetResolver.ResolvePlayable(state, 42, LibraryDataScope.New)!
            .RootKey.Should().Be(staging.Key);
        CatalogDiscAudioTargetResolver.ResolvePlayable(state, 42, LibraryDataScope.SecondSort)!
            .RootKey.Should().Be(secondary.Key);
    }

    [Fact]
    public void Scoped_playable_target_does_not_fall_back_to_another_role()
    {
        var music = Root(
            "BaroqueMusic",
            "MUSIC",
            @"F:\MUSIC\BAROQUE",
            AudioStorageRootRole.Curated,
            0);
        var staging = Root(
            "BaroqueCdRip",
            "INCOMING",
            @"F:\CD-RIP\BAROQUE",
            AudioStorageRootRole.Staging,
            2);
        var musicLocation = Location(music.Key, "Music folder", 8);
        var stagingLocation = Location(staging.Key, "Incoming folder", 8);
        var state = State(
            [music, staging],
            [musicLocation, stagingLocation],
            [File(musicLocation, "01 - Music.flac", 1)]);

        CatalogDiscAudioTargetResolver.ResolvePlayable(state, 8, LibraryDataScope.New)
            .Should().BeNull();
        CatalogDiscAudioTargetResolver.ResolvePlayable(state, 8, LibraryDataScope.All)!
            .RootKey.Should().Be(music.Key);
        CatalogDiscAudioTargetResolver.ResolveFolder(state, 8, LibraryDataScope.New)!
            .RootKey.Should().Be(staging.Key);
    }

    [Fact]
    public void Scoped_target_rejects_stale_occurrences_that_all_can_still_reveal()
    {
        var staging = Root(
            "BaroqueCdRip",
            "INCOMING",
            @"F:\CD-RIP\BAROQUE",
            AudioStorageRootRole.Staging,
            2);
        var staleLocation = Location(staging.Key, "Stale folder", 8) with
        {
            Status = AudioLocationStatus.Stale
        };
        var state = State([staging], [staleLocation], []);

        CatalogDiscAudioTargetResolver.ResolveFolder(state, 8, LibraryDataScope.New)
            .Should().BeNull();
        CatalogDiscAudioTargetResolver.ResolveFolder(state, 8, LibraryDataScope.All)
            .Should().NotBeNull();
    }

    private static AudioStorageRoot Root(
        string key,
        string name,
        string path,
        AudioStorageRootRole role,
        int priority) =>
        new(key, name, path, role, priority);

    private static AudioDiscLocationObservation Location(string rootKey, string path, int discId) =>
        new(
            rootKey,
            path,
            discId,
            null,
            AudioFolderNamingFormat.TrailingHash,
            AudioLocationStatus.Known,
            discId,
            DateTime.UtcNow,
            DateTime.UtcNow);

    private static AudioFileLocationObservation File(
        AudioDiscLocationObservation location,
        string path,
        int? number) =>
        new(
            location,
            path,
            number,
            AudioLocationStatus.Known,
            DateTime.UtcNow,
            DateTime.UtcNow);

    private static AudioLocationSnapshotState State(
        IReadOnlyCollection<AudioStorageRoot> roots,
        IReadOnlyCollection<AudioDiscLocationObservation> locations,
        IReadOnlyCollection<AudioFileLocationObservation> files) =>
        new(DateTime.UtcNow, roots, [], locations, files);
}
