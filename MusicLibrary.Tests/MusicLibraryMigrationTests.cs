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
    private const string RejectedTrackLocationMigration = "20260713105335_AddAudioFileLocations";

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

    [Fact]
    public async Task Corrective_disc_inventory_migration_preserves_catalog_and_roots_but_clears_rejected_observations()
    {
        var databaseName = $"MusicLibraryLocationCorrection_{Guid.NewGuid():N}";
        var options = new DbContextOptionsBuilder<MusicLibraryDbContext>()
            .UseSqlServer(
                $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False")
            .Options;
        var cancellationToken = TestContext.Current.CancellationToken;

        try
        {
            await using var dbContext = new MusicLibraryDbContext(options);
            await dbContext.Database.EnsureDeletedAsync(cancellationToken);
            var migrator = dbContext.Database.GetService<IMigrator>();
            await migrator.MigrateAsync(RejectedTrackLocationMigration, cancellationToken);

            var disc = new MusicLibrary.Domain.Entities.Disc
            {
                DiscIndex = 907,
                Title = "Canti Seriosi",
                Label = "Classcd",
                Quality = DiscQuality.Good
            };
            disc.Tracks.Add(new MusicLibrary.Domain.Entities.Track
            {
                TrackIndex = 1,
                Genre = TrackGenre.Neoclassical,
                Composer = "Krol",
                Title = "Missa Muta"
            });
            dbContext.Discs.Add(disc);
            await dbContext.SaveChangesAsync(cancellationToken);

            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO [DiscFileLocations]
                    ([DiscId], [ObservedDiscIndex], [AudioStorageRootId], [RelativeFolderPath],
                     [RelativeFolderPathKey], [SegmentSuffix], [NamingFormat], [Status],
                     [LastSeenUtc], [LastVerifiedUtc])
                VALUES
                    ({disc.Id}, 907, 2, N'0907 Canti Seriosi', REPLICATE(N'A', 64), NULL,
                     N'Leading', N'Known', SYSUTCDATETIME(), SYSUTCDATETIME());

                DECLARE @LocationId bigint = CAST(SCOPE_IDENTITY() AS bigint);
                INSERT INTO [TrackFileLocations]
                    ([TrackId], [DiscFileLocationId], [ObservedTrackIndex], [RelativeFilePath],
                     [RelativeFilePathKey], [IsPreferred], [Status], [LastSeenUtc], [LastVerifiedUtc])
                VALUES
                    ({disc.Tracks.Single().Id}, @LocationId, 6, N'06 - Krol - Missa Muta - 1.flac',
                     REPLICATE(N'B', 64), 1, N'Known', SYSUTCDATETIME(), SYSUTCDATETIME());
                """,
                cancellationToken);

            await dbContext.Database.MigrateAsync(cancellationToken);
            dbContext.ChangeTracker.Clear();

            (await dbContext.Discs.SingleAsync(cancellationToken)).DiscIndex.Should().Be(907);
            (await dbContext.Tracks.SingleAsync(cancellationToken)).Title.Should().Be("Missa Muta");
            (await dbContext.AudioStorageRoots.CountAsync(cancellationToken)).Should().Be(3);
            (await dbContext.DiscFileLocations.CountAsync(cancellationToken)).Should().Be(0);
            (await dbContext.AudioFileLocations.CountAsync(cancellationToken)).Should().Be(0);
        }
        finally
        {
            await using var cleanupContext = new MusicLibraryDbContext(options);
            await cleanupContext.Database.EnsureDeletedAsync(cancellationToken);
        }
    }
}
