using FluentAssertions;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;

namespace Cadenza.Tests;

// Checks editor validation, catalog identity, transactional edits, and post-commit snapshot publication.
public sealed class CadenzaEditingServiceBusinessRuleTests
{
    [Fact]
    public async Task Metadata_save_can_commit_while_a_disc_renumber_is_blocked_by_a_scan()
    {
        var repository = new FakeDiscRepository();
        var disc = CreateValidDisc();
        repository.Discs.Add(new Disc { Id = disc.Id, DiscIndex = disc.DiscIndex });
        var service = new CadenzaEditingService(repository, new BusyLocationAdmission());
        var cancellationToken = TestContext.Current.CancellationToken;

        await service.SaveDiscAsync(disc, cancellationToken);
        repository.UpdateDiscCallCount.Should().Be(1);

        disc.DiscIndex++;
        var attempt = () => service.SaveDiscAsync(disc, cancellationToken);
        await attempt.Should().ThrowAsync<InvalidOperationException>().WithMessage("*scan is in progress*");
        repository.UpdateDiscCallCount.Should().Be(1);
    }

    [Fact]
    public async Task Save_publishes_file_location_snapshot_only_after_repository_commit_returns()
    {
        var repository = new FakeDiscRepository();
        var publisher = new FakeSnapshotPublisher(() => repository.UpdatedDisc.Should().NotBeNull());
        var service = new CadenzaEditingService(repository, TestAudioLocationOperationAdmission.Instance, publisher);

        await service.SaveDiscAsync(CreateValidDisc(), TestContext.Current.CancellationToken);

        publisher.PublishCount.Should().Be(1);
    }

    [Fact]
    public async Task Save_remains_successful_when_post_commit_snapshot_publication_warns()
    {
        var repository = new FakeDiscRepository();
        var publisher = new FakeSnapshotPublisher(
            result: AudioLocationPublicationResult.Warning("saved, display stale"));
        var service = new CadenzaEditingService(repository, TestAudioLocationOperationAdmission.Instance, publisher);

        await service.SaveDiscAsync(CreateValidDisc(), TestContext.Current.CancellationToken);

        repository.UpdatedDisc.Should().NotBeNull();
        publisher.PublishCount.Should().Be(1);
    }

    [Fact]
    public async Task Persistence_failure_propagates_and_does_not_publish_snapshot()
    {
        var repository = new FakeDiscRepository { UpdateException = new IOException("database failed") };
        var publisher = new FakeSnapshotPublisher();
        var service = new CadenzaEditingService(repository, TestAudioLocationOperationAdmission.Instance, publisher);

        var action = () => service.SaveDiscAsync(CreateValidDisc(), TestContext.Current.CancellationToken);

        await action.Should().ThrowAsync<IOException>().WithMessage("database failed");
        publisher.PublishCount.Should().Be(0);
    }

    [Fact]
    public async Task Save_rejects_non_positive_disc_number()
    {
        var repository = new FakeDiscRepository();
        var service = new CadenzaEditingService(repository, TestAudioLocationOperationAdmission.Instance);
        var disc = CreateValidDisc();
        disc.DiscIndex = 0;

        var act = () => service.SaveDiscAsync(disc);

        var exception = await act.Should().ThrowAsync<CadenzaValidationException>();
        exception.Which.Errors.Should().Contain("CD index must be a positive number.");
        repository.UpdatedDisc.Should().BeNull();
    }

    [Fact]
    public async Task Save_rejects_duplicate_disc_number()
    {
        var repository = new FakeDiscRepository
        {
            DuplicateDiscIndexExists = true
        };
        var service = new CadenzaEditingService(repository, TestAudioLocationOperationAdmission.Instance);
        var disc = CreateValidDisc();

        var act = () => service.SaveDiscAsync(disc);

        var exception = await act.Should().ThrowAsync<CadenzaValidationException>();
        exception.Which.Errors.Should().Contain("Disc id must be unique.");
        repository.UpdatedDisc.Should().BeNull();
    }

    [Fact]
    public async Task Save_rejects_blank_disc_title()
    {
        var repository = new FakeDiscRepository();
        var service = new CadenzaEditingService(repository, TestAudioLocationOperationAdmission.Instance);
        var disc = CreateValidDisc();
        disc.Title = " ";

        var act = () => service.SaveDiscAsync(disc);

        var exception = await act.Should().ThrowAsync<CadenzaValidationException>();
        exception.Which.Errors.Should().Contain("Disc title is required.");
        repository.UpdatedDisc.Should().BeNull();
    }

    [Fact]
    public async Task Save_rejects_disc_without_tracks()
    {
        var repository = new FakeDiscRepository();
        var service = new CadenzaEditingService(repository, TestAudioLocationOperationAdmission.Instance);
        var disc = CreateValidDiscWithoutTracks();

        var act = () => service.SaveDiscAsync(disc);

        var exception = await act.Should().ThrowAsync<CadenzaValidationException>();
        exception.Which.Errors.Should().Contain("At least one track is required.");
        repository.UpdatedDisc.Should().BeNull();
    }

    [Fact]
    public async Task Save_rejects_track_without_title_or_valid_genre()
    {
        var repository = new FakeDiscRepository();
        var service = new CadenzaEditingService(repository, TestAudioLocationOperationAdmission.Instance);
        var disc = CreateValidDisc();
        disc.Tracks[0].Title = "";
        disc.Tracks[0].Genre = "";

        var act = () => service.SaveDiscAsync(disc);

        var exception = await act.Should().ThrowAsync<CadenzaValidationException>();
        exception.Which.Errors.Should().Contain(new[]
        {
            "Track 1 title is required.",
            "Track 1 genre is required."
        });
        repository.UpdatedDisc.Should().BeNull();
    }

    [Fact]
    public async Task Save_rejects_internal_other_track_genre()
    {
        var repository = new FakeDiscRepository();
        var service = new CadenzaEditingService(repository, TestAudioLocationOperationAdmission.Instance);
        var disc = CreateValidDisc();
        disc.Tracks[0].Genre = "Other";

        var act = () => service.SaveDiscAsync(disc);

        var exception = await act.Should().ThrowAsync<CadenzaValidationException>();
        exception.Which.Errors.Should().Contain("Track 1 genre is required.");
        repository.UpdatedDisc.Should().BeNull();
    }

    [Fact]
    public void User_selectable_track_genres_are_the_canonical_genre_set()
    {
        var canonicalGenreDisplays = new[]
        {
            "Baroque",
            "Christmas",
            "Classical",
            "Classical Compilations",
            "Ethnic",
            "Folk",
            "Gregorian",
            "Heavy Metal",
            "Jazz & Neo",
            "Modern",
            "Modern Compilations",
            "Musical & Plays",
            "Neoclassical",
            "New Age",
            "Russian",
            "Singer-Songwriter",
            "Sounds & Other",
            "Techno"
        };

        EnumDisplay.UserSelectableTrackGenres
            .Select(EnumDisplay.FromTrackGenre)
            .Should().Equal(canonicalGenreDisplays);

        BuiltInGenres.Definitions.Select(definition => definition.Key)
            .Should().BeEquivalentTo(EnumDisplay.UserSelectableTrackGenres);
    }

    [Fact]
    public async Task Save_rejects_track_without_composer_or_performed_by()
    {
        var repository = new FakeDiscRepository();
        var service = new CadenzaEditingService(repository, TestAudioLocationOperationAdmission.Instance);
        var disc = CreateValidDisc();
        disc.Tracks[0].Composer = "";
        disc.Tracks[0].PerformedBy = "";

        var act = () => service.SaveDiscAsync(disc);

        var exception = await act.Should().ThrowAsync<CadenzaValidationException>();
        exception.Which.Errors.Should().Contain("Track 1 composer or performed by is required.");
        repository.UpdatedDisc.Should().BeNull();
    }

    [Fact]
    public async Task Save_applies_the_standard_credit_rule_to_sounds_other()
    {
        var repository = new FakeDiscRepository();
        var service = new CadenzaEditingService(repository, TestAudioLocationOperationAdmission.Instance);
        var disc = CreateValidDisc();
        disc.Tracks[0].Genre = "Sounds & Other";
        disc.Tracks[0].Composer = "";
        disc.Tracks[0].PerformedBy = "";

        var save = () => service.SaveDiscAsync(disc, TestContext.Current.CancellationToken);
        var error = await save.Should().ThrowAsync<CadenzaValidationException>();
        error.Which.Errors.Should().Contain("Track 1 composer or performed by is required.");
        repository.UpdatedDisc.Should().BeNull();
    }

    [Theory]
    [InlineData("<anonymous>", "")]
    [InlineData("<traditional>", "")]
    [InlineData("", "<unknown>")]
    public async Task Save_accepts_allowed_unknown_or_traditional_person_placeholders(
        string composer,
        string performedBy)
    {
        var repository = new FakeDiscRepository();
        var service = new CadenzaEditingService(repository, TestAudioLocationOperationAdmission.Instance);
        var disc = CreateValidDisc();
        disc.Tracks[0].Composer = composer;
        disc.Tracks[0].PerformedBy = performedBy;

        await service.SaveDiscAsync(disc, TestContext.Current.CancellationToken);

        repository.UpdatedDisc.Should().NotBeNull();
    }

    [Theory]
    [InlineData("file")]
    [InlineData("blu-ray")]
    public async Task Save_accepts_audio_media_without_a_known_format_and_clears_dependent_metadata(
        string media)
    {
        var repository = new FakeDiscRepository();
        var service = new CadenzaEditingService(repository, TestAudioLocationOperationAdmission.Instance);
        var disc = CreateValidDisc();
        disc.Media = media;
        disc.FileFormat = string.Empty;
        disc.FileSampleRate = "96 kHz";
        disc.FileBitDepth = "24 bit";
        disc.FileCodec = "Opus";
        disc.FileBitRate = "320 kbps";

        await service.SaveDiscAsync(disc, TestContext.Current.CancellationToken);

        repository.UpdatedDisc.Should().NotBeNull();
        repository.UpdatedDisc!.FileFormat.Should().Be(DiscFileFormat.Unknown);
        repository.UpdatedDisc.FileSampleRate.Should().BeNull();
        repository.UpdatedDisc.FileBitDepth.Should().BeNull();
        repository.UpdatedDisc.FileCodec.Should().BeNull();
        repository.UpdatedDisc.FileBitRate.Should().BeNull();
    }

    [Theory]
    [InlineData("Classic", nameof(TrackGenre.Classical))]
    [InlineData("Classical", nameof(TrackGenre.Classical))]
    [InlineData("Heavy Metal", nameof(TrackGenre.HeavyMetal))]
    [InlineData("Jazz & Neo", nameof(TrackGenre.JazzNeo))]
    [InlineData("Musical", nameof(TrackGenre.MusicalPlays))]
    [InlineData("Musical & Plays", nameof(TrackGenre.MusicalPlays))]
    [InlineData("New Age", nameof(TrackGenre.NewAge))]
    [InlineData("Singer-Songwriter", nameof(TrackGenre.SingerSongwriter))]
    [InlineData("Classical Compilations", nameof(TrackGenre.ClassicCompilations))]
    [InlineData("Classic Compilations", nameof(TrackGenre.ClassicCompilations))]
    [InlineData("Modern Compilations", nameof(TrackGenre.Compilations))]
    public async Task Save_accepts_display_track_genre_names(
        string genre,
        string expectedGenre)
    {
        var repository = new FakeDiscRepository();
        var service = new CadenzaEditingService(repository, TestAudioLocationOperationAdmission.Instance);
        var disc = CreateValidDisc();
        disc.Tracks[0].Genre = genre;

        await service.SaveDiscAsync(disc, TestContext.Current.CancellationToken);

        repository.UpdatedDisc.Should().NotBeNull();
        repository.UpdatedDisc!.Tracks.Single().Genre.Key.Should().Be(expectedGenre);
    }

    [Fact]
    public async Task Saving_disc_preserves_internal_identity_and_track_relationships()
    {
        var repository = new FakeDiscRepository();
        var service = new CadenzaEditingService(repository, TestAudioLocationOperationAdmission.Instance);
        var disc = CreateValidDisc(id: 10, discIndex: 100, trackId: 1000);
        disc.DiscIndex = 101;

        await service.SaveDiscAsync(disc, TestContext.Current.CancellationToken);

        repository.UpdatedDisc.Should().NotBeNull();
        repository.UpdatedDisc!.Id.Should().Be(10);
        repository.UpdatedDisc.DiscIndex.Should().Be(101);
        repository.UpdatedDisc.Tracks.Should().ContainSingle();
        repository.UpdatedDisc.Tracks.Single().DiscId.Should().Be(10);
    }

    [Fact]
    public async Task Creating_new_disc_assigns_increment_of_highest_existing_disc_number()
    {
        var repository = new FakeDiscRepository
        {
            NextDiscIndex = 236
        };
        var service = new CadenzaEditingService(repository, TestAudioLocationOperationAdmission.Instance);
        var disc = CreateValidDisc(id: 0, discIndex: 0, trackId: 0);

        await service.CreateDiscWithTrackAsync(disc, TestContext.Current.CancellationToken);

        disc.DiscIndex.Should().Be(0);
        repository.AddedDisc.Should().NotBeNull();
        repository.AddedDisc!.DiscIndex.Should().Be(236);
        repository.AddedDisc.Tracks.Should().ContainSingle();
        repository.AddedDisc.Tracks.Single().DiscId.Should().Be(repository.AddedDisc.Id);
    }

    [Fact]
    public async Task Creating_invalid_new_disc_does_not_allocate_disc_number()
    {
        var repository = new FakeDiscRepository
        {
            NextDiscIndex = 236
        };
        var service = new CadenzaEditingService(repository, TestAudioLocationOperationAdmission.Instance);
        var disc = CreateValidDisc(id: 0, discIndex: 0, trackId: 0);
        disc.Title = "";

        var act = () => service.CreateDiscWithTrackAsync(disc, TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<CadenzaValidationException>();
        repository.NextDiscIndexRequestCount.Should().Be(0);
        repository.AddedDisc.Should().BeNull();
    }

    [Fact]
    public async Task Updating_disc_while_adding_track_uses_atomic_repository_operation()
    {
        var repository = new FakeDiscRepository();
        var service = new CadenzaEditingService(repository, TestAudioLocationOperationAdmission.Instance);
        var disc = CreateValidDisc();
        disc.Title = "Updated disc title";
        var track = new TrackEditorModel
        {
            Genre = "Baroque",
            Title = "New track",
            Composer = "Johann Sebastian Bach"
        };

        var identity = await service.UpdateDiscAndAddTrackAsync(
            disc,
            track,
            TestContext.Current.CancellationToken);

        repository.AtomicDiscAndTrackUpdateCallCount.Should().Be(1);
        repository.UpdateDiscCallCount.Should().Be(0);
        repository.UpdatedDisc.Should().NotBeNull();
        repository.UpdatedDisc!.Title.Should().Be("Updated disc title");
        identity.Should().Be(new SavedTrackIdentity(disc.Id, 1100));
    }

    [Fact]
    public async Task Selection_edit_updates_selected_tracks_and_moves_to_existing_disc_index()
    {
        var sourceDisc = CreateDomainDisc(id: 1, discIndex: 100, trackId: 11);
        var targetDisc = CreateDomainDisc(id: 2, discIndex: 200, trackId: 21);
        var repository = new FakeDiscRepository();
        repository.Discs.AddRange(new[] { sourceDisc, targetDisc });
        var service = new CadenzaEditingService(repository, TestAudioLocationOperationAdmission.Instance);

        var result = await service.UpdateTrackSelectionAsync(new TrackSelectionEditModel
        {
            TrackIds = new[] { 11 },
            ApplyDiscIndex = true,
            DiscIndex = 200,
            ApplyTrackTitle = true,
            TrackTitle = "Moved title",
            ApplyTrackOpus = true,
            TrackOpus = "Moved opus",
            ApplyConductor = true,
            Conductor = "New Conductor"
        }, TestContext.Current.CancellationToken);

        repository.CreatedDisc.Should().BeNull();
        result.FirstDiscId.Should().Be(2);
        result.FirstTrackId.Should().Be(11);
        repository.UpdatedTracks.Should().ContainSingle()
            .Which.Should().Match<Track>(track =>
                track.Id == 11
                && track.DiscId == 2
                && track.Title == "Moved title"
                && track.Opus == "Moved opus"
                && track.Conductor == "New Conductor");
    }

    [Fact]
    public async Task Selection_edit_persists_disc_and_track_changes_through_single_batch_update()
    {
        var sourceDisc = CreateDomainDisc(id: 1, discIndex: 100, trackId: 11);
        var repository = new FakeDiscRepository();
        repository.Discs.Add(sourceDisc);
        var service = new CadenzaEditingService(repository, TestAudioLocationOperationAdmission.Instance);

        await service.UpdateTrackSelectionAsync(new TrackSelectionEditModel
        {
            TrackIds = new[] { 11 },
            ApplyDiscTitle = true,
            DiscTitle = "Updated Disc",
            ApplyDiscFiledUnder = true,
            DiscFiledUnder = "Updated Filed Under",
            ApplyConductor = true,
            Conductor = "New Conductor"
        }, TestContext.Current.CancellationToken);

        repository.UpdateDiscCallCount.Should().Be(0);
        repository.BatchUpdateCallCount.Should().Be(1);
        repository.UpdatedDisc.Should().NotBeNull();
        repository.UpdatedDisc!.Title.Should().Be("Updated Disc");
        repository.UpdatedDisc.FiledUnder.Should().Be("Updated Filed Under");
        repository.UpdatedTracks.Should().ContainSingle()
            .Which.Conductor.Should().Be("New Conductor");
    }

    [Fact]
    public async Task Selection_edit_creates_new_disc_from_source_disc_when_target_index_does_not_exist()
    {
        var sourceDisc = CreateDomainDisc(id: 1, discIndex: 100, trackId: 11);
        var repository = new FakeDiscRepository();
        repository.Discs.Add(sourceDisc);
        var service = new CadenzaEditingService(repository, TestAudioLocationOperationAdmission.Instance);

        await service.UpdateTrackSelectionAsync(new TrackSelectionEditModel
        {
            TrackIds = new[] { 11 },
            ApplyDiscIndex = true,
            DiscIndex = 300,
            ApplyOrchestra = true,
            Orchestra = "New Orchestra"
        }, TestContext.Current.CancellationToken);

        repository.CreatedDisc.Should().NotBeNull();
        repository.CreatedDisc!.DiscIndex.Should().Be(300);
        repository.CreatedDisc.Title.Should().Be(sourceDisc.Title);
        repository.UpdatedTracks.Should().ContainSingle()
            .Which.Should().Match<Track>(track =>
                track.Id == 11
                && track.DiscId == repository.CreatedDisc.Id
                && track.Orchestra == "New Orchestra");
    }

    [Fact]
    public async Task Selection_edit_rejects_creating_new_disc_from_multiple_source_discs()
    {
        var repository = new FakeDiscRepository();
        repository.Discs.AddRange(new[]
        {
            CreateDomainDisc(id: 1, discIndex: 100, trackId: 11),
            CreateDomainDisc(id: 2, discIndex: 200, trackId: 21)
        });
        var service = new CadenzaEditingService(repository, TestAudioLocationOperationAdmission.Instance);

        var act = () => service.UpdateTrackSelectionAsync(new TrackSelectionEditModel
        {
            TrackIds = new[] { 11, 21 },
            ApplyDiscIndex = true,
            DiscIndex = 300
        }, TestContext.Current.CancellationToken);

        var exception = await act.Should().ThrowAsync<CadenzaValidationException>();
        exception.Which.Errors.Should().Contain("A new disc index can only be created from tracks on one source disc.");
        repository.UpdatedTracks.Should().BeEmpty();
    }

    [Fact]
    public async Task Selection_edit_rejects_explicit_non_positive_disc_index()
    {
        var repository = new FakeDiscRepository();
        repository.Discs.Add(CreateDomainDisc(id: 1, discIndex: 100, trackId: 11));
        var service = new CadenzaEditingService(repository, TestAudioLocationOperationAdmission.Instance);

        var act = () => service.UpdateTrackSelectionAsync(new TrackSelectionEditModel
        {
            TrackIds = new[] { 11 },
            ApplyDiscIndex = true,
            DiscIndex = 0
        }, TestContext.Current.CancellationToken);

        var exception = await act.Should().ThrowAsync<CadenzaValidationException>();
        exception.Which.Errors.Should().Contain("CD index must be a positive number.");
        repository.UpdatedTracks.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_track_plan_warns_when_selected_track_is_last_track_on_disc()
    {
        var repository = new FakeDiscRepository();
        repository.Discs.Add(CreateDomainDisc(id: 1, discIndex: 100, trackId: 11));
        var service = new CadenzaEditingService(repository, TestAudioLocationOperationAdmission.Instance);

        var plan = await service.PreviewDeleteTracksAsync(new[] { 11 }, TestContext.Current.CancellationToken);

        plan.Tracks.Should().ContainSingle()
            .Which.TrackId.Should().Be(11);
        plan.Discs.Should().ContainSingle()
            .Which.Should().Match<DeleteDiscModel>(disc =>
                disc.DiscId == 1
                && disc.DiscIndex == 100
                && disc.TrackCount == 1);
    }

    [Fact]
    public async Task Delete_track_keeps_disc_when_other_tracks_remain()
    {
        var repository = new FakeDiscRepository();
        var disc = CreateDomainDisc(id: 1, discIndex: 100, trackId: 11);
        disc.Tracks.Add(new Track
        {
            Id = 12,
            DiscId = disc.Id,
            Genre = Cadenza.Domain.Enums.TrackGenre.Baroque,
            Title = "Track 12",
            Composer = "Johann Sebastian Bach"
        });
        repository.Discs.Add(disc);
        var service = new CadenzaEditingService(repository, TestAudioLocationOperationAdmission.Instance);

        var result = await service.DeleteTracksAsync(new[] { 11 }, TestContext.Current.CancellationToken);

        result.Should().Be(new DeleteResultModel(1, 0));
        repository.DeletedTrackIds.Should().Equal(11);
        repository.DeletedDiscIds.Should().BeEmpty();
    }

    [Fact]
    public async Task Delete_last_track_deletes_disc_instead_of_orphaning_empty_disc()
    {
        var repository = new FakeDiscRepository();
        repository.Discs.Add(CreateDomainDisc(id: 1, discIndex: 100, trackId: 11));
        var service = new CadenzaEditingService(repository, TestAudioLocationOperationAdmission.Instance);

        var result = await service.DeleteTracksAsync(new[] { 11 }, TestContext.Current.CancellationToken);

        result.Should().Be(new DeleteResultModel(1, 1));
        repository.DeletedTrackIds.Should().BeEmpty();
        repository.DeletedDiscIds.Should().Equal(1);
    }

    [Fact]
    public async Task Delete_tracks_deletes_only_empty_discs_and_keeps_other_disc_track_deletes_explicit()
    {
        var repository = new FakeDiscRepository();
        repository.Discs.Add(CreateDomainDisc(id: 1, discIndex: 100, trackId: 11));
        var discWithRemainingTrack = CreateDomainDisc(id: 2, discIndex: 200, trackId: 21);
        discWithRemainingTrack.Tracks.Add(new Track
        {
            Id = 22,
            DiscId = discWithRemainingTrack.Id,
            Genre = Cadenza.Domain.Enums.TrackGenre.Baroque,
            Title = "Track 22",
            Composer = "Johann Sebastian Bach"
        });
        repository.Discs.Add(discWithRemainingTrack);
        var service = new CadenzaEditingService(repository, TestAudioLocationOperationAdmission.Instance);

        var result = await service.DeleteTracksAsync(new[] { 11, 21 }, TestContext.Current.CancellationToken);

        result.Should().Be(new DeleteResultModel(2, 1));
        repository.DeletedTrackIds.Should().Equal(21);
        repository.DeletedDiscIds.Should().Equal(1);
    }

    [Fact]
    public async Task Delete_disc_deletes_disc_and_counts_tracks()
    {
        var repository = new FakeDiscRepository();
        var disc = CreateDomainDisc(id: 1, discIndex: 100, trackId: 11);
        disc.Tracks.Add(new Track
        {
            Id = 12,
            DiscId = disc.Id,
            Genre = Cadenza.Domain.Enums.TrackGenre.Baroque,
            Title = "Track 12",
            Composer = "Johann Sebastian Bach"
        });
        repository.Discs.Add(disc);
        var service = new CadenzaEditingService(repository, TestAudioLocationOperationAdmission.Instance);

        var result = await service.DeleteDiscAsync(1, TestContext.Current.CancellationToken);

        result.Should().Be(new DeleteResultModel(2, 1));
        repository.DeletedTrackIds.Should().BeEmpty();
        repository.DeletedDiscIds.Should().Equal(1);
    }

    private static DiscEditorModel CreateValidDisc(
        int id = 10,
        int discIndex = 100,
        int trackId = 1000)
    {
        var disc = CreateValidDiscWithoutTracks(id, discIndex);
        disc.Tracks.Add(new TrackEditorModel
        {
            Id = trackId,
            DiscId = id,
            Genre = "Baroque",
            Title = "Concerto",
            Composer = "Johann Sebastian Bach"
        });

        return disc;
    }

    private static DiscEditorModel CreateValidDiscWithoutTracks(
        int id = 10,
        int discIndex = 100)
    {
        return new DiscEditorModel
        {
            Id = id,
            DiscIndex = discIndex,
            Title = "Bach Works",
            Label = "Archiv"
        };
    }

    private static Disc CreateDomainDisc(int id, int discIndex, int trackId)
    {
        var disc = new Disc
        {
            Id = id,
            DiscIndex = discIndex,
            Title = $"Disc {discIndex}",
            Label = "Archiv"
        };
        disc.Tracks.Add(new Track
        {
            Id = trackId,
            DiscId = id,
            Genre = Cadenza.Domain.Enums.TrackGenre.Baroque,
            Title = $"Track {trackId}",
            Composer = "Johann Sebastian Bach"
        });
        return disc;
    }

    // Represents a held location lease while catalog-only writes remain available.
    private sealed class BusyLocationAdmission : IAudioLocationOperationAdmission
    {
        public ValueTask<IAsyncDisposable> AcquireAsync(
            CancellationToken cancellationToken = default,
            bool waitForAvailability = false,
            bool allowIncompleteJournal = false) =>
            throw new InvalidOperationException("A filepath scan is in progress.");
    }

    // Captures editor mutations and injects persistence failures or allocated identities for business-rule assertions.
    private sealed class FakeDiscRepository : IDiscRepository
    {
        public bool DuplicateDiscIndexExists { get; init; }

        public Exception? UpdateException { get; init; }

        public int NextDiscIndex { get; init; } = 101;

        public List<Disc> Discs { get; } = new();

        public Disc? AddedDisc { get; private set; }

        public Disc? CreatedDisc { get; private set; }

        public Disc? UpdatedDisc { get; private set; }

        public List<Track> UpdatedTracks { get; } = new();

        public int UpdateDiscCallCount { get; private set; }

        public int AtomicDiscAndTrackUpdateCallCount { get; private set; }

        public int BatchUpdateCallCount { get; private set; }

        public List<int> DeletedTrackIds { get; } = new();

        public List<int> DeletedDiscIds { get; } = new();

        public int NextDiscIndexRequestCount { get; private set; }

        public Task<bool> HasAnyAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(false);
        }

        public Task AddRangeAsync(IEnumerable<Disc> discs, CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task ReplaceAllAsync(IEnumerable<Disc> discs, CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task<IReadOnlyCollection<Disc>> GetDiscsWithTracksAsync(
            string? genreFilter,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyCollection<Disc>>(Discs);
        }

        public Task<Disc?> GetDiscWithTracksByIdAsync(
            int discId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(Discs.SingleOrDefault(disc => disc.Id == discId));
        }

        public Task<bool> DiscIndexExistsAsync(
            int discIndex,
            int? excludingDiscId = null,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(DuplicateDiscIndexExists);
        }

        public Task<int> AllocateNextDiscIndexAsync(CancellationToken cancellationToken = default)
        {
            NextDiscIndexRequestCount++;
            return Task.FromResult(NextDiscIndex);
        }

        public Task DeleteTracksAndDiscsAsync(
            IReadOnlyCollection<int> trackIds,
            IReadOnlyCollection<int> discIds,
            CancellationToken cancellationToken = default)
        {
            DeletedTrackIds.AddRange(trackIds);
            DeletedDiscIds.AddRange(discIds);
            return Task.CompletedTask;
        }

        public Task<Disc> AddDiscAsync(Disc disc, CancellationToken cancellationToken = default)
        {
            if (disc.DiscIndex == 0)
            {
                disc.DiscIndex = NextDiscIndex;
            }

            disc.Id = disc.Id == 0 ? 11 : disc.Id;
            foreach (var track in disc.Tracks.Where(track => track.Id == 0))
            {
                track.Id = 1100;
                track.DiscId = disc.Id;
            }

            AddedDisc = disc;
            return Task.FromResult(disc);
        }

        public Task<Track> AddTrackAsync(int discId, Track track, CancellationToken cancellationToken = default)
        {
            track.Id = 1100;
            track.DiscId = discId;
            return Task.FromResult(track);
        }

        public Task<Track> UpdateDiscAndAddTrackAsync(
            Disc disc,
            Track track,
            CancellationToken cancellationToken = default,
            bool allowLocationChanges = false)
        {
            AtomicDiscAndTrackUpdateCallCount++;
            UpdatedDisc = disc;
            track.Id = 1100;
            track.DiscId = disc.Id;
            return Task.FromResult(track);
        }

        public Task<Track> UpdateTrackAsync(
            int discId,
            Track track,
            CancellationToken cancellationToken = default,
            bool applyGenre = true)
        {
            track.DiscId = discId;
            return Task.FromResult(track);
        }

        public Task UpdateDiscAsync(
            Disc disc,
            CancellationToken cancellationToken = default,
            bool allowLocationChanges = false,
            IReadOnlyCollection<int>? genreTrackIds = null)
        {
            if (UpdateException is not null)
            {
                return Task.FromException(UpdateException);
            }

            UpdateDiscCallCount++;
            UpdatedDisc = disc;
            return Task.CompletedTask;
        }

        public Task<IReadOnlyCollection<SavedTrackIdentity>> UpdateDiscsAndTracksAsync(
            IReadOnlyCollection<Disc> discsToUpdate,
            IReadOnlyCollection<Track> tracks,
            Disc? discToCreate,
            CancellationToken cancellationToken = default,
            bool allowLocationChanges = false,
            bool applyGenre = true)
        {
            BatchUpdateCallCount++;
            UpdatedDisc = discsToUpdate.LastOrDefault();

            if (discToCreate is not null)
            {
                discToCreate.Id = 900;
                CreatedDisc = discToCreate;
            }

            UpdatedTracks.AddRange(tracks.Select(track =>
            {
                if (track.DiscId == 0 && discToCreate is not null)
                {
                    track.DiscId = discToCreate.Id;
                }

                return track;
            }));

            return Task.FromResult<IReadOnlyCollection<SavedTrackIdentity>>(
                tracks.Select(track => new SavedTrackIdentity(track.DiscId, track.Id)).ToArray());
        }
    }

    // Counts snapshot refresh requests and supplies a chosen warning after an editor mutation.
    private sealed class FakeSnapshotPublisher : IAudioLocationSnapshotPublisher
    {
        private readonly Action? beforePublish;
        private readonly AudioLocationPublicationResult result;

        public FakeSnapshotPublisher(
            Action? beforePublish = null,
            AudioLocationPublicationResult? result = null)
        {
            this.beforePublish = beforePublish;
            this.result = result ?? AudioLocationPublicationResult.Success;
        }

        public event EventHandler<AudioLocationPublicationWarningEventArgs>? PublicationWarning;

        public int PublishCount { get; private set; }

        public Task<AudioLocationPublicationResult> PublishAsync(
            CancellationToken cancellationToken = default)
        {
            beforePublish?.Invoke();
            PublishCount++;
            if (!result.Succeeded && result.WarningMessage is not null)
            {
                PublicationWarning?.Invoke(
                    this,
                    new AudioLocationPublicationWarningEventArgs(result.WarningMessage));
            }

            return Task.FromResult(result);
        }
    }
}
