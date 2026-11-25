using FluentAssertions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Services;

namespace Cadenza.Tests;

// Checks that only confident evidence in a competing tier can hide a catalog track from the selected tier.
public sealed class CatalogTrackTierConfidenceIndexTests
{
    [Fact]
    public void A_match_only_in_the_current_tier_keeps_the_track_in_that_tier()
    {
        var track = Track(1, 101, "Piano Trio no. 7 in D major", "Hob. XV 7");
        var snapshot = Snapshot(
            [track],
            PrimeFile(track, "01 - Piano Trio no. 7 in D major Hob. XV - I. Andante.flac"));
        var index = new CatalogTrackTierConfidenceIndex(snapshot);

        index.IncludesTrack(track.TrackId, LibraryDataScope.Prime).Should().BeTrue();
        index.IncludesTrack(track.TrackId, LibraryDataScope.New).Should().BeFalse();
        index.IncludesTrack(track.TrackId, LibraryDataScope.SecondSort).Should().BeFalse();
    }

    [Fact]
    public void A_match_only_in_another_tier_hides_the_track_from_the_current_tier()
    {
        var track = Track(1, 101, "String Quartet in A major", "9.6");
        var snapshot = Snapshot(
            [track],
            PrimeFile(track, "01 - String Quartet op.9,6 in A major Hob.III-24 - 1 Moderato.flac"));
        var index = new CatalogTrackTierConfidenceIndex(snapshot);

        index.IncludesTrack(track.TrackId, LibraryDataScope.New).Should().BeFalse();
        index.GetConfidentMatchRoles(track.TrackId).Should().BeEquivalentTo(
            [AudioStorageRootRole.Curated]);
    }

    [Fact]
    public void Matches_in_both_tiers_keep_the_track_in_both_tiers()
    {
        var track = Track(1, 101, "Sonata no. 7 in D major", "10.3");
        var snapshot = Snapshot(
            [track],
            PrimeFile(track, "07 - Beethoven - Sonata No. 07 in D major, Op. 10.3 - I. Presto.flac"),
            NewFile(track, "01 Sonata no 7 in D major op 10.3.flac"));
        var index = new CatalogTrackTierConfidenceIndex(snapshot);

        index.IncludesTrack(track.TrackId, LibraryDataScope.Prime).Should().BeTrue();
        index.IncludesTrack(track.TrackId, LibraryDataScope.New).Should().BeTrue();
        index.IncludesTrack(track.TrackId, LibraryDataScope.SecondSort).Should().BeFalse();
    }

    [Fact]
    public void No_confident_match_anywhere_keeps_the_track_as_uncertain()
    {
        var track = Track(1, 101, "Piano Trio no. 10 in E flat major", "Hob. XV 10");
        var snapshot = Snapshot(
            [track],
            PrimeFile(track, "01 - Completely different work.flac"),
            NewFile(track, "02 - Another unrelated work.flac"));
        var index = new CatalogTrackTierConfidenceIndex(snapshot);

        index.IncludesTrack(track.TrackId, LibraryDataScope.Prime).Should().BeTrue();
        index.IncludesTrack(track.TrackId, LibraryDataScope.New).Should().BeTrue();
        index.IncludesTrack(track.TrackId, LibraryDataScope.SecondSort).Should().BeTrue();
        index.GetConfidentMatchRoles(track.TrackId).Should().BeEmpty();
    }

    [Fact]
    public void Unresolved_files_are_not_confident_tier_evidence()
    {
        var track = Track(1, 101, "Piano Trio no. 7 in D major", "Hob. XV 7");
        var unresolvedFile = PrimeFile(
            track,
            "01 - Piano Trio no. 7 in D major Hob. XV - I. Andante.flac") with
        {
            Status = AudioLocationStatus.Stale
        };
        var index = new CatalogTrackTierConfidenceIndex(Snapshot([track], unresolvedFile));

        index.GetConfidentMatchRoles(track.TrackId).Should().BeEmpty();
        index.IncludesTrack(track.TrackId, LibraryDataScope.New).Should().BeTrue();
    }

    [Fact]
    public void All_and_rows_without_a_catalog_track_identity_are_never_filtered()
    {
        var track = Track(1, 101, "Piano Trio no. 7 in D major", "Hob. XV 7");
        var index = new CatalogTrackTierConfidenceIndex(Snapshot(
            [track],
            PrimeFile(track, "01 - Piano Trio no. 7 in D major Hob. XV - I. Andante.flac")));

        index.IncludesTrack(track.TrackId, LibraryDataScope.All).Should().BeTrue();
        index.IncludesTrack(null, LibraryDataScope.New).Should().BeTrue();
        index.IncludesTrack(999, LibraryDataScope.New).Should().BeTrue();
    }

    private static AudioCatalogTrack Track(int discId, int trackId, string title, string opus) =>
        new(
            discId,
            1500 + discId,
            "Test disc",
            trackId,
            1,
            title,
            "Classical",
            "Composer",
            "Performer",
            opus);

    private static AudioFileLocationObservation PrimeFile(AudioCatalogTrack track, string fileName) =>
        File(track, "Prime", fileName);

    private static AudioFileLocationObservation NewFile(AudioCatalogTrack track, string fileName) =>
        File(track, "New", fileName);

    private static AudioFileLocationObservation File(
        AudioCatalogTrack track,
        string rootKey,
        string fileName)
    {
        var location = new AudioDiscLocationObservation(
            rootKey,
            $"Composer\\{track.DiscIndex} Test disc",
            track.DiscIndex,
            null,
            AudioFolderNamingFormat.Leading,
            AudioLocationStatus.Known,
            track.DiscId,
            DateTime.UtcNow,
            DateTime.UtcNow);

        return new AudioFileLocationObservation(
            location,
            fileName,
            1,
            AudioLocationStatus.Known,
            DateTime.UtcNow,
            DateTime.UtcNow);
    }

    private static AudioLocationSnapshotState Snapshot(
        IReadOnlyCollection<AudioCatalogTrack> tracks,
        params AudioFileLocationObservation[] files) =>
        new(
            DateTime.UtcNow,
            [
                new AudioStorageRoot("Prime", "PRIME", @"F:\MUSIC", AudioStorageRootRole.Curated, 0),
                new AudioStorageRoot("New", "NEW", @"F:\CD-RIP", AudioStorageRootRole.Staging, 1),
                new AudioStorageRoot("Second", "2nd SORT", @"F:\MUSIC - LESS GOOD", AudioStorageRootRole.Secondary, 2)
            ],
            tracks,
            files.Select(file => file.DiscLocation).Distinct().ToArray(),
            files);
}
