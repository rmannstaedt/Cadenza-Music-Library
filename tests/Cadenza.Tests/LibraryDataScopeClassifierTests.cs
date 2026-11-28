using FluentAssertions;
using Cadenza.Application.Filesystem;

namespace Cadenza.Tests;

// Checks tier membership for active, unavailable, and unresolved SQL location evidence.
public sealed class LibraryDataScopeClassifierTests
{
    [Fact]
    public void Role_scopes_include_only_known_locations_in_their_configured_role()
    {
        var snapshot = Snapshot(
            [
                Root("Music", AudioStorageRootRole.Curated),
                Root("Incoming", AudioStorageRootRole.Staging),
                Root("Secondary", AudioStorageRootRole.Secondary)
            ],
            [
                Location("Music", 1, AudioLocationStatus.Known),
                Location("Incoming", 2, AudioLocationStatus.Unverified),
                Location("Secondary", 3, AudioLocationStatus.Known)
            ],
            1, 2, 3);

        Classify(snapshot, LibraryDataScope.Prime).CatalogDiscIds.Should().BeEquivalentTo([1]);
        Classify(snapshot, LibraryDataScope.New).CatalogDiscIds.Should().BeEquivalentTo([2]);
        Classify(snapshot, LibraryDataScope.SecondSort).CatalogDiscIds.Should().BeEquivalentTo([3]);
        Classify(snapshot, LibraryDataScope.All).CatalogDiscIds.Should().BeEquivalentTo([1, 2, 3]);
    }

    [Fact]
    public void A_disc_with_multiple_active_roles_belongs_to_each_corresponding_scope()
    {
        var snapshot = Snapshot(
            [
                Root("Music", AudioStorageRootRole.Curated),
                Root("Incoming", AudioStorageRootRole.Staging),
                Root("Secondary", AudioStorageRootRole.Secondary)
            ],
            [
                Location("Music", 10, AudioLocationStatus.Known),
                Location("Incoming", 10, AudioLocationStatus.Known),
                Location("Secondary", 10, AudioLocationStatus.Known)
            ],
            10);

        Classify(snapshot, LibraryDataScope.Prime).IncludesCatalogDisc(10).Should().BeTrue();
        Classify(snapshot, LibraryDataScope.New).IncludesCatalogDisc(10).Should().BeTrue();
        Classify(snapshot, LibraryDataScope.SecondSort).IncludesCatalogDisc(10).Should().BeTrue();
    }

    [Fact]
    public void New_includes_catalog_discs_without_any_active_qualifying_location()
    {
        var snapshot = Snapshot(
            [Root("Music", AudioStorageRootRole.Curated)],
            [
                Location("Music", 1, AudioLocationStatus.Stale),
                Location("Music", 2, AudioLocationStatus.Missing)
            ],
            1, 2, 3);

        var membership = Classify(snapshot, LibraryDataScope.New);

        membership.CatalogDiscIds.Should().BeEquivalentTo([1, 2, 3]);
        Classify(snapshot, LibraryDataScope.Prime).CatalogDiscIds.Should().BeEmpty();
    }

    [Fact]
    public void Unresolved_evidence_remains_visible_in_new_when_an_active_location_exists_elsewhere()
    {
        var snapshot = Snapshot(
            [
                Root("Music", AudioStorageRootRole.Curated),
                Root("Incoming", AudioStorageRootRole.Staging)
            ],
            [
                Location("Music", 8, AudioLocationStatus.Known),
                Location("Incoming", 8, AudioLocationStatus.Stale)
            ],
            8);

        Classify(snapshot, LibraryDataScope.Prime).IncludesCatalogDisc(8).Should().BeTrue();
        var newMembership = Classify(snapshot, LibraryDataScope.New);
        newMembership.IncludesCatalogDisc(8).Should().BeFalse();
        newMembership.IncludesLocationEvidence(snapshot.DiscLocations.Last()).Should().BeTrue();
    }

    [Fact]
    public void Active_location_under_an_unknown_root_is_not_a_qualifying_location()
    {
        var snapshot = Snapshot(
            [Root("Music", AudioStorageRootRole.Curated)],
            [Location("RemovedRoot", 5, AudioLocationStatus.Known)],
            5);

        Classify(snapshot, LibraryDataScope.New).IncludesCatalogDisc(5).Should().BeTrue();
        Classify(snapshot, LibraryDataScope.Prime).IncludesCatalogDisc(5).Should().BeFalse();
    }

    [Theory]
    [InlineData(AudioLocationStatus.Stale, true)]
    [InlineData(AudioLocationStatus.Missing, true)]
    [InlineData(AudioLocationStatus.Known, false)]
    [InlineData(AudioLocationStatus.Unverified, true)]
    [InlineData(AudioLocationStatus.Unknown, false)]
    public void New_includes_only_unresolved_orphan_evidence(
        AudioLocationStatus status,
        bool expected)
    {
        var location = Location("Music", null, status);
        var membership = Classify(
            Snapshot([Root("Music", AudioStorageRootRole.Curated)], [location], 1),
            LibraryDataScope.New);

        membership.IncludesLocationEvidence(location).Should().Be(expected);
        Classify(
                Snapshot([Root("Music", AudioStorageRootRole.Curated)], [location], 1),
                LibraryDataScope.All)
            .IncludesLocationEvidence(location)
            .Should()
            .BeTrue();
    }

    [Fact]
    public void Unverified_location_is_new_fallback_and_not_active_in_its_storage_role()
    {
        var location = Location("Music", 6, AudioLocationStatus.Unverified);
        var snapshot = Snapshot(
            [Root("Music", AudioStorageRootRole.Curated)],
            [location],
            6);

        Classify(snapshot, LibraryDataScope.Prime).IncludesCatalogDisc(6).Should().BeFalse();
        var newMembership = Classify(snapshot, LibraryDataScope.New);
        newMembership.IncludesCatalogDisc(6).Should().BeTrue();
        newMembership.IncludesLocationEvidence(location).Should().BeTrue();
    }

    [Fact]
    public void New_includes_an_orphan_missing_file_even_when_its_unmatched_folder_is_active()
    {
        var orphanFolder = Location("Incoming", null, AudioLocationStatus.Known);
        var orphanFile = new AudioFileLocationObservation(
            orphanFolder,
            "01 - Missing.flac",
            1,
            AudioLocationStatus.Missing,
            DateTime.UtcNow,
            DateTime.UtcNow);
        var snapshot = Snapshot(
            [Root("Incoming", AudioStorageRootRole.Staging)],
            [orphanFolder],
            1);

        Classify(snapshot, LibraryDataScope.New)
            .IncludesLocationEvidence(orphanFile)
            .Should().BeTrue();
    }

    [Fact]
    public void A_selected_disc_keeps_evidence_from_its_other_physical_roles()
    {
        var musicLocation = Location("Music", 12, AudioLocationStatus.Known);
        var secondaryLocation = Location("Secondary", 12, AudioLocationStatus.Known);
        var membership = Classify(
            Snapshot(
                [
                    Root("Music", AudioStorageRootRole.Curated),
                    Root("Secondary", AudioStorageRootRole.Secondary)
                ],
                [musicLocation, secondaryLocation],
                12),
            LibraryDataScope.Prime);

        membership.IncludesLocationEvidence(musicLocation).Should().BeTrue();
        membership.IncludesLocationEvidence(secondaryLocation).Should().BeTrue();
    }

    [Fact]
    public void Classification_uses_catalog_disc_id_not_visible_disc_index()
    {
        var snapshot = new AudioLocationSnapshotState(
            DateTime.UtcNow,
            [Root("Music", AudioStorageRootRole.Curated)],
            [Track(discId: 41, discIndex: 9001)],
            [Location("Music", catalogDiscId: 41, AudioLocationStatus.Known, observedDiscIndex: 7)],
            []);

        var membership = Classify(snapshot, LibraryDataScope.Prime);

        membership.CatalogDiscIds.Should().BeEquivalentTo([41]);
        membership.IncludesCatalogDisc(9001).Should().BeFalse();
        membership.IncludesCatalogDisc(7).Should().BeFalse();
    }

    private static LibraryDataScopeMembership Classify(
        AudioLocationSnapshotState snapshot,
        LibraryDataScope scope) =>
        LibraryDataScopeClassifier.Classify(snapshot, scope);

    private static AudioLocationSnapshotState Snapshot(
        IReadOnlyCollection<AudioStorageRoot> roots,
        IReadOnlyCollection<AudioDiscLocationObservation> locations,
        params int[] catalogDiscIds) =>
        new(
            DateTime.UtcNow,
            roots,
            catalogDiscIds.Select(discId => Track(discId, discId + 1000)).ToArray(),
            locations,
            []);

    private static AudioStorageRoot Root(string key, AudioStorageRootRole role) =>
        new(key, key, $@"F:\{key}", role, (int)role);

    private static AudioDiscLocationObservation Location(
        string rootKey,
        int? catalogDiscId,
        AudioLocationStatus status,
        int? observedDiscIndex = null) =>
        new(
            rootKey,
            rootKey,
            observedDiscIndex ?? catalogDiscId ?? 999,
            null,
            AudioFolderNamingFormat.TrailingHash,
            status,
            catalogDiscId,
            DateTime.UtcNow,
            DateTime.UtcNow);

    private static AudioCatalogTrack Track(int discId, int discIndex) =>
        new(
            discId,
            discIndex,
            $"Disc {discIndex}",
            discId * 10,
            1,
            "Track",
            "Classical");
}
