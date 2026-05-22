using Microsoft.EntityFrameworkCore;
using FluentAssertions;
using MusicLibrary.Domain.Entities;
using MusicLibrary.Domain.Enums;
using MusicLibrary.Infrastructure.Persistence;

namespace MusicLibrary.Tests;

public sealed class DiscRepositoryTransactionTests
{
    [Fact]
    public async Task Next_disc_index_is_not_reused_after_highest_disc_is_deleted()
    {
        var databaseName = $"MusicLibraryTests_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var factory = new TestDbContextFactory(connectionString);

        try
        {
            await using (var dbContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
            {
                await dbContext.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            }

            var repository = new DiscRepository(factory);
            var disc = CreateDisc();
            disc.DiscIndex = 1777;
            await repository.AddRangeAsync(new[] { disc }, TestContext.Current.CancellationToken);

            var firstAllocatedIndex = await repository.AllocateNextDiscIndexAsync(TestContext.Current.CancellationToken);
            await repository.DeleteTracksAndDiscsAsync(
                Array.Empty<int>(),
                new[] { disc.Id },
                TestContext.Current.CancellationToken);
            var secondAllocatedIndex = await repository.AllocateNextDiscIndexAsync(TestContext.Current.CancellationToken);

            firstAllocatedIndex.Should().Be(1778);
            secondAllocatedIndex.Should().Be(1779);
        }
        finally
        {
            await using var cleanupContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            await cleanupContext.Database.EnsureDeletedAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Replace_all_resets_next_disc_index_to_imported_catalog()
    {
        var databaseName = $"MusicLibraryTests_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var factory = new TestDbContextFactory(connectionString);

        try
        {
            await using (var dbContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
            {
                await dbContext.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            }

            var repository = new DiscRepository(factory);
            var initialDisc = CreateDisc();
            initialDisc.DiscIndex = 1777;
            await repository.AddRangeAsync(new[] { initialDisc }, TestContext.Current.CancellationToken);
            _ = await repository.AllocateNextDiscIndexAsync(TestContext.Current.CancellationToken);

            var replacementDisc = CreateDisc();
            replacementDisc.DiscIndex = 42;
            await repository.ReplaceAllAsync(new[] { replacementDisc }, TestContext.Current.CancellationToken);

            var nextIndex = await repository.AllocateNextDiscIndexAsync(TestContext.Current.CancellationToken);

            nextIndex.Should().Be(43);
        }
        finally
        {
            await using var cleanupContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            await cleanupContext.Database.EnsureDeletedAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Add_range_does_not_lower_existing_next_disc_index()
    {
        var databaseName = $"MusicLibraryTests_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var factory = new TestDbContextFactory(connectionString);

        try
        {
            await using (var dbContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
            {
                await dbContext.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            }

            var repository = new DiscRepository(factory);
            var highDisc = CreateDisc();
            highDisc.DiscIndex = 500;
            await repository.AddRangeAsync(new[] { highDisc }, TestContext.Current.CancellationToken);
            _ = await repository.AllocateNextDiscIndexAsync(TestContext.Current.CancellationToken);

            var lowDisc = CreateDisc();
            lowDisc.DiscIndex = 42;
            await repository.AddRangeAsync(new[] { lowDisc }, TestContext.Current.CancellationToken);

            var nextIndex = await repository.AllocateNextDiscIndexAsync(TestContext.Current.CancellationToken);

            nextIndex.Should().Be(502);
        }
        finally
        {
            await using var cleanupContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            await cleanupContext.Database.EnsureDeletedAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Added_discs_and_tracks_receive_last_modified_timestamp()
    {
        var databaseName = $"MusicLibraryTests_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var factory = new TestDbContextFactory(connectionString);

        try
        {
            await using (var dbContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
            {
                await dbContext.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            }

            var beforeSave = DateTime.UtcNow.AddSeconds(-1);
            var repository = new DiscRepository(factory);
            await repository.AddRangeAsync(new[] { CreateDisc() }, TestContext.Current.CancellationToken);

            await using var verificationContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            var savedDisc = await verificationContext.Discs
                .Include(disc => disc.Tracks)
                .SingleAsync(TestContext.Current.CancellationToken);

            savedDisc.LastModified.Should().BeOnOrAfter(beforeSave);
            savedDisc.Tracks.Single().LastModified.Should().BeOnOrAfter(beforeSave);
        }
        finally
        {
            await using var cleanupContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            await cleanupContext.Database.EnsureDeletedAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Updating_track_refreshes_track_last_modified_timestamp()
    {
        var databaseName = $"MusicLibraryTests_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var factory = new TestDbContextFactory(connectionString);

        try
        {
            await using (var dbContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
            {
                await dbContext.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            }

            var repository = new DiscRepository(factory);
            var disc = CreateDisc();
            await repository.AddRangeAsync(new[] { disc }, TestContext.Current.CancellationToken);
            var originalTrackTimestamp = disc.Tracks.Single().LastModified;

            await Task.Delay(20, TestContext.Current.CancellationToken);

            var updatedTrack = disc.Tracks.Single();
            updatedTrack.Title = "Updated Track";
            await repository.UpdateTrackAsync(disc.Id, updatedTrack, TestContext.Current.CancellationToken);

            await using var verificationContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            var savedTrack = await verificationContext.Tracks
                .SingleAsync(TestContext.Current.CancellationToken);

            savedTrack.LastModified.Should().BeAfter(originalTrackTimestamp);
        }
        finally
        {
            await using var cleanupContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            await cleanupContext.Database.EnsureDeletedAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Selection_batch_update_rolls_back_created_disc_when_track_update_fails()
    {
        var databaseName = $"MusicLibraryTests_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var factory = new TestDbContextFactory(connectionString);

        try
        {
            await using (var dbContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
            {
                await dbContext.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
                dbContext.Discs.Add(CreateDisc());
                await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            var repository = new DiscRepository(factory);

            Func<Task> act = async () => await repository.UpdateDiscsAndTracksAsync(
                    Array.Empty<Disc>(),
                    new[] { CreateMissingTrackForNewDisc() },
                    new Disc
                    {
                        DiscIndex = 200,
                        Title = "New Disc",
                        Label = "New Label",
                        Quality = DiscQuality.Good,
                        NotesMarkdown = ""
                    },
                    TestContext.Current.CancellationToken);

            await act.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("One or more selected tracks no longer exist.");

            await using var verificationContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            var savedDiscs = await verificationContext.Discs
                .OrderBy(disc => disc.DiscIndex)
                .ToArrayAsync(TestContext.Current.CancellationToken);

            savedDiscs.Should().ContainSingle();
            savedDiscs.Single().DiscIndex.Should().Be(100);
        }
        finally
        {
            await using var cleanupContext = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            await cleanupContext.Database.EnsureDeletedAsync(TestContext.Current.CancellationToken);
        }
    }

    private static Disc CreateDisc()
    {
        return new Disc
        {
            DiscIndex = 100,
            Title = "Original Disc",
            Label = "Original Label",
            Quality = DiscQuality.Good,
            NotesMarkdown = "",
            Tracks =
            {
                new Track
                {
                    Genre = TrackGenre.Classic,
                    Composer = "Composer",
                    Title = "Existing Track",
                    NotesMarkdown = ""
                }
            }
        };
    }

    private static Track CreateMissingTrackForNewDisc()
    {
        return new Track
        {
            Id = 999_999,
            DiscId = 0,
            Genre = TrackGenre.Classic,
            Composer = "Composer",
            Title = "Missing Track",
            NotesMarkdown = ""
        };
    }

    private sealed class TestDbContextFactory : IDbContextFactory<MusicLibraryDbContext>
    {
        private readonly string connectionString;

        public TestDbContextFactory(string connectionString)
        {
            this.connectionString = connectionString;
        }

        public MusicLibraryDbContext CreateDbContext()
        {
            var options = new DbContextOptionsBuilder<MusicLibraryDbContext>()
                .UseSqlServer(connectionString)
                .Options;

            return new MusicLibraryDbContext(options);
        }

        public ValueTask<MusicLibraryDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult(CreateDbContext());
        }
    }
}
