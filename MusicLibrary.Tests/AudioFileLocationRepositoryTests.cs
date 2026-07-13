using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Application.Models;
using MusicLibrary.Domain.Entities;
using MusicLibrary.Domain.Enums;
using MusicLibrary.Infrastructure.Backup;
using MusicLibrary.Infrastructure.Persistence;

namespace MusicLibrary.Tests;

public sealed class AudioFileLocationRepositoryTests
{
    [Fact]
    public async Task Renumbering_a_disc_marks_its_location_pair_stale_and_refreshes_snapshot()
    {
        var databaseName = $"MusicLibrary_AudioRenumber_{Guid.NewGuid():N}";
        var options = CreateOptions(databaseName);
        var cancellationToken = TestContext.Current.CancellationToken;

        try
        {
            var identity = await SeedCatalogAndLocationAsync(options, cancellationToken);
            Disc disc;
            await using (var loadContext = new MusicLibraryDbContext(options))
            {
                disc = await loadContext.Discs
                    .AsNoTracking()
                    .Include(candidate => candidate.Tracks)
                    .SingleAsync(cancellationToken);
            }

            disc.DiscIndex = 107;
            var snapshot = new RecordingSnapshot();
            var repository = new DiscRepository(new TestDbContextFactory(options), snapshot);
            await repository.UpdateDiscAsync(disc, cancellationToken);

            await using var verifyContext = new MusicLibraryDbContext(options);
            var discLocation = await verifyContext.DiscFileLocations.SingleAsync(cancellationToken);
            var trackLocation = await verifyContext.TrackFileLocations.SingleAsync(cancellationToken);
            discLocation.DiscId.Should().Be(identity.DiscId);
            discLocation.Status.Should().Be(AudioLocationStatus.Stale);
            trackLocation.TrackId.Should().Be(identity.TrackId);
            trackLocation.Status.Should().Be(AudioLocationStatus.Stale);
            trackLocation.IsPreferred.Should().BeFalse();
            snapshot.RefreshCount.Should().Be(1);
        }
        finally
        {
            await DeleteDatabaseAsync(options, cancellationToken);
        }
    }

    [Fact]
    public async Task Deleting_catalog_rows_preserves_disassociated_stale_observations()
    {
        var databaseName = $"MusicLibrary_AudioDelete_{Guid.NewGuid():N}";
        var options = CreateOptions(databaseName);
        var cancellationToken = TestContext.Current.CancellationToken;

        try
        {
            var identity = await SeedCatalogAndLocationAsync(options, cancellationToken);
            var snapshot = new RecordingSnapshot();
            var repository = new DiscRepository(new TestDbContextFactory(options), snapshot);

            await repository.DeleteTracksAndDiscsAsync(
                [identity.TrackId],
                [identity.DiscId],
                cancellationToken);

            await using var verifyContext = new MusicLibraryDbContext(options);
            var discLocation = await verifyContext.DiscFileLocations.SingleAsync(cancellationToken);
            var trackLocation = await verifyContext.TrackFileLocations.SingleAsync(cancellationToken);
            discLocation.DiscId.Should().BeNull();
            discLocation.Status.Should().Be(AudioLocationStatus.Stale);
            trackLocation.TrackId.Should().BeNull();
            trackLocation.Status.Should().Be(AudioLocationStatus.Stale);
            trackLocation.IsPreferred.Should().BeFalse();
            snapshot.RefreshCount.Should().Be(1);
        }
        finally
        {
            await DeleteDatabaseAsync(options, cancellationToken);
        }
    }

    [Fact]
    public async Task Moving_a_track_keeps_its_prior_file_observation_as_stale_evidence()
    {
        var databaseName = $"MusicLibrary_AudioMove_{Guid.NewGuid():N}";
        var options = CreateOptions(databaseName);
        var cancellationToken = TestContext.Current.CancellationToken;

        try
        {
            var identity = await SeedCatalogAndLocationAsync(options, cancellationToken);
            int targetDiscId;
            Track trackToMove;
            await using (var dbContext = new MusicLibraryDbContext(options))
            {
                var targetDisc = CreateDisc();
                targetDisc.DiscIndex = 107;
                targetDisc.Title = "Target";
                dbContext.Discs.Add(targetDisc);
                await dbContext.SaveChangesAsync(cancellationToken);
                targetDiscId = targetDisc.Id;
                trackToMove = await dbContext.Tracks
                    .AsNoTracking()
                    .SingleAsync(track => track.Id == identity.TrackId, cancellationToken);
            }

            trackToMove.DiscId = targetDiscId;
            var snapshot = new RecordingSnapshot();
            var repository = new DiscRepository(new TestDbContextFactory(options), snapshot);
            await repository.UpdateDiscsAndTracksAsync(
                [],
                [trackToMove],
                discToCreate: null,
                cancellationToken);

            await using var verifyContext = new MusicLibraryDbContext(options);
            var movedTrack = await verifyContext.Tracks.SingleAsync(
                track => track.Id == identity.TrackId,
                cancellationToken);
            var discLocation = await verifyContext.DiscFileLocations.SingleAsync(cancellationToken);
            var trackLocation = await verifyContext.TrackFileLocations.SingleAsync(cancellationToken);
            movedTrack.DiscId.Should().Be(targetDiscId);
            discLocation.DiscId.Should().BeNull();
            discLocation.Status.Should().Be(AudioLocationStatus.Stale);
            trackLocation.TrackId.Should().Be(identity.TrackId);
            trackLocation.Status.Should().Be(AudioLocationStatus.Stale);
            trackLocation.IsPreferred.Should().BeFalse();
            snapshot.RefreshCount.Should().Be(1);
        }
        finally
        {
            await DeleteDatabaseAsync(options, cancellationToken);
        }
    }

    [Fact]
    public async Task Native_export_version_6_contains_sql_filepath_observations()
    {
        var databaseName = $"MusicLibrary_AudioBackupExport_{Guid.NewGuid():N}";
        var options = CreateOptions(databaseName);
        var cancellationToken = TestContext.Current.CancellationToken;
        var backupPath = Path.Combine(Path.GetTempPath(), $"MusicLibrary-{Guid.NewGuid():N}.musiclibrary.json");

        try
        {
            var identity = await SeedCatalogAndLocationAsync(options, cancellationToken);
            var service = new MusicLibraryBackupService(new TestDbContextFactory(options));

            await service.ExportAsync(backupPath, cancellationToken);

            await using var stream = File.OpenRead(backupPath);
            var document = await JsonSerializer.DeserializeAsync<MusicLibraryBackupDocument>(
                stream,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true },
                cancellationToken);
            document.Should().NotBeNull();
            document!.FormatVersion.Should().Be(6);
            document.AudioStorageRoots.Should().HaveCount(3);
            document.DiscFileLocations.Should().ContainSingle(location =>
                location.CatalogDiscIndex == identity.DiscIndex
                && location.RelativeFolderPath == "Dvorak #0106");
            document.TrackFileLocations.Should().ContainSingle(location =>
                location.CatalogDiscIndex == identity.DiscIndex
                && location.CatalogTrackIndex == identity.TrackIndex
                && location.IsPreferred);

            await stream.DisposeAsync();
            await service.ReplaceFromBackupAsync(backupPath, cancellationToken);

            await using var verifyContext = new MusicLibraryDbContext(options);
            var importedTrack = await verifyContext.Tracks.SingleAsync(cancellationToken);
            var importedLocation = await verifyContext.TrackFileLocations.SingleAsync(cancellationToken);
            importedLocation.TrackId.Should().Be(importedTrack.Id);
            importedLocation.Status.Should().Be(AudioLocationStatus.Unverified);
            importedLocation.IsPreferred.Should().BeTrue();
        }
        finally
        {
            File.Delete(backupPath);
            await DeleteDatabaseAsync(options, cancellationToken);
        }
    }

    [Fact]
    public async Task Version_5_replacement_treats_filepath_payload_as_empty_and_keeps_old_observation_stale()
    {
        var databaseName = $"MusicLibrary_AudioBackupLegacy_{Guid.NewGuid():N}";
        var options = CreateOptions(databaseName);
        var cancellationToken = TestContext.Current.CancellationToken;
        var backupPath = Path.Combine(Path.GetTempPath(), $"MusicLibrary-{Guid.NewGuid():N}.musiclibrary.json");

        try
        {
            await SeedCatalogAndLocationAsync(options, cancellationToken);
            var document = new MusicLibraryBackupDocument(
                5,
                DateTime.UtcNow,
                "Music Library",
                "1.4.0",
                107,
                [CreateBackupDisc(106, "Replacement Dvorak")]);
            await using (var stream = File.Create(backupPath))
            {
                await JsonSerializer.SerializeAsync(stream, document, cancellationToken: cancellationToken);
            }

            var service = new MusicLibraryBackupService(new TestDbContextFactory(options));
            await service.ReplaceFromBackupAsync(backupPath, cancellationToken);

            await using var verifyContext = new MusicLibraryDbContext(options);
            var replacementTrack = await verifyContext.Tracks
                .Include(track => track.Disc)
                .SingleAsync(cancellationToken);
            var location = await verifyContext.TrackFileLocations.SingleAsync(cancellationToken);
            replacementTrack.Disc.Title.Should().Be("Replacement Dvorak");
            location.TrackId.Should().Be(replacementTrack.Id);
            location.Status.Should().Be(AudioLocationStatus.Stale);
            location.IsPreferred.Should().BeFalse();
        }
        finally
        {
            File.Delete(backupPath);
            await DeleteDatabaseAsync(options, cancellationToken);
        }
    }

    [Fact]
    public async Task Version_6_incremental_import_replaces_paths_only_for_tracks_whose_catalog_rows_update()
    {
        var databaseName = $"MusicLibrary_AudioBackupIncremental_{Guid.NewGuid():N}";
        var options = CreateOptions(databaseName);
        var cancellationToken = TestContext.Current.CancellationToken;
        var backupPath = Path.Combine(Path.GetTempPath(), $"MusicLibrary-{Guid.NewGuid():N}.musiclibrary.json");

        try
        {
            Disc disc;
            await using (var dbContext = new MusicLibraryDbContext(options))
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);
                disc = CreateDisc();
                disc.Tracks.Add(new Track
                {
                    TrackIndex = 2,
                    Genre = TrackGenre.Neoclassical,
                    Composer = "Dvorak",
                    Title = "Second track"
                });
                dbContext.Discs.Add(disc);
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            var oldDiscLocation = new AudioDiscLocationObservation(
                "NeoclassicalMusic",
                "Dvorak #0106",
                106,
                null,
                AudioFolderNamingFormat.TrailingHash,
                AudioLocationStatus.Known,
                disc.Id,
                DateTime.UtcNow,
                DateTime.UtcNow);
            var oldTracks = disc.Tracks.OrderBy(track => track.TrackIndex).Select(track =>
                new AudioTrackLocationObservation(
                    oldDiscLocation,
                    $"{track.TrackIndex:00} - Old.flac",
                    track.TrackIndex,
                    AudioLocationStatus.Known,
                    track.Id,
                    false,
                    DateTime.UtcNow,
                    DateTime.UtcNow)).ToArray();
            var locationRepository = new AudioFileLocationRepository(new TestDbContextFactory(options));
            await locationRepository.ReconcileScanAsync(
                new AudioLocationScanRequest("NeoclassicalMusic", AudioLocationScanScope.Root, []),
                new AudioLocationScanResult(
                    "NeoclassicalMusic",
                    DateTime.UtcNow,
                    DateTime.UtcNow,
                    true,
                    [oldDiscLocation],
                    oldTracks,
                    []),
                cancellationToken);

            var firstTrack = disc.Tracks.Single(track => track.TrackIndex == 1);
            var secondTrack = disc.Tracks.Single(track => track.TrackIndex == 2);
            var document = new MusicLibraryBackupDocument(
                6,
                DateTime.UtcNow,
                "Music Library",
                "1.4.0",
                107,
                [new MusicLibraryBackupDisc(
                    106,
                    disc.Title,
                    disc.Label,
                    null,
                    nameof(DiscMedia.CD),
                    null,
                    null,
                    null,
                    null,
                    null,
                    nameof(DiscQuality.Good),
                    string.Empty,
                    disc.LastModified.AddMinutes(-1),
                    [
                        CreateBackupTrack(1, "Updated first track", firstTrack.LastModified.AddMinutes(1)),
                        CreateBackupTrack(2, "Backup second track", secondTrack.LastModified.AddMinutes(-1))
                    ])],
                [new MusicLibraryBackupStorageRoot(
                    "NeoclassicalMusic",
                    "MUSIC",
                    @"F:\MUSIC\NEOCLASSICAL",
                    nameof(AudioStorageRootRole.Curated),
                    0,
                    true)],
                [new MusicLibraryBackupDiscLocation(
                    106,
                    106,
                    "NeoclassicalMusic",
                    "Dvorak #0106",
                    null,
                    nameof(AudioFolderNamingFormat.TrailingHash),
                    nameof(AudioLocationStatus.Known),
                    DateTime.UtcNow,
                    DateTime.UtcNow)],
                [
                    new MusicLibraryBackupTrackLocation(
                        106, 1, 1, "NeoclassicalMusic", "Dvorak #0106",
                        "01 - Updated.flac", true, nameof(AudioLocationStatus.Known),
                        DateTime.UtcNow, DateTime.UtcNow),
                    new MusicLibraryBackupTrackLocation(
                        106, 2, 2, "NeoclassicalMusic", "Dvorak #0106",
                        "02 - Should not import.flac", true, nameof(AudioLocationStatus.Known),
                        DateTime.UtcNow, DateTime.UtcNow)
                ]);
            await using (var stream = File.Create(backupPath))
            {
                await JsonSerializer.SerializeAsync(stream, document, cancellationToken: cancellationToken);
            }

            var service = new MusicLibraryBackupService(new TestDbContextFactory(options));
            var result = await service.ImportNewOrModifiedFromBackupAsync(backupPath, cancellationToken);

            result.UpdatedTrackCount.Should().Be(1);
            result.SkippedTrackCount.Should().Be(1);
            await using var verifyContext = new MusicLibraryDbContext(options);
            var savedTracks = await verifyContext.Tracks.OrderBy(track => track.TrackIndex).ToArrayAsync(cancellationToken);
            savedTracks[0].Title.Should().Be("Updated first track");
            savedTracks[1].Title.Should().Be("Second track");
            var savedLocations = await verifyContext.TrackFileLocations
                .Include(location => location.Track)
                .ToArrayAsync(cancellationToken);
            savedLocations.Should().ContainSingle(location =>
                location.TrackId == savedTracks[0].Id
                && location.RelativeFilePath == "01 - Updated.flac"
                && location.Status == AudioLocationStatus.Unverified
                && location.IsPreferred);
            savedLocations.Should().ContainSingle(location =>
                location.TrackId == savedTracks[0].Id
                && location.RelativeFilePath == "01 - Old.flac"
                && location.Status == AudioLocationStatus.Stale
                && !location.IsPreferred);
            savedLocations.Should().ContainSingle(location =>
                location.TrackId == savedTracks[1].Id
                && location.RelativeFilePath == "02 - Old.flac"
                && location.Status == AudioLocationStatus.Known
                && location.IsPreferred);
            savedLocations.Should().NotContain(location =>
                location.RelativeFilePath == "02 - Should not import.flac");
        }
        finally
        {
            File.Delete(backupPath);
            await DeleteDatabaseAsync(options, cancellationToken);
        }
    }

    [Fact]
    public async Task Reconcile_marks_multiple_verified_copies_as_conflict_and_prefers_curated_root()
    {
        var databaseName = $"MusicLibrary_AudioLocations_{Guid.NewGuid():N}";
        var options = CreateOptions(databaseName);
        var cancellationToken = TestContext.Current.CancellationToken;

        try
        {
            int discId;
            int trackId;
            await using (var dbContext = new MusicLibraryDbContext(options))
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);
                var disc = CreateDisc();
                dbContext.Discs.Add(disc);
                await dbContext.SaveChangesAsync(cancellationToken);
                discId = disc.Id;
                trackId = disc.Tracks.Single().Id;
            }

            var repository = new AudioFileLocationRepository(new TestDbContextFactory(options));
            var identity = new AudioCatalogTrackIdentity(discId, 106, trackId, 1);
            await repository.ReconcileScanAsync(
                new AudioLocationScanRequest(
                    "NeoclassicalCdRip",
                    AudioLocationScanScope.Root,
                    []),
                CreateScan("NeoclassicalCdRip", "0106 Dvorak", identity),
                cancellationToken);
            await repository.ReconcileScanAsync(
                new AudioLocationScanRequest(
                    "NeoclassicalMusic",
                    AudioLocationScanScope.Root,
                    []),
                CreateScan("NeoclassicalMusic", "Dvorak #0106", identity),
                cancellationToken);

            var snapshot = await repository.LoadSnapshotAsync(cancellationToken);
            var locations = snapshot.TrackLocations.Where(location => location.CatalogTrackId == trackId).ToArray();

            locations.Should().HaveCount(2);
            locations.Should().OnlyContain(location => location.Status == AudioLocationStatus.Conflict);
            locations.Should().ContainSingle(location => location.IsPreferred)
                .Which.DiscLocation.RootKey.Should().Be("NeoclassicalMusic");

            var staging = locations.Single(location =>
                location.DiscLocation.RootKey == "NeoclassicalCdRip");
            await repository.SetPreferredTrackLocationAsync(
                trackId,
                staging.DiscLocation.RootKey,
                staging.DiscLocation.RelativeFolderPath,
                staging.RelativeFilePath,
                cancellationToken);
            var manuallyPreferred = await repository.LoadSnapshotAsync(cancellationToken);
            manuallyPreferred.TrackLocations.Should().ContainSingle(location => location.IsPreferred)
                .Which.DiscLocation.RootKey.Should().Be("NeoclassicalCdRip");
        }
        finally
        {
            await DeleteDatabaseAsync(options, cancellationToken);
        }
    }

    [Fact]
    public async Task Failed_root_scan_preserves_last_known_locations()
    {
        var databaseName = $"MusicLibrary_AudioUnavailable_{Guid.NewGuid():N}";
        var options = CreateOptions(databaseName);
        var cancellationToken = TestContext.Current.CancellationToken;

        try
        {
            int discId;
            int trackId;
            await using (var dbContext = new MusicLibraryDbContext(options))
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);
                var disc = CreateDisc();
                dbContext.Discs.Add(disc);
                await dbContext.SaveChangesAsync(cancellationToken);
                discId = disc.Id;
                trackId = disc.Tracks.Single().Id;
            }

            var repository = new AudioFileLocationRepository(new TestDbContextFactory(options));
            var identity = new AudioCatalogTrackIdentity(discId, 106, trackId, 1);
            var request = new AudioLocationScanRequest(
                "NeoclassicalMusic",
                AudioLocationScanScope.Root,
                []);
            await repository.ReconcileScanAsync(
                request,
                CreateScan("NeoclassicalMusic", "Dvorak #0106", identity),
                cancellationToken);
            var failedAt = DateTime.UtcNow;
            await repository.ReconcileScanAsync(
                request,
                new AudioLocationScanResult(
                    "NeoclassicalMusic",
                    failedAt,
                    failedAt,
                    false,
                    [],
                    [],
                    [new AudioLocationScanIssue(
                        "unavailable-root",
                        @"F:\MUSIC\NEOCLASSICAL",
                        AudioLocationStatus.UnavailableRoot,
                        "unavailable")]),
                cancellationToken);

            var snapshot = await repository.LoadSnapshotAsync(cancellationToken);
            snapshot.TrackLocations.Should().ContainSingle(location =>
                location.CatalogTrackId == trackId
                && location.Status == AudioLocationStatus.Known
                && location.IsPreferred);
            await using var verifyContext = new MusicLibraryDbContext(options);
            (await verifyContext.AudioStorageRoots.SingleAsync(
                root => root.Key == "NeoclassicalMusic",
                cancellationToken)).LastFailedScanUtc.Should().Be(failedAt);
        }
        finally
        {
            await DeleteDatabaseAsync(options, cancellationToken);
        }
    }

    private static AudioLocationScanResult CreateScan(
        string rootKey,
        string relativeFolderPath,
        AudioCatalogTrackIdentity identity)
    {
        var now = DateTime.UtcNow;
        var disc = new AudioDiscLocationObservation(
            rootKey,
            relativeFolderPath,
            identity.DiscIndex,
            null,
            relativeFolderPath.StartsWith('0')
                ? AudioFolderNamingFormat.Leading
                : AudioFolderNamingFormat.TrailingHash,
            AudioLocationStatus.Known,
            null,
            now,
            now);
        var track = new AudioTrackLocationObservation(
            disc,
            "01 - Quartet.flac",
            identity.TrackIndex,
            AudioLocationStatus.Known,
            null,
            false,
            now,
            now);
        return new AudioLocationScanResult(rootKey, now, now, true, [disc], [track], []);
    }

    private static async Task<AudioCatalogTrackIdentity> SeedCatalogAndLocationAsync(
        DbContextOptions<MusicLibraryDbContext> options,
        CancellationToken cancellationToken)
    {
        int discId;
        int trackId;
        await using (var dbContext = new MusicLibraryDbContext(options))
        {
            await dbContext.Database.EnsureCreatedAsync(cancellationToken);
            var disc = CreateDisc();
            dbContext.Discs.Add(disc);
            await dbContext.SaveChangesAsync(cancellationToken);
            discId = disc.Id;
            trackId = disc.Tracks.Single().Id;
        }

        var identity = new AudioCatalogTrackIdentity(discId, 106, trackId, 1);
        var repository = new AudioFileLocationRepository(new TestDbContextFactory(options));
        await repository.ReconcileScanAsync(
            new AudioLocationScanRequest("NeoclassicalMusic", AudioLocationScanScope.Root, []),
            CreateScan("NeoclassicalMusic", "Dvorak #0106", identity),
            cancellationToken);
        return identity;
    }

    private static MusicLibraryBackupDisc CreateBackupDisc(int discIndex, string title) =>
        new(
            discIndex,
            title,
            "Label",
            null,
            nameof(DiscMedia.CD),
            null,
            null,
            null,
            null,
            null,
            nameof(DiscQuality.Good),
            string.Empty,
            DateTime.UtcNow,
            [new MusicLibraryBackupTrack(
                1,
                nameof(TrackGenre.Neoclassical),
                "Dvorak",
                null,
                "Quartet",
                null,
                null,
                null,
                null,
                string.Empty,
                DateTime.UtcNow)]);

    private static MusicLibraryBackupTrack CreateBackupTrack(
        int trackIndex,
        string title,
        DateTime lastModifiedUtc) =>
        new(
            trackIndex,
            nameof(TrackGenre.Neoclassical),
            "Dvorak",
            null,
            title,
            null,
            null,
            null,
            null,
            string.Empty,
            lastModifiedUtc);

    private static Disc CreateDisc() => new()
    {
        DiscIndex = 106,
        Title = "Dvorak",
        Label = "Label",
        Quality = DiscQuality.Good,
        Tracks =
        {
            new Track
            {
                TrackIndex = 1,
                Genre = TrackGenre.Neoclassical,
                Composer = "Dvorak",
                Title = "Quartet"
            }
        }
    };

    private static DbContextOptions<MusicLibraryDbContext> CreateOptions(string databaseName) =>
        new DbContextOptionsBuilder<MusicLibraryDbContext>()
            .UseSqlServer(
                $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False")
            .Options;

    private static async Task DeleteDatabaseAsync(
        DbContextOptions<MusicLibraryDbContext> options,
        CancellationToken cancellationToken)
    {
        await using var dbContext = new MusicLibraryDbContext(options);
        await dbContext.Database.EnsureDeletedAsync(cancellationToken);
    }

    private sealed class TestDbContextFactory : IDbContextFactory<MusicLibraryDbContext>
    {
        private readonly DbContextOptions<MusicLibraryDbContext> options;

        public TestDbContextFactory(DbContextOptions<MusicLibraryDbContext> options)
        {
            this.options = options;
        }

        public MusicLibraryDbContext CreateDbContext() => new(options);

        public ValueTask<MusicLibraryDbContext> CreateDbContextAsync(
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(CreateDbContext());
    }

    private sealed class RecordingSnapshot : IAudioLocationSnapshot
    {
        public AudioLocationSnapshotState Current { get; } = AudioLocationSnapshotState.Empty;

        public int RefreshCount { get; private set; }

        public Task RefreshAsync(CancellationToken cancellationToken = default)
        {
            RefreshCount++;
            return Task.CompletedTask;
        }
    }
}
