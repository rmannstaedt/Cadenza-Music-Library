using Microsoft.EntityFrameworkCore;
using FluentAssertions;
using MusicLibrary.Domain.Entities;
using MusicLibrary.Domain.Enums;
using MusicLibrary.Infrastructure.Persistence;

namespace MusicLibrary.Tests;

public sealed class DiscRepositoryTransactionTests
{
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
