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
    private const string CorrectedDiscInventoryMigration = "20260713232851_ReplaceTrackLocationsWithDiscAudioFiles";
    private const string AudioFolderOperationJournalMigration = "20260715131435_AddAudioFolderOperationJournals";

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
            var operationTableCount = await dbContext.Database
                .SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM sys.tables WHERE [name] = N'AudioFolderOperations'")
                .SingleAsync(TestContext.Current.CancellationToken);
            var operationEntryTableCount = await dbContext.Database
                .SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM sys.tables WHERE [name] = N'AudioFolderOperationEntries'")
                .SingleAsync(TestContext.Current.CancellationToken);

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
            audioRoots.Should().HaveCount(54);
            audioRoots.Select(root => root.Key).Should().Contain(
                "NeoclassicalMusic",
                "NeoclassicalMusicLessGood",
                "NeoclassicalCdRip",
                "BaroqueMusic",
                "MusicalPlaysMusic",
                "TechnoMusicLessGood");
            operationTableCount.Should().Be(1);
            operationEntryTableCount.Should().Be(1);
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
            (await dbContext.AudioStorageRoots.CountAsync(cancellationToken)).Should().Be(54);
            (await dbContext.DiscFolderLocations.CountAsync(cancellationToken)).Should().Be(0);
            (await dbContext.AudioFileLocations.CountAsync(cancellationToken)).Should().Be(0);
        }
        finally
        {
            await using var cleanupContext = new MusicLibraryDbContext(options);
            await cleanupContext.Database.EnsureDeletedAsync(cancellationToken);
        }
    }

    [Fact]
    public async Task Disc_folder_location_rename_migration_preserves_folder_and_audio_file_rows()
    {
        var databaseName = $"MusicLibraryFolderLocationRename_{Guid.NewGuid():N}";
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
            await migrator.MigrateAsync(CorrectedDiscInventoryMigration, cancellationToken);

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
                    ({disc.Id}, 907, 2, N'0907 Canti Seriosi', REPLICATE(N'C', 64), NULL,
                     N'Leading', N'Known', '2026-07-14T18:00:00', '2026-07-14T18:01:00');

                DECLARE @LocationId bigint = CAST(SCOPE_IDENTITY() AS bigint);
                INSERT INTO [AudioFileLocations]
                    ([DiscFileLocationId], [PhysicalTrackIndex], [RelativeFilePath],
                     [RelativeFilePathKey], [Status], [LastSeenUtc], [LastVerifiedUtc])
                VALUES
                    (@LocationId, 6, N'06 - Krol - Missa Muta - 1.flac', REPLICATE(N'D', 64),
                     N'Known', '2026-07-14T18:00:00', '2026-07-14T18:01:00');
                """,
                cancellationToken);

            await dbContext.Database.MigrateAsync(cancellationToken);
            dbContext.ChangeTracker.Clear();

            var folderLocation = await dbContext.DiscFolderLocations
                .Include(location => location.AudioFiles)
                .SingleAsync(cancellationToken);
            folderLocation.DiscId.Should().Be(disc.Id);
            folderLocation.ObservedDiscIndex.Should().Be(907);
            folderLocation.RelativeFolderPath.Should().Be("0907 Canti Seriosi");
            folderLocation.Status.Should().Be(MusicLibrary.Application.Filesystem.AudioLocationStatus.Known);
            folderLocation.LastSeenUtc.Should().Be(new DateTime(2026, 7, 14, 18, 0, 0));
            folderLocation.AudioFiles.Should().ContainSingle(file =>
                file.DiscFolderLocationId == folderLocation.Id
                && file.PhysicalTrackIndex == 6
                && file.RelativeFilePath == "06 - Krol - Missa Muta - 1.flac"
                && file.Status == MusicLibrary.Application.Filesystem.AudioLocationStatus.Known);

            var formerTableCount = await dbContext.Database
                .SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM sys.tables WHERE [name] = N'DiscFileLocations'")
                .SingleAsync(cancellationToken);
            formerTableCount.Should().Be(0);

            await migrator.MigrateAsync(CorrectedDiscInventoryMigration, cancellationToken);

            var restoredFolderCount = await dbContext.Database
                .SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM [DiscFileLocations]")
                .SingleAsync(cancellationToken);
            var restoredFileCount = await dbContext.Database
                .SqlQueryRaw<int>("SELECT COUNT(*) AS [Value] FROM [AudioFileLocations]")
                .SingleAsync(cancellationToken);
            restoredFolderCount.Should().Be(1);
            restoredFileCount.Should().Be(1);
        }
        finally
        {
            await using var cleanupContext = new MusicLibraryDbContext(options);
            await cleanupContext.Database.EnsureDeletedAsync(cancellationToken);
        }
    }

    [Fact]
    public async Task Removing_parenthetical_format_discards_only_its_reproducible_location_inventory()
    {
        var databaseName = $"MusicLibraryRemoveParenthetical_{Guid.NewGuid():N}";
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
            await migrator.MigrateAsync(AudioFolderOperationJournalMigration, cancellationToken);
            await dbContext.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO [DiscFolderLocations]
                    ([DiscId], [ObservedDiscIndex], [AudioStorageRootId], [RelativeFolderPath],
                     [RelativeFolderPathKey], [SegmentSuffix], [NamingFormat], [Status],
                     [LastSeenUtc], [LastVerifiedUtc])
                VALUES
                    (NULL, 1796, 2, N'Den Sidste Slæderejse (1796)', REPLICATE(N'E', 64), NULL,
                     N'LegacyParenthetical', N'Stale', SYSUTCDATETIME(), NULL),
                    (NULL, 106, 2, N'Album #0106', REPLICATE(N'F', 64), NULL,
                     N'TrailingHash', N'Known', SYSUTCDATETIME(), SYSUTCDATETIME());

                DECLARE @LegacyId bigint = (
                    SELECT [Id] FROM [DiscFolderLocations]
                    WHERE [NamingFormat] = N'LegacyParenthetical');
                INSERT INTO [AudioFileLocations]
                    ([DiscFolderLocationId], [PhysicalTrackIndex], [RelativeFilePath],
                     [RelativeFilePathKey], [Status], [LastSeenUtc], [LastVerifiedUtc])
                VALUES
                    (@LegacyId, 1, N'01 Legacy.flac', REPLICATE(N'1', 64),
                     N'Stale', SYSUTCDATETIME(), NULL);
                """,
                cancellationToken);

            await dbContext.Database.MigrateAsync(cancellationToken);
            dbContext.ChangeTracker.Clear();

            var remaining = await dbContext.DiscFolderLocations.SingleAsync(cancellationToken);
            remaining.RelativeFolderPath.Should().Be("Album #0106");
            remaining.NamingFormat.Should().Be(MusicLibrary.Application.Filesystem.AudioFolderNamingFormat.TrailingHash);
            (await dbContext.AudioFileLocations.CountAsync(cancellationToken)).Should().Be(0);
        }
        finally
        {
            await using var cleanupContext = new MusicLibraryDbContext(options);
            await cleanupContext.Database.EnsureDeletedAsync(cancellationToken);
        }
    }
}
