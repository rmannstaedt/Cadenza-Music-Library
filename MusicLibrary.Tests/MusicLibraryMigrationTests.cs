using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MusicLibrary.Domain.Enums;
using MusicLibrary.Infrastructure.Persistence;

namespace MusicLibrary.Tests;

public sealed class MusicLibraryMigrationTests
{
    private const string PreCatalogStateMigration = "20260515105643_RemoveArtistField";

    [Fact]
    public async Task Representative_pre_catalog_state_database_migrates_to_current_schema()
    {
        var databaseName = $"MusicLibraryMigrationTests_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var options = new DbContextOptionsBuilder<MusicLibraryDbContext>()
            .UseSqlServer(connectionString)
            .Options;

        try
        {
            await using var dbContext = new MusicLibraryDbContext(options);
            await dbContext.Database.EnsureDeletedAsync(TestContext.Current.CancellationToken);

            var migrator = dbContext.Database.GetService<IMigrator>();
            await migrator.MigrateAsync(
                PreCatalogStateMigration,
                TestContext.Current.CancellationToken);

            await dbContext.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO [Discs] ([DiscIndex], [Title], [Label], [NotesMarkdown], [Quality])
                VALUES (321, N'Migration Test Disc', N'Test Label', N'', N'Good');

                DECLARE @DiscId int = CAST(SCOPE_IDENTITY() AS int);

                INSERT INTO [Tracks]
                    ([DiscId], [Composer], [Opus], [Title], [Conductor], [Orchestra],
                     [Genre], [NotesMarkdown], [FiledUnder], [PerformedBy])
                VALUES
                    (@DiscId, N'First Composer', NULL, N'First Track', NULL, NULL,
                     N'Classical', N'', N'Filed First', N'First Performer'),
                    (@DiscId, N'Second Composer', NULL, N'Second Track', NULL, NULL,
                     N'Classical', N'FLAC download', N'Filed Second', N'Second Performer');
                """,
                TestContext.Current.CancellationToken);

            await dbContext.Database.MigrateAsync(TestContext.Current.CancellationToken);
            dbContext.ChangeTracker.Clear();

            var disc = await dbContext.Discs
                .Include(candidate => candidate.Tracks)
                .SingleAsync(TestContext.Current.CancellationToken);
            var catalogState = await dbContext.CatalogStates
                .SingleAsync(TestContext.Current.CancellationToken);
            var pendingMigrations = await dbContext.Database.GetPendingMigrationsAsync(
                TestContext.Current.CancellationToken);
            var audioRoots = await dbContext.AudioStorageRoots
                .AsNoTracking()
                .OrderBy(root => root.PreferencePriority)
                .ToArrayAsync(TestContext.Current.CancellationToken);

            disc.DiscIndex.Should().Be(321);
            disc.FiledUnder.Should().Be("Filed First");
            disc.Media.Should().Be(DiscMedia.File);
            disc.FileFormat.Should().Be(DiscFileFormat.Lossless);
            disc.LastModified.Should().NotBe(default);
            disc.Tracks.OrderBy(track => track.TrackIndex)
                .Select(track => track.TrackIndex)
                .Should().Equal(1, 2);
            disc.Tracks.Should().OnlyContain(track => track.LastModified != default);
            catalogState.NextDiscIndex.Should().Be(322);
            audioRoots.Select(root => root.Key).Should().Equal(
                "NeoclassicalMusic",
                "NeoclassicalMusicLessGood",
                "NeoclassicalCdRip");
            pendingMigrations.Should().BeEmpty();
        }
        finally
        {
            await using var cleanupContext = new MusicLibraryDbContext(options);
            await cleanupContext.Database.EnsureDeletedAsync(TestContext.Current.CancellationToken);
        }
    }
}
