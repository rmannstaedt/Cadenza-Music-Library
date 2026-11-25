using FluentAssertions;
using Cadenza.Application.Filesystem;
using Cadenza.Presentation.Services;

namespace Cadenza.Tests;

// Checks that reveal and playback choose eligible retained occurrences and expose fallback confidence.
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
        target.SelectedRelativeFilePath.Should().Be("01 - Glassworks.flac");
        target.SelectedFilePath.Should().Be(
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
        var newTarget = CatalogDiscAudioTargetResolver.ResolvePlayable(
            state,
            42,
            LibraryDataScope.New);
        newTarget.Should().NotBeNull();
        newTarget!.RootKey.Should().Be(staging.Key);
        newTarget.Resolution.Should().Be(CatalogDiscAudioTargetResolution.FirstFileFallback);
        newTarget.DiscSpansActiveStorageRoles.Should().BeTrue();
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

    [Fact]
    public void Playable_target_uses_the_best_match_across_split_folders_in_the_winning_tier()
    {
        var music = Root(
            "ClassicalMusic",
            "MUSIC",
            @"F:\MUSIC\CLASSICAL",
            AudioStorageRootRole.Curated,
            0);
        var firstLocation = Location(music.Key, @"Beethoven\Disc 1 #0042", 42);
        var secondLocation = Location(music.Key, @"Beethoven\Disc 2 #0042", 42);
        var track = new AudioCatalogTrack(
            42,
            42,
            "Concertos",
            100,
            1,
            "Piano Concerto no. 1 in C major",
            "Classical",
            "Beethoven, Ludwig van",
            Opus: "15");
        var state = State(
            [music],
            [firstLocation, secondLocation],
            [
                File(firstLocation, "01 - Unrelated overture.flac", 1),
                File(secondLocation, "05 - Beethoven - Piano Concerto no. 1 in C major, op. 15.flac", 5)
            ],
            [track]);

        var target = CatalogDiscAudioTargetResolver.ResolvePlayable(state, 42, 100);

        target.Should().NotBeNull();
        target!.RelativeFolderPath.Should().Be(secondLocation.RelativeFolderPath);
        target.Resolution.Should().Be(CatalogDiscAudioTargetResolution.CredibleFileMatch);
        target.DiscSpansActiveStorageRoles.Should().BeFalse();
        target.SelectedRelativeFilePath.Should().Be(
            "05 - Beethoven - Piano Concerto no. 1 in C major, op. 15.flac");
    }

    [Fact]
    public void Haydn_trio_10_does_not_treat_trio_c1_as_a_credible_match()
    {
        var music = Root(
            "ClassicalMusic",
            "MUSIC",
            @"F:\MUSIC\CLASSICAL",
            AudioStorageRootRole.Curated,
            0);
        var location = Location(
            music.Key,
            @"Haydn\1581 Haydn - The Piano Trios\disc 1 - Trio 37, C1, 6, 39",
            1581);
        var track = new AudioCatalogTrack(
            1581,
            1581,
            "Haydn - The Piano Trios - Beaux Arts Trio",
            100,
            1,
            "Piano Trio no. 10 in E flat major",
            "Classical",
            "Haydn, Joseph",
            Opus: "Hob. XV 10");
        var state = State(
            [music],
            [location],
            [
                File(location, "01 - Piano Trio no. 37 in F major Hob XV - 1. Adagio.flac", 1),
                File(location, "04 - Piano Trio no. C1 in C major Hob XV - 1. Allegro Moderato.flac", 4)
            ],
            [track]);

        var target = CatalogDiscAudioTargetResolver.ResolvePlayable(state, 1581, 100);

        target.Should().NotBeNull();
        target!.Resolution.Should().Be(CatalogDiscAudioTargetResolution.FirstFileFallback);
        target.SelectedRelativeFilePath.Should().Be(
            "01 - Piano Trio no. 37 in F major Hob XV - 1. Adagio.flac");
    }

    [Fact]
    public void Playable_target_keeps_first_file_fallback_when_no_candidate_is_credible()
    {
        var music = Root(
            "ClassicalMusic",
            "MUSIC",
            @"F:\MUSIC\CLASSICAL",
            AudioStorageRootRole.Curated,
            0);
        var location = Location(music.Key, "Compilation #0042", 42);
        var track = new AudioCatalogTrack(
            42,
            42,
            "Compilation",
            100,
            1,
            "Unknown work",
            "Classical",
            "Unknown composer");
        var state = State(
            [music],
            [location],
            [
                File(location, "01 - First physical file.flac", 1),
                File(location, "02 - Another physical file.flac", 2)
            ],
            [track]);

        var target = CatalogDiscAudioTargetResolver.ResolvePlayable(state, 42, 100);

        target.Should().NotBeNull();
        target!.SelectedRelativeFilePath.Should().Be("01 - First physical file.flac");
        target.Resolution.Should().Be(CatalogDiscAudioTargetResolution.FirstFileFallback);
        target.DiscSpansActiveStorageRoles.Should().BeFalse();
    }

    [Fact]
    public void All_scope_stronger_match_outranks_fallback_in_a_preferred_role()
    {
        var music = Root(
            "ClassicalMusic",
            "MUSIC",
            @"F:\MUSIC\CLASSICAL",
            AudioStorageRootRole.Curated,
            0);
        var secondary = Root(
            "ClassicalMusicLessGood",
            "LESS GOOD",
            @"F:\MUSIC - LESS GOOD\CLASSICAL",
            AudioStorageRootRole.Secondary,
            1);
        var musicLocation = Location(music.Key, "Preferred #0042", 42);
        var secondaryLocation = Location(secondary.Key, "Matching #0042", 42);
        var track = new AudioCatalogTrack(
            42,
            42,
            "Concertos",
            100,
            1,
            "Piano Concerto no. 1",
            "Classical",
            "Beethoven, Ludwig van",
            Opus: "15");
        var state = State(
            [music, secondary],
            [musicLocation, secondaryLocation],
            [
                File(musicLocation, "01 - Unrelated.flac", 1),
                File(secondaryLocation, "01 - Beethoven - Piano Concerto no. 1, op. 15.flac", 1)
            ],
            [track]);

        var target = CatalogDiscAudioTargetResolver.ResolvePlayable(
            state,
            42,
            100,
            LibraryDataScope.All);

        target.Should().NotBeNull();
        target!.RootKey.Should().Be(secondary.Key);
        target.Resolution.Should().Be(CatalogDiscAudioTargetResolution.CredibleFileMatch);
        target.DiscSpansActiveStorageRoles.Should().BeTrue();
        target.SelectedRelativeFilePath.Should().Be(
            "01 - Beethoven - Piano Concerto no. 1, op. 15.flac");
    }

    [Fact]
    public void All_scope_finds_haydn_trio_in_lower_role_instead_of_preferred_role_fallback()
    {
        var music = Root(
            "ClassicalMusic",
            "MUSIC",
            @"F:\MUSIC\CLASSICAL",
            AudioStorageRootRole.Curated,
            0);
        var staging = Root(
            "ClassicalCdRip",
            "CD-RIP",
            @"F:\CD-RIP\CLASSICAL",
            AudioStorageRootRole.Staging,
            2);
        var musicLocation = Location(
            music.Key,
            @"Haydn\1581 Haydn - The Piano Trios - Beaux Arts Trio\disc 3 - Trio 34, 36, 38, f1, D major",
            1581);
        var stagingLocation = Location(
            staging.Key,
            @"Haydn\1581 Haydn - The Piano Trios - Beaux Arts Trio\disc 5 - Trio 7, 8, 9, 11",
            1581);
        var track = new AudioCatalogTrack(
            1581,
            1581,
            "The Piano Trios",
            700,
            1,
            "Piano Trio no. 7 in D major",
            "Classical",
            "Haydn, Joseph",
            Opus: "Hob. XV 7");
        var state = State(
            [music, staging],
            [musicLocation, stagingLocation],
            [
                File(musicLocation, "28 - Piano Trio no. 34 in E major Hob. XV - I. Allegro Moderato.flac", 28),
                File(musicLocation, "40 - Piano Trio in D major Hob. Deest - I. Allegro Molto.flac", 40),
                File(stagingLocation, "01 - Piano Trio no. 7 in D major Hob. XV - I. Andante Con Variazioni.flac", 1),
                File(stagingLocation, "02 - Piano Trio no. 7 in D major Hob. XV - II. Andante.flac", 2)
            ],
            [track]);

        var target = CatalogDiscAudioTargetResolver.ResolvePlayable(
            state,
            1581,
            700,
            LibraryDataScope.All);

        target.Should().NotBeNull();
        target!.RootKey.Should().Be(staging.Key);
        target.RelativeFolderPath.Should().Be(stagingLocation.RelativeFolderPath);
        target.SelectedRelativeFilePath.Should().Be(
            "01 - Piano Trio no. 7 in D major Hob. XV - I. Andante Con Variazioni.flac");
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
        IReadOnlyCollection<AudioFileLocationObservation> files,
        IReadOnlyCollection<AudioCatalogTrack>? catalogTracks = null) =>
        new(DateTime.UtcNow, roots, catalogTracks ?? [], locations, files);
}
