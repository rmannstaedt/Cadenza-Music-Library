using FluentAssertions;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Models;
using MusicLibrary.Application.Services;
using MusicLibrary.Domain.Entities;

namespace MusicLibrary.Tests;

public sealed class MusicLibraryEditingServiceBusinessRuleTests
{
    [Fact]
    public async Task Save_rejects_non_positive_disc_number()
    {
        var repository = new FakeDiscRepository();
        var service = new MusicLibraryEditingService(repository);
        var disc = CreateValidDisc();
        disc.DiscIndex = 0;

        var act = () => service.SaveDiscAsync(disc);

        var exception = await act.Should().ThrowAsync<MusicLibraryValidationException>();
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
        var service = new MusicLibraryEditingService(repository);
        var disc = CreateValidDisc();

        var act = () => service.SaveDiscAsync(disc);

        var exception = await act.Should().ThrowAsync<MusicLibraryValidationException>();
        exception.Which.Errors.Should().Contain("Disc id must be unique.");
        repository.UpdatedDisc.Should().BeNull();
    }

    [Fact]
    public async Task Save_rejects_blank_disc_title()
    {
        var repository = new FakeDiscRepository();
        var service = new MusicLibraryEditingService(repository);
        var disc = CreateValidDisc();
        disc.Title = " ";

        var act = () => service.SaveDiscAsync(disc);

        var exception = await act.Should().ThrowAsync<MusicLibraryValidationException>();
        exception.Which.Errors.Should().Contain("Disc title is required.");
        repository.UpdatedDisc.Should().BeNull();
    }

    [Fact]
    public async Task Save_rejects_disc_without_tracks()
    {
        var repository = new FakeDiscRepository();
        var service = new MusicLibraryEditingService(repository);
        var disc = CreateValidDiscWithoutTracks();

        var act = () => service.SaveDiscAsync(disc);

        var exception = await act.Should().ThrowAsync<MusicLibraryValidationException>();
        exception.Which.Errors.Should().Contain("At least one track is required.");
        repository.UpdatedDisc.Should().BeNull();
    }

    [Fact]
    public async Task Save_rejects_track_without_title_or_valid_genre()
    {
        var repository = new FakeDiscRepository();
        var service = new MusicLibraryEditingService(repository);
        var disc = CreateValidDisc();
        disc.Tracks[0].Title = "";
        disc.Tracks[0].Genre = "";

        var act = () => service.SaveDiscAsync(disc);

        var exception = await act.Should().ThrowAsync<MusicLibraryValidationException>();
        exception.Which.Errors.Should().Contain(new[]
        {
            "Track 1 title is required.",
            "Track 1 genre is required."
        });
        repository.UpdatedDisc.Should().BeNull();
    }

    [Fact]
    public async Task Save_rejects_track_without_composer_or_performed_by()
    {
        var repository = new FakeDiscRepository();
        var service = new MusicLibraryEditingService(repository);
        var disc = CreateValidDisc();
        disc.Tracks[0].Composer = "";
        disc.Tracks[0].PerformedBy = "";

        var act = () => service.SaveDiscAsync(disc);

        var exception = await act.Should().ThrowAsync<MusicLibraryValidationException>();
        exception.Which.Errors.Should().Contain("Track 1 composer or performed by is required.");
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
        var service = new MusicLibraryEditingService(repository);
        var disc = CreateValidDisc();
        disc.Tracks[0].Composer = composer;
        disc.Tracks[0].PerformedBy = performedBy;

        await service.SaveDiscAsync(disc, TestContext.Current.CancellationToken);

        repository.UpdatedDisc.Should().NotBeNull();
    }

    [Fact]
    public async Task Saving_disc_preserves_internal_identity_and_track_relationships()
    {
        var repository = new FakeDiscRepository();
        var service = new MusicLibraryEditingService(repository);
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
        var service = new MusicLibraryEditingService(repository);
        var disc = CreateValidDisc(id: 0, discIndex: 0, trackId: 0);

        await service.CreateDiscWithTrackAsync(disc, TestContext.Current.CancellationToken);

        repository.AddedDisc.Should().NotBeNull();
        repository.AddedDisc!.DiscIndex.Should().Be(236);
        repository.AddedDisc.Tracks.Should().ContainSingle();
        repository.AddedDisc.Tracks.Single().DiscId.Should().Be(repository.AddedDisc.Id);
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

    private sealed class FakeDiscRepository : IDiscRepository
    {
        public bool DuplicateDiscIndexExists { get; init; }

        public int NextDiscIndex { get; init; } = 101;

        public Disc? AddedDisc { get; private set; }

        public Disc? UpdatedDisc { get; private set; }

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
            return Task.FromResult<IReadOnlyCollection<Disc>>(Array.Empty<Disc>());
        }

        public Task<IReadOnlyCollection<Disc>> GetPreviewDiscsWithTracksAsync(
            string? genreFilter,
            int discCount,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyCollection<Disc>>(Array.Empty<Disc>());
        }

        public Task<Disc?> GetDiscWithTracksByIdAsync(
            int discId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<Disc?>(null);
        }

        public Task<bool> DiscIndexExistsAsync(
            int discIndex,
            int? excludingDiscId = null,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(DuplicateDiscIndexExists);
        }

        public Task<int> GetNextDiscIndexAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(NextDiscIndex);
        }

        public Task<Disc> AddDiscAsync(Disc disc, CancellationToken cancellationToken = default)
        {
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

        public Task<Track> UpdateTrackAsync(int discId, Track track, CancellationToken cancellationToken = default)
        {
            track.DiscId = discId;
            return Task.FromResult(track);
        }

        public Task UpdateDiscAsync(
            Disc disc,
            CancellationToken cancellationToken = default)
        {
            UpdatedDisc = disc;
            return Task.CompletedTask;
        }
    }
}
