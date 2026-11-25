using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using System.Text.Json;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;
using Cadenza.Infrastructure.Persistence;

namespace Cadenza.Tests;

// Rehearses catalog upgrades and downgrades with real SQL data that exercises the migration safeguards.
public sealed class CadenzaMigrationTests
{
    private const string PreCatalogStateMigration = "20260515105643_RemoveArtistField";
    private const string RejectedTrackLocationMigration = "20260713105335_AddAudioFileLocations";
    private const string CorrectedDiscInventoryMigration = "20260713232851_ReplaceTrackLocationsWithDiscAudioFiles";
    private const string AudioFolderOperationJournalMigration = "20260715131435_AddAudioFolderOperationJournals";
    private const string PrePortableIdMigration = "20261122235347_AddIncrementalImportReceipts";
    private const string PortableIdMigration = "20261123001050_AddPortableCatalogIds";
    private const string StoragePathMigration = "20261124171651_AllowInactiveAudioStoragePathReuse";
    private const string RestoreEvidenceMigration = "20261124173232_PersistCatalogRestoreEvidence";
    private const string VerifiedGenreMovesMigration = "20261124173944_PersistVerifiedGenreMoves";
    private const string PreManagedGenresMigration = "20261125004216_AddMusicIndexTrackPositions";
    private const int HistoricDiscKey = 9070;
    private const int HistoricTrackKey = 9071;

    [Fact]
    public async Task Managed_genres_upgrade_keeps_assignments_and_root_history_and_protects_new_data_on_downgrade()
    {
        var options = new DbContextOptionsBuilder<CadenzaDbContext>()
            .UseSqlServer($@"Server=(localdb)\MSSQLLocalDB;Database=CadenzaManagedGenres_{Guid.NewGuid():N};Trusted_Connection=True;Encrypt=False")
            .Options;
        var token = TestContext.Current.CancellationToken;
        await using var dbContext = new CadenzaDbContext(options);
        try
        {
            var migrator = dbContext.Database.GetService<IMigrator>();
            await migrator.MigrateAsync(PreManagedGenresMigration, token);
            var disc = new Disc { DiscIndex = 73, Title = "Migration fixture" };
            var known = new Track { TrackIndex = 1, Genre = TrackGenre.Classical, Title = "Andante" };
            var unresolved = new Track { TrackIndex = 2, Title = "Finale" };
            disc.Tracks.Add(known);
            disc.Tracks.Add(unresolved);
            var historicalRoot = await dbContext.AudioStorageRoots.SingleAsync(root => root.Key == "BaroqueMusic", token);
            historicalRoot.IsEnabled = false;
            historicalRoot.RootPath = @"D:\Audio Archive\BAROQUE";
            historicalRoot.LastSuccessfulScanUtc = new DateTime(2026, 10, 9, 12, 0, 0, DateTimeKind.Utc);
            dbContext.Discs.Add(disc);
            await dbContext.SaveChangesAsync(token);
            var originalStamp = known.LastModified;
            var earlierGenre = "  Classic  ";
            var originalValue = "Unrecognised \"older\" genre";
            await dbContext.Database.ExecuteSqlAsync(
                $"UPDATE dbo.Tracks SET Genre = {earlierGenre} WHERE Id = {known.Id}", token);
            await dbContext.Database.ExecuteSqlAsync(
                $"UPDATE dbo.Tracks SET Genre = {originalValue} WHERE Id = {unresolved.Id}", token);
            dbContext.ChangeTracker.Clear();

            await dbContext.Database.MigrateAsync(token);
            (await dbContext.Genres.CountAsync(token)).Should().Be(18);
            (await dbContext.Genres.CountAsync(genre => genre.Type == GenreType.Composition, token)).Should().Be(5);
            var sounds = await dbContext.Genres.SingleAsync(genre => genre.Key == TrackGenre.SoundsOther, token);
            sounds.Type.Should().Be(GenreType.Disc);
            sounds.CreditPolicy.Should().Be(GenreCreditPolicy.RequireComposerOrPerformer);
            var migratedTrack = await dbContext.Tracks.SingleAsync(track => track.Id == known.Id, token);
            migratedTrack.Genre.Should().Be(TrackGenre.Classical);
            migratedTrack.PortableId.Should().Be(known.PortableId);
            migratedTrack.LastModified.Should().Be(originalStamp);
            var migratedRoot = await dbContext.AudioStorageRoots.SingleAsync(root => root.Id == historicalRoot.Id, token);
            migratedRoot.IsEnabled.Should().BeFalse();
            migratedRoot.RootPath.Should().Be(historicalRoot.RootPath);
            migratedRoot.LastSuccessfulScanUtc.Should().Be(historicalRoot.LastSuccessfulScanUtc);
            var binding = await dbContext.GenreSourceBindings.SingleAsync(
                source => source.AudioStorageRootId == historicalRoot.Id, token);
            binding.Genre.Should().Be(TrackGenre.Baroque);
            binding.LegacyFolderName.Should().Be("BAROQUE");
            var evidence = await dbContext.CatalogRestoreEvidence.SingleAsync(token);
            evidence.TrackPortableId.Should().Be(unresolved.PortableId);
            JsonSerializer.Deserialize<string>(evidence.OriginalJson).Should().Be(originalValue);
            (await dbContext.Tracks.SingleAsync(track => track.Id == unresolved.Id, token))
                .Genre.Should().Be(TrackGenre.Unknown);

            await migrator.MigrateAsync(PreManagedGenresMigration, token);
            await dbContext.Database.MigrateAsync(token);
            (await dbContext.CatalogRestoreEvidence.CountAsync(token)).Should().Be(1);
            dbContext.ChangeTracker.Clear();

            var custom = new TrackGenre(Guid.NewGuid().ToString("N"));
            dbContext.Genres.Add(new GenreDefinition(
                custom, "Test Blues", GenreType.Disc, GenreCreditPolicy.AllowBlank));
            var tracks = await dbContext.Tracks.OrderBy(track => track.TrackIndex).ToArrayAsync(token);
            tracks[0].Genre = custom;
            tracks[1].Genre = TrackGenre.Unassigned;
            await dbContext.SaveChangesAsync(token);
            dbContext.ChangeTracker.Clear();

            (await dbContext.Tracks.SingleAsync(track => track.Genre == custom, token))
                .Id.Should().Be(known.Id);
            (await dbContext.Tracks.SingleAsync(track => track.Genre == TrackGenre.Unassigned, token))
                .Id.Should().Be(unresolved.Id);
            var downgrade = () => migrator.MigrateAsync(PreManagedGenresMigration, token);
            await downgrade.Should().ThrowAsync<SqlException>().WithMessage("*cannot represent the saved genre*");
            dbContext.Database.HasPendingModelChanges().Should().BeFalse();
            (await dbContext.Genres.CountAsync(token)).Should().Be(19);
        }
        finally
        {
            await dbContext.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Music_index_positions_upgrade_and_roll_back_independently_of_catalog_tracks()
    {
        var databaseName = $"CadenzaOrderMigration_{Guid.NewGuid():N}";
        var options = new DbContextOptionsBuilder<CadenzaDbContext>()
            .UseSqlServer($@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;Encrypt=False")
            .Options;
        var token = TestContext.Current.CancellationToken;
        await using var dbContext = new CadenzaDbContext(options);
        try
        {
            var migrator = dbContext.Database.GetService<IMigrator>();
            await migrator.MigrateAsync(VerifiedGenreMovesMigration, token);
            var first = new Track { TrackIndex = 1, Title = "Sonata no. 10" };
            var second = new Track { TrackIndex = 2, Title = "Sonata no. 2" };
            var disc = new Disc { DiscIndex = 73, Title = "Sonatas" };
            disc.Tracks.Add(first);
            disc.Tracks.Add(second);
            dbContext.Discs.Add(disc);
            await dbContext.SaveChangesAsync(token);
            var savedStamp = first.LastModified;

            await dbContext.Database.MigrateAsync(token);
            dbContext.Database.HasPendingModelChanges().Should().BeFalse();
            (await dbContext.MusicIndexTrackPositions.CountAsync(token)).Should().Be(0);

            dbContext.MusicIndexTrackPositions.Add(Position(first, 2));
            await dbContext.SaveChangesAsync(token);
            dbContext.MusicIndexTrackPositions.Add(Position(second, 2));
            var save = () => dbContext.SaveChangesAsync(token);
            await save.Should().ThrowAsync<DbUpdateException>();
            dbContext.ChangeTracker.Clear();

            dbContext.MusicIndexTrackPositions.Add(Position(second, 1));
            await dbContext.SaveChangesAsync(token);
            await dbContext.Tracks.Where(track => track.Id == second.Id).ExecuteDeleteAsync(token);
            var remaining = await dbContext.MusicIndexTrackPositions.AsNoTracking().SingleAsync(token);
            remaining.TrackId.Should().Be(first.Id);

            await migrator.MigrateAsync(VerifiedGenreMovesMigration, token);
            var original = await dbContext.Tracks.AsNoTracking().SingleAsync(token);
            original.Id.Should().Be(first.Id);
            original.Title.Should().Be(first.Title);
            original.LastModified.Should().Be(savedStamp);

            await dbContext.Database.MigrateAsync(token);
            (await dbContext.MusicIndexTrackPositions.CountAsync(token)).Should().Be(0);
        }
        finally
        {
            await dbContext.Database.EnsureDeletedAsync(CancellationToken.None);
        }

        static MusicIndexTrackPosition Position(Track track, int position) => new()
        {
            TrackId = track.Id,
            DiscId = track.DiscId,
            DisplayPosition = position,
            TrackLastModified = track.LastModified,
            OrderVersion = new byte[32]
        };
    }

    [Fact]
    public async Task Storage_path_filter_upgrades_2_5_and_rolls_back_after_conflicting_history_is_resolved()
    {
        var databaseName = $"CadenzaBindingMigration_{Guid.NewGuid():N}";
        var options = new DbContextOptionsBuilder<CadenzaDbContext>()
            .UseSqlServer($@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;Encrypt=False")
            .Options;
        var token = TestContext.Current.CancellationToken;
        await using var dbContext = new CadenzaDbContext(options);
        try
        {
            var migrator = dbContext.Database.GetService<IMigrator>();
            await migrator.MigrateAsync(PortableIdMigration, token);
            var original = await dbContext.AudioStorageRoots.SingleAsync(root => root.Key == "ClassicalMusic", token);
            var receiving = await dbContext.AudioStorageRoots.SingleAsync(root => root.Key == "ClassicalMusicLessGood", token);
            var oldReceivingPath = receiving.RootPath;
            await migrator.MigrateAsync(StoragePathMigration, token);
            dbContext.Database.HasPendingModelChanges().Should().BeFalse();

            receiving.RootPath = original.RootPath;
            Func<Task> save = () => dbContext.SaveChangesAsync(token);
            await save.Should().ThrowAsync<DbUpdateException>();
            original.IsEnabled = false;
            await dbContext.Database.ExecuteSqlAsync(
                $"UPDATE dbo.AudioStorageRoots SET IsEnabled = 0 WHERE Id = {original.Id}", token);
            await dbContext.SaveChangesAsync(token);

            var downgrade = () => migrator.MigrateAsync(PortableIdMigration, token);
            await downgrade.Should().ThrowAsync<SqlException>().WithMessage("*Rebind the conflicting roots*");
            (await dbContext.Database.GetAppliedMigrationsAsync(token)).Last().Should().Be(StoragePathMigration);

            receiving.RootPath = oldReceivingPath;
            await dbContext.SaveChangesAsync(token);
            await migrator.MigrateAsync(PortableIdMigration, token);
            original.IsEnabled.Should().BeFalse();
            receiving.RootPath = original.RootPath;
            await save.Should().ThrowAsync<DbUpdateException>();
            dbContext.ChangeTracker.Clear();

            await dbContext.Database.MigrateAsync(token);
            (await dbContext.Database.GetPendingMigrationsAsync(token)).Should().BeEmpty();
        }
        finally
        {
            await dbContext.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Repair_evidence_migration_guards_downgrade_when_original_values_exist()
    {
        var databaseName = $"CadenzaRestoreMigration_{Guid.NewGuid():N}";
        var options = new DbContextOptionsBuilder<CadenzaDbContext>()
            .UseSqlServer($@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;Encrypt=False")
            .Options;
        var token = TestContext.Current.CancellationToken;
        await using var dbContext = new CadenzaDbContext(options);
        try
        {
            var migrator = dbContext.Database.GetService<IMigrator>();
            await migrator.MigrateAsync(PortableIdMigration, token);
            await migrator.MigrateAsync(RestoreEvidenceMigration, token);
            dbContext.CatalogRestoreEvidence.Add(new CatalogRestoreEvidence
            {
                Kind = CatalogRestoreEvidenceKind.AudioFile,
                Reason = "The backup contains an unusable path.",
                OriginalJson = """{"RelativeFilePath":"../unsafe.flac"}"""
            });
            await dbContext.SaveChangesAsync(token);

            var downgrade = () => migrator.MigrateAsync(StoragePathMigration, token);
            await downgrade.Should().ThrowAsync<SqlException>().WithMessage("*original restore evidence*");
            (await dbContext.CatalogRestoreEvidence.CountAsync(token)).Should().Be(1);

            await dbContext.CatalogRestoreEvidence.ExecuteDeleteAsync(token);
            await migrator.MigrateAsync(StoragePathMigration, token);
            (await dbContext.Database.GetAppliedMigrationsAsync(token)).Last().Should().Be(StoragePathMigration);
            await dbContext.Database.MigrateAsync(token);
            dbContext.Database.HasPendingModelChanges().Should().BeFalse();
            (await dbContext.CatalogRestoreEvidence.CountAsync(token)).Should().Be(0);
        }
        finally
        {
            await dbContext.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Pending_verified_genre_evidence_cannot_be_lost_on_downgrade()
    {
        var databaseName = $"CadenzaGenreMigration_{Guid.NewGuid():N}";
        var options = new DbContextOptionsBuilder<CadenzaDbContext>()
            .UseSqlServer($@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;Encrypt=False")
            .Options;
        var token = TestContext.Current.CancellationToken;
        await using var dbContext = new CadenzaDbContext(options);
        try
        {
            var migrator = dbContext.Database.GetService<IMigrator>();
            await migrator.MigrateAsync(RestoreEvidenceMigration, token);
            await dbContext.Database.MigrateAsync(token);
            var disc = new Disc { DiscIndex = 73, Title = "Pending move" };
            dbContext.AudioGenreMoveIssues.Add(new AudioGenreMoveIssue
            {
                Disc = disc, DestinationGenre = TrackGenre.Baroque, FoldersJson = "[]"
            });
            await dbContext.SaveChangesAsync(token);

            var downgrade = () => migrator.MigrateAsync(RestoreEvidenceMigration, token);
            await downgrade.Should().ThrowAsync<SqlException>().WithMessage("*pending verified genre moves*");
            (await dbContext.AudioGenreMoveIssues.CountAsync(token)).Should().Be(1);

            await dbContext.Discs.ExecuteDeleteAsync(token);
            (await dbContext.AudioGenreMoveIssues.CountAsync(token)).Should().Be(0);
            await downgrade();
            (await dbContext.Database.GetAppliedMigrationsAsync(token)).Last().Should().Be(RestoreEvidenceMigration);
        }
        finally
        {
            await dbContext.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Portable_id_migration_preserves_catalog_and_inventory_keys_and_assigns_unique_identities()
    {
        var databaseName = $"CadenzaPortableMigration_{Guid.NewGuid():N}";
        var options = new DbContextOptionsBuilder<CadenzaDbContext>()
            .UseSqlServer(
                $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;Encrypt=False")
            .Options;
        var token = TestContext.Current.CancellationToken;
        await using var dbContext = new CadenzaDbContext(options);
        try
        {
            await dbContext.Database.GetService<IMigrator>().MigrateAsync(PrePortableIdMigration, token);
            await dbContext.Database.ExecuteSqlRawAsync(
                """
                SET IDENTITY_INSERT dbo.Discs ON;
                INSERT INTO dbo.Discs (Id, DiscIndex, Title, Label, NotesMarkdown, Quality, LastModified)
                VALUES (120, 320, N'First migration disc', N'', N'', N'Good', '2026-01-01T08:00:00'),
                       (130, 330, N'Second migration disc', N'', N'', N'Good', '2026-01-01T09:00:00');
                SET IDENTITY_INSERT dbo.Discs OFF;
                SET IDENTITY_INSERT dbo.Tracks ON;
                INSERT INTO dbo.Tracks (Id, DiscId, TrackIndex, Genre, Composer, Title, NotesMarkdown, LastModified)
                VALUES (220, 120, 1, N'Classical', N'Composer', N'First track', N'', '2026-01-02T08:00:00'),
                       (230, 130, 1, N'Classical', N'Composer', N'Second track', N'', '2026-01-02T09:00:00');
                SET IDENTITY_INSERT dbo.Tracks OFF;
                INSERT INTO dbo.DiscFolderLocations (DiscId, ObservedDiscIndex, AudioStorageRootId, RelativeFolderPath,
                    RelativeFolderPathKey, NamingFormat, Status)
                VALUES (120, 320, 2, N'Migration fixture #0320', REPLICATE(N'A', 64), N'TrailingHash', N'Known');
                DECLARE @folderId bigint = SCOPE_IDENTITY();
                INSERT INTO dbo.AudioFileLocations (DiscFolderLocationId, PhysicalTrackIndex, RelativeFilePath,
                    RelativeFilePathKey, Status)
                VALUES (@folderId, 1, N'01 - Migration fixture.flac', REPLICATE(N'B', 64), N'Known');
                """, token);

            await dbContext.Database.MigrateAsync(token);
            var discs = await dbContext.Discs.Include(disc => disc.Tracks).OrderBy(disc => disc.Id).ToArrayAsync(token);
            discs.Select(disc => (disc.Id, disc.DiscIndex)).Should().Equal((120, 320), (130, 330));
            discs.Select(disc => disc.PortableId).Should().OnlyHaveUniqueItems().And.NotContain(Guid.Empty);
            var tracks = discs.SelectMany(disc => disc.Tracks).ToArray();
            tracks.Select(track => (track.Id, track.DiscId, track.TrackIndex)).Should().Equal((220, 120, 1), (230, 130, 1));
            tracks.Select(track => track.PortableId).Should().OnlyHaveUniqueItems().And.NotContain(Guid.Empty);
            tracks[0].LastModified.Should().Be(new DateTime(2026, 1, 2, 8, 0, 0, DateTimeKind.Unspecified));
            var observation = await dbContext.AudioFileLocations.Include(file => file.DiscFolderLocation).SingleAsync(token);
            observation.DiscFolderLocation.DiscId.Should().Be(120);
            observation.RelativeFilePath.Should().Be("01 - Migration fixture.flac");
            observation.Status.Should().Be(Cadenza.Application.Filesystem.AudioLocationStatus.Known);
        }
        finally
        {
            await using var cleanup = new CadenzaDbContext(options);
            await cleanup.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Representative_pre_catalog_state_database_migrates_to_current_schema()
    {
        var databaseName = $"CadenzaMigrationTests_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var options = new DbContextOptionsBuilder<CadenzaDbContext>()
            .UseSqlServer(connectionString, sqlServerOptions =>
                sqlServerOptions.UseCompatibilityLevel(CadenzaDbContext.SqlServerCompatibilityLevel))
            .Options;

        try
        {
            await using var dbContext = new CadenzaDbContext(options);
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
            await using var cleanupContext = new CadenzaDbContext(options);
            await cleanupContext.Database.EnsureDeletedAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Corrective_disc_inventory_migration_preserves_catalog_and_roots_but_clears_rejected_observations()
    {
        var databaseName = $"CadenzaLocationCorrection_{Guid.NewGuid():N}";
        var options = new DbContextOptionsBuilder<CadenzaDbContext>()
            .UseSqlServer(
                $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False")
            .Options;
        var cancellationToken = TestContext.Current.CancellationToken;

        try
        {
            await using var dbContext = new CadenzaDbContext(options);
            await dbContext.Database.EnsureDeletedAsync(cancellationToken);
            var migrator = dbContext.Database.GetService<IMigrator>();
            await migrator.MigrateAsync(RejectedTrackLocationMigration, cancellationToken);

            await SeedHistoricTrackAsync(dbContext, cancellationToken);

            await dbContext.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO [DiscFileLocations]
                    ([DiscId], [ObservedDiscIndex], [AudioStorageRootId], [RelativeFolderPath],
                     [RelativeFolderPathKey], [SegmentSuffix], [NamingFormat], [Status],
                     [LastSeenUtc], [LastVerifiedUtc])
                VALUES
                    ({HistoricDiscKey}, 907, 2, N'0907 Canti Seriosi', REPLICATE(N'A', 64), NULL,
                     N'Leading', N'Known', SYSUTCDATETIME(), SYSUTCDATETIME());

                DECLARE @LocationId bigint = CAST(SCOPE_IDENTITY() AS bigint);
                INSERT INTO [TrackFileLocations]
                    ([TrackId], [DiscFileLocationId], [ObservedTrackIndex], [RelativeFilePath],
                     [RelativeFilePathKey], [IsPreferred], [Status], [LastSeenUtc], [LastVerifiedUtc])
                VALUES
                    ({HistoricTrackKey}, @LocationId, 6, N'06 - Krol - Missa Muta - 1.flac',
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
            await using var cleanupContext = new CadenzaDbContext(options);
            await cleanupContext.Database.EnsureDeletedAsync(cancellationToken);
        }
    }

    [Fact]
    public async Task Disc_folder_location_rename_migration_preserves_folder_and_audio_file_rows()
    {
        var databaseName = $"CadenzaFolderLocationRename_{Guid.NewGuid():N}";
        var options = new DbContextOptionsBuilder<CadenzaDbContext>()
            .UseSqlServer(
                $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False")
            .Options;
        var cancellationToken = TestContext.Current.CancellationToken;

        try
        {
            await using var dbContext = new CadenzaDbContext(options);
            await dbContext.Database.EnsureDeletedAsync(cancellationToken);
            var migrator = dbContext.Database.GetService<IMigrator>();
            await migrator.MigrateAsync(CorrectedDiscInventoryMigration, cancellationToken);

            await SeedHistoricTrackAsync(dbContext, cancellationToken);

            await dbContext.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO [DiscFileLocations]
                    ([DiscId], [ObservedDiscIndex], [AudioStorageRootId], [RelativeFolderPath],
                     [RelativeFolderPathKey], [SegmentSuffix], [NamingFormat], [Status],
                     [LastSeenUtc], [LastVerifiedUtc])
                VALUES
                    ({HistoricDiscKey}, 907, 2, N'0907 Canti Seriosi', REPLICATE(N'C', 64), NULL,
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
            folderLocation.DiscId.Should().Be(HistoricDiscKey);
            folderLocation.ObservedDiscIndex.Should().Be(907);
            folderLocation.RelativeFolderPath.Should().Be("0907 Canti Seriosi");
            folderLocation.Status.Should().Be(Cadenza.Application.Filesystem.AudioLocationStatus.Known);
            folderLocation.LastSeenUtc.Should().Be(new DateTime(2026, 7, 14, 18, 0, 0));
            folderLocation.AudioFiles.Should().ContainSingle(file =>
                file.DiscFolderLocationId == folderLocation.Id
                && file.PhysicalTrackIndex == 6
                && file.RelativeFilePath == "06 - Krol - Missa Muta - 1.flac"
                && file.Status == Cadenza.Application.Filesystem.AudioLocationStatus.Known);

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
            await using var cleanupContext = new CadenzaDbContext(options);
            await cleanupContext.Database.EnsureDeletedAsync(cancellationToken);
        }
    }

    [Fact]
    public async Task Removing_parenthetical_format_discards_only_its_reproducible_location_inventory()
    {
        var databaseName = $"CadenzaRemoveParenthetical_{Guid.NewGuid():N}";
        var options = new DbContextOptionsBuilder<CadenzaDbContext>()
            .UseSqlServer(
                $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False")
            .Options;
        var cancellationToken = TestContext.Current.CancellationToken;

        try
        {
            await using var dbContext = new CadenzaDbContext(options);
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
            remaining.NamingFormat.Should().Be(Cadenza.Application.Filesystem.AudioFolderNamingFormat.TrailingHash);
            (await dbContext.AudioFileLocations.CountAsync(cancellationToken)).Should().Be(0);
        }
        finally
        {
            await using var cleanupContext = new CadenzaDbContext(options);
            await cleanupContext.Database.EnsureDeletedAsync(cancellationToken);
        }
    }

    private static Task<int> SeedHistoricTrackAsync(CadenzaDbContext dbContext, CancellationToken cancellationToken) =>
        dbContext.Database.ExecuteSqlAsync(
            $"""
            SET IDENTITY_INSERT [Discs] ON;
            INSERT INTO [Discs] ([Id], [DiscIndex], [Title], [Label], [Quality], [NotesMarkdown], [LastModified])
            VALUES ({HistoricDiscKey}, 907, N'Canti Seriosi', N'Classcd', N'Good', N'', SYSUTCDATETIME());
            SET IDENTITY_INSERT [Discs] OFF;
            SET IDENTITY_INSERT [Tracks] ON;
            INSERT INTO [Tracks] ([Id], [DiscId], [TrackIndex], [Genre], [Composer], [Title], [NotesMarkdown], [LastModified])
            VALUES ({HistoricTrackKey}, {HistoricDiscKey}, 1, N'Neoclassical', N'Krol', N'Missa Muta', N'', SYSUTCDATETIME());
            SET IDENTITY_INSERT [Tracks] OFF;
            """,
            cancellationToken);
}
