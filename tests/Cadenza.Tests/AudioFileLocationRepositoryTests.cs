using System.Text.Json;
using System.Globalization;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;
using Cadenza.Infrastructure.Backup;
using Cadenza.Infrastructure.Persistence;

namespace Cadenza.Tests;

// Exercises SQL filepath reconciliation, observation retention, and scoped startup reads against disposable catalogs.
public sealed class AudioFileLocationRepositoryTests
{
    [Fact]
    public async Task Unmatched_inventory_survives_failed_and_partial_scans_then_moves_to_known_when_verified()
    {
        var options = CreateOptions($"Cadenza_UnmatchedAudio_{Guid.NewGuid():N}");
        var token = TestContext.Current.CancellationToken;
        var factory = new TestDbContextFactory(options);
        const string rootKey = "explicit-new";
        const string rootPath = @"D:\Staging\-incoming-";
        const string loose = @"Unnumbered\Prelude.flac";
        const string numbered = "0199 Discovered";
        const string numberedFile = "01 - Work.flac";
        const string empty = "0200 Empty";
        try
        {
            await using var context = new CadenzaDbContext(options);
            await context.Database.EnsureCreatedAsync(token);
            context.AudioStorageRoots.Add(new AudioStorageRootEntity
            {
                Key = rootKey, RootPath = rootPath, DisplayName = "NEW", Role = AudioStorageRootRole.Staging
            });
            await context.SaveChangesAsync(token);
            var repository = new AudioFileLocationRepository(factory);
            var fullRequest = new AudioLocationScanRequest(rootKey, AudioLocationScanScope.Root, []);
            var discovery = CreateScan(rootKey, numbered, 199, numberedFile);
            discovery = discovery with
            {
                DiscLocations = discovery.DiscLocations.Concat(CreateScan(rootKey, empty, 200).DiscLocations).ToArray(),
                LooseAudioFilePaths = [loose, loose]
            };
            await repository.ReconcileScanAsync(fullRequest, discovery, rootPath, token);
            var first = await repository.LoadSnapshotAsync(token);
            first.UnmatchedLocations.Select(location => (location.RelativePath, location.ObservedDiscIndex, location.IsFolder))
                .Should().BeEquivalentTo(new (string, int?, bool)[]
                {
                    (loose, null, false), (Path.Combine(numbered, numberedFile), 199, false), (empty, 200, true)
                });

            var failed = CreateSuccessfulEmptyScan(rootKey) with { RootEnumerationSucceeded = false };
            await repository.ReconcileScanAsync(fullRequest, failed, rootPath, token);
            var offline = await repository.LoadSnapshotAsync(token);
            offline.Roots.Single(root => root.Key == rootKey).IsUnavailable.Should().BeTrue();
            offline.UnmatchedLocations.Should().BeEquivalentTo(first.UnmatchedLocations);

            var disc = CreateDisc(199, "Discovered", 1);
            disc.Tracks.Single().Genre = TrackGenre.Unassigned;
            context.Discs.Add(disc);
            await context.SaveChangesAsync(token);
            var selected = new AudioLocationScanRequest(rootKey, AudioLocationScanScope.Selected, [new(disc.Id, 199)]);
            await repository.ReconcileScanAsync(selected, CreateScan(rootKey, numbered, 199, numberedFile), rootPath, token);
            var verified = await repository.LoadSnapshotAsync(token);
            verified.UnmatchedLocations.Select(location => location.RelativePath).Should().BeEquivalentTo(loose, empty);
            verified.AudioFileLocations.Should().ContainSingle(file => file.DiscLocation.CatalogDiscId == disc.Id
                && file.RelativeFilePath == numberedFile && file.Status == AudioLocationStatus.Known);
            verified.Roots.Single(root => root.Key == rootKey).IsUnavailable.Should().BeFalse();

            await repository.ReconcileScanAsync(fullRequest, CreateScan(rootKey, numbered, 199, numberedFile), rootPath, token);
            (await repository.LoadSnapshotAsync(token)).UnmatchedLocations.Should().BeEmpty();
        }
        finally
        {
            await DeleteDatabaseAsync(options, token);
        }
    }

    [Fact]
    public async Task Scoped_music_index_SQL_matches_the_full_snapshot_in_every_limiting_tier()
    {
        var options = CreateOptions($"Cadenza_ScopedIndex_{Guid.NewGuid():N}");
        var token = TestContext.Current.CancellationToken;
        var factory = new TestDbContextFactory(options);
        var split = CreateDisc(106, "Split disc", 3);
        var primeOnly = CreateDisc(104, "Prime folder only", 1);
        var disabledOnly = CreateDisc(105, "Disabled location", 1);
        var splitTracks = split.Tracks.OrderBy(track => track.TrackIndex).ToArray();
        splitTracks[0].Title = "Piano Trio no. 7 in D major";
        splitTracks[0].Opus = "Hob. XV 7";
        splitTracks[1].Title = "String Quartet in A major";
        splitTracks[1].Opus = "9.6";
        splitTracks[2].Title = "Unmatched Rhapsody";

        try
        {
            await using (var context = new CadenzaDbContext(options))
            {
                await context.Database.EnsureCreatedAsync(token);
                var rootsByKey = await context.AudioStorageRoots.ToDictionaryAsync(root => root.Key, token);
                var disabled = rootsByKey["NeoclassicalCdRip"];
                disabled.IsEnabled = false;
                context.AddRange(split, primeOnly, disabledOnly);
                context.AddRange(
                    IndexFolder(split, rootsByKey["NeoclassicalMusic"], "01 - Piano Trio no. 7 in D major Hob. XV - I. Andante.flac"),
                    IndexFolder(split, rootsByKey["NeoclassicalMusicLessGood"], "01 - String Quartet op.9,6 in A major Hob.III-24 - 1 Moderato.flac"),
                    IndexFolder(primeOnly, rootsByKey["NeoclassicalMusic"]),
                    IndexFolder(primeOnly, rootsByKey["NeoclassicalMusicLessGood"], "01 - Catalog work 1.flac", AudioLocationStatus.Stale),
                    IndexFolder(disabledOnly, disabled, "01 - Catalog work 1.flac"));
                await context.SaveChangesAsync(token);
            }

            var rowSource = new EfCoreLibraryViewRowSource(factory);
            var query = new CadenzaQueryService(new DiscRepository(factory), rowSource);
            var snapshot = await new AudioFileLocationRepository(factory).LoadSnapshotAsync(token);
            var confidence = new CatalogTrackTierConfidenceIndex(snapshot);
            var allRows = new List<LibraryViewRow>();
            await foreach (var row in query.StreamRowsAsync(null, LibraryViewMode.AllDiscs, "index", null, token))
            {
                allRows.Add(row);
            }

            foreach (var scope in new[] { LibraryDataScope.Prime, LibraryDataScope.New, LibraryDataScope.SecondSort })
            {
                var membership = LibraryDataScopeClassifier.Classify(snapshot, scope);
                var expected = allRows.Where(row => membership.IncludesCatalogDisc(row.DiscId)
                    && confidence.IncludesTrack(row.TrackId, scope));
                var actual = await query.TryLoadMusicIndexAsync(null, LibraryViewMode.AllDiscs, "index", null, scope, null, token);
                actual!.Rows.Should().Equal(expected);
            }

            var primeInputs = await rowSource.LoadScopedIndexInputsAsync(LibraryDataScope.Prime, cancellationToken: token);
            primeInputs!.Files.Should().HaveCount(2).And.OnlyContain(file => file.DiscId == split.Id);
            var prime = await query.TryLoadMusicIndexAsync(null, LibraryViewMode.AllDiscs, "index", null, LibraryDataScope.Prime, null, token);
            prime!.Rows.Select(row => row.TrackId).Should().Equal(primeOnly.Tracks.Single().Id, splitTracks[0].Id, splitTracks[2].Id);

            var culture = CultureInfo.CurrentCulture;
            await new MusicIndexTrackPositionStore(factory).RebuildMissingAsync(culture, token);
            var rankedAll = await query.TryLoadMusicIndexAsync(null, LibraryViewMode.AllDiscs, "index", null, LibraryDataScope.All, culture, token);
            foreach (var scope in new[] { LibraryDataScope.Prime, LibraryDataScope.New, LibraryDataScope.SecondSort })
            {
                var membership = LibraryDataScopeClassifier.Classify(snapshot, scope);
                var expected = rankedAll!.Rows.Where(row => membership.IncludesCatalogDisc(row.DiscId)
                    && confidence.IncludesTrack(row.TrackId, scope));
                var ranked = await query.TryLoadMusicIndexAsync(null, LibraryViewMode.AllDiscs, "index", null, scope, culture, token);
                ranked!.OrderVersion.Should().Equal(MusicIndexDisplayOrder.CreateVersion(culture));
                ranked.Rows.Should().Equal(expected);
            }
        }
        finally
        {
            await DeleteDatabaseAsync(options, token);
        }
    }

    [Fact]
    public async Task Forgetting_stale_and_missing_locations_deletes_only_observations_and_deduplicates_targets()
    {
        var options = CreateOptions($"Cadenza_AudioForget_{Guid.NewGuid():N}");
        var cancellationToken = TestContext.Current.CancellationToken;

        try
        {
            var seeded = await SeedCatalogAsync(options, 106, 1, cancellationToken);
            var repository = new AudioFileLocationRepository(new TestDbContextFactory(options));
            await repository.ReconcileScanAsync(
                new AudioLocationScanRequest("NeoclassicalMusic", AudioLocationScanScope.Root, []),
                CreateScan("NeoclassicalMusic", "Dvorak #0106", 106, 2),
                cancellationToken);
            await repository.ReconcileScanAsync(
                new AudioLocationScanRequest("NeoclassicalCdRip", AudioLocationScanScope.Root, []),
                CreateScan("NeoclassicalCdRip", "0106 Dvorak", 106, 1),
                cancellationToken);

            await using (var arrangeContext = new CadenzaDbContext(options))
            {
                var locations = await arrangeContext.DiscFolderLocations
                    .Include(location => location.AudioStorageRoot)
                    .Include(location => location.AudioFiles)
                    .ToArrayAsync(cancellationToken);
                var stale = locations.Single(location => location.AudioStorageRoot.Key == "NeoclassicalMusic");
                stale.Status = AudioLocationStatus.Stale;
                foreach (var file in stale.AudioFiles)
                {
                    file.Status = AudioLocationStatus.Stale;
                }

                var missing = locations.Single(location => location.AudioStorageRoot.Key == "NeoclassicalCdRip");
                missing.Status = AudioLocationStatus.Missing;
                foreach (var file in missing.AudioFiles)
                {
                    file.Status = AudioLocationStatus.Missing;
                }

                await arrangeContext.SaveChangesAsync(cancellationToken);
            }

            var staleTarget = new AudioLocationForgetTarget(
                "NeoclassicalMusic",
                "Dvorak #0106",
                106);
            var result = await repository.ForgetLocationsAsync(
                [
                    staleTarget,
                    staleTarget,
                    new AudioLocationForgetTarget("NeoclassicalCdRip", "0106 Dvorak", 106)
                ],
                cancellationToken);

            result.Should().Be(new AudioLocationForgetResult(2, 3));
            await using var verifyContext = new CadenzaDbContext(options);
            (await verifyContext.DiscFolderLocations.CountAsync(cancellationToken)).Should().Be(0);
            (await verifyContext.AudioFileLocations.CountAsync(cancellationToken)).Should().Be(0);
            (await verifyContext.Discs.SingleAsync(cancellationToken)).Id.Should().Be(seeded.DiscId);
            (await verifyContext.Tracks.CountAsync(cancellationToken)).Should().Be(1);
        }
        finally
        {
            await DeleteDatabaseAsync(options, cancellationToken);
        }
    }

    [Fact]
    public async Task Forgetting_a_stale_child_file_preserves_its_active_folder_and_sibling_files()
    {
        var options = CreateOptions($"Cadenza_AudioForgetFile_{Guid.NewGuid():N}");
        var cancellationToken = TestContext.Current.CancellationToken;

        try
        {
            var seeded = await SeedCatalogAsync(options, 106, 1, cancellationToken);
            var repository = new AudioFileLocationRepository(new TestDbContextFactory(options));
            await repository.ReconcileScanAsync(
                new AudioLocationScanRequest("NeoclassicalMusic", AudioLocationScanScope.Root, []),
                CreateScan("NeoclassicalMusic", "Dvorak #0106", 106, 2),
                cancellationToken);

            await using (var arrangeContext = new CadenzaDbContext(options))
            {
                var staleFile = await arrangeContext.AudioFileLocations
                    .OrderBy(location => location.PhysicalTrackIndex)
                    .FirstAsync(cancellationToken);
                staleFile.Status = AudioLocationStatus.Stale;
                await arrangeContext.SaveChangesAsync(cancellationToken);
            }

            var result = await repository.ForgetLocationsAsync(
                [
                    new AudioLocationForgetTarget(
                        "NeoclassicalMusic",
                        "Dvorak #0106",
                        106,
                        "01 - Missa Muta physical track.flac")
                ],
                cancellationToken);

            result.Should().Be(new AudioLocationForgetResult(0, 1));
            await using var verifyContext = new CadenzaDbContext(options);
            var folder = await verifyContext.DiscFolderLocations.SingleAsync(cancellationToken);
            folder.Status.Should().Be(AudioLocationStatus.Known);
            folder.DiscId.Should().Be(seeded.DiscId);
            var remainingFile = await verifyContext.AudioFileLocations.SingleAsync(cancellationToken);
            remainingFile.RelativeFilePath.Should().Be("02 - Missa Muta physical track.flac");
            remainingFile.Status.Should().Be(AudioLocationStatus.Known);
            (await verifyContext.Discs.CountAsync(cancellationToken)).Should().Be(1);
        }
        finally
        {
            await DeleteDatabaseAsync(options, cancellationToken);
        }
    }

    [Fact]
    public async Task Forgetting_rejects_an_active_child_file_without_deleting_its_folder()
    {
        var options = CreateOptions($"Cadenza_AudioForgetActiveFile_{Guid.NewGuid():N}");
        var cancellationToken = TestContext.Current.CancellationToken;

        try
        {
            await SeedCatalogAndLocationAsync(options, cancellationToken);
            var repository = new AudioFileLocationRepository(new TestDbContextFactory(options));
            Func<Task> act = () => repository.ForgetLocationsAsync(
                [
                    new AudioLocationForgetTarget(
                        "NeoclassicalMusic",
                        "Dvorak #0106",
                        106,
                        "01 - Missa Muta physical track.flac")
                ],
                cancellationToken);

            await act.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("*file observation*now Known*");
            await using var verifyContext = new CadenzaDbContext(options);
            (await verifyContext.DiscFolderLocations.CountAsync(cancellationToken)).Should().Be(1);
            (await verifyContext.AudioFileLocations.CountAsync(cancellationToken)).Should().Be(1);
        }
        finally
        {
            await DeleteDatabaseAsync(options, cancellationToken);
        }
    }

    [Fact]
    public async Task Forgetting_rejects_an_active_location_without_deleting_any_observation()
    {
        var options = CreateOptions($"Cadenza_AudioForgetActive_{Guid.NewGuid():N}");
        var cancellationToken = TestContext.Current.CancellationToken;

        try
        {
            await SeedCatalogAndLocationAsync(options, cancellationToken);
            var repository = new AudioFileLocationRepository(new TestDbContextFactory(options));
            Func<Task> act = () => repository.ForgetLocationsAsync(
                [new AudioLocationForgetTarget("NeoclassicalMusic", "Dvorak #0106", 106)],
                cancellationToken);

            await act.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("*now Known*");
            await using var verifyContext = new CadenzaDbContext(options);
            (await verifyContext.DiscFolderLocations.CountAsync(cancellationToken)).Should().Be(1);
            (await verifyContext.AudioFileLocations.CountAsync(cancellationToken)).Should().Be(1);
        }
        finally
        {
            await DeleteDatabaseAsync(options, cancellationToken);
        }
    }

    [Fact]
    public async Task Forgetting_rejects_a_missing_target_without_partially_deleting_valid_targets()
    {
        var options = CreateOptions($"Cadenza_AudioForgetMissing_{Guid.NewGuid():N}");
        var cancellationToken = TestContext.Current.CancellationToken;

        try
        {
            await SeedCatalogAndLocationAsync(options, cancellationToken);
            await using (var arrangeContext = new CadenzaDbContext(options))
            {
                var location = await arrangeContext.DiscFolderLocations
                    .Include(candidate => candidate.AudioFiles)
                    .SingleAsync(cancellationToken);
                location.Status = AudioLocationStatus.Stale;
                foreach (var file in location.AudioFiles)
                {
                    file.Status = AudioLocationStatus.Stale;
                }

                await arrangeContext.SaveChangesAsync(cancellationToken);
            }

            var repository = new AudioFileLocationRepository(new TestDbContextFactory(options));
            Func<Task> act = () => repository.ForgetLocationsAsync(
                [
                    new AudioLocationForgetTarget("NeoclassicalMusic", "Dvorak #0106", 106),
                    new AudioLocationForgetTarget("NeoclassicalMusic", "Not retained #0107", 107)
                ],
                cancellationToken);

            await act.Should().ThrowAsync<InvalidOperationException>()
                .WithMessage("*no longer exists*");
            await using var verifyContext = new CadenzaDbContext(options);
            (await verifyContext.DiscFolderLocations.CountAsync(cancellationToken)).Should().Be(1);
            (await verifyContext.AudioFileLocations.CountAsync(cancellationToken)).Should().Be(1);
        }
        finally
        {
            await DeleteDatabaseAsync(options, cancellationToken);
        }
    }

    [Fact]
    public async Task Renumbering_a_disc_marks_its_complete_physical_inventory_stale()
    {
        var options = CreateOptions($"Cadenza_AudioRenumber_{Guid.NewGuid():N}");
        var cancellationToken = TestContext.Current.CancellationToken;

        try
        {
            var seeded = await SeedCatalogAndLocationAsync(options, cancellationToken);
            Disc disc;
            await using (var dbContext = new CadenzaDbContext(options))
            {
                disc = await dbContext.Discs.AsNoTracking()
                    .Include(candidate => candidate.Tracks)
                    .SingleAsync(cancellationToken);
            }

            disc.DiscIndex = 107;
            await new DiscRepository(new TestDbContextFactory(options))
                .UpdateDiscAsync(disc, cancellationToken, allowLocationChanges: true);

            await using var verifyContext = new CadenzaDbContext(options);
            var discLocation = await verifyContext.DiscFolderLocations.SingleAsync(cancellationToken);
            var audioFile = await verifyContext.AudioFileLocations.SingleAsync(cancellationToken);
            discLocation.DiscId.Should().Be(seeded.DiscId);
            discLocation.Status.Should().Be(AudioLocationStatus.Stale);
            audioFile.Status.Should().Be(AudioLocationStatus.Stale);
        }
        finally
        {
            await DeleteDatabaseAsync(options, cancellationToken);
        }
    }

    [Fact]
    public async Task Editing_or_moving_a_catalog_track_does_not_reassign_disc_owned_audio_files()
    {
        var options = CreateOptions($"Cadenza_AudioMove_{Guid.NewGuid():N}");
        var cancellationToken = TestContext.Current.CancellationToken;

        try
        {
            int sourceDiscId;
            int targetDiscId;
            Track trackToMove;
            await using (var dbContext = new CadenzaDbContext(options))
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);
                var source = CreateDisc(106, "Source", 2);
                var target = CreateDisc(107, "Target", 1);
                dbContext.Discs.AddRange(source, target);
                await dbContext.SaveChangesAsync(cancellationToken);
                sourceDiscId = source.Id;
                targetDiscId = target.Id;
                trackToMove = source.Tracks.OrderBy(track => track.TrackIndex).First();
            }

            var locationRepository = new AudioFileLocationRepository(new TestDbContextFactory(options));
            await locationRepository.ReconcileScanAsync(
                new AudioLocationScanRequest("NeoclassicalMusic", AudioLocationScanScope.Root, []),
                CreateScan("NeoclassicalMusic", "Source #0106", 106, 2),
                cancellationToken);

            trackToMove.DiscId = targetDiscId;
            await new DiscRepository(new TestDbContextFactory(options))
                .UpdateDiscsAndTracksAsync([], [trackToMove], null, cancellationToken, allowLocationChanges: true);

            await using var verifyContext = new CadenzaDbContext(options);
            (await verifyContext.Tracks.SingleAsync(track => track.Id == trackToMove.Id, cancellationToken))
                .DiscId.Should().Be(targetDiscId);
            var discLocation = await verifyContext.DiscFolderLocations.SingleAsync(cancellationToken);
            discLocation.DiscId.Should().Be(sourceDiscId);
            discLocation.Status.Should().Be(AudioLocationStatus.Known);
            (await verifyContext.AudioFileLocations.ToArrayAsync(cancellationToken))
                .Should().HaveCount(2)
                .And.OnlyContain(location => location.Status == AudioLocationStatus.Known);
        }
        finally
        {
            await DeleteDatabaseAsync(options, cancellationToken);
        }
    }

    [Fact]
    public async Task Disc_907_keeps_thirteen_physical_files_independent_of_seven_catalog_entries()
    {
        var options = CreateOptions($"Cadenza_AudioDisc907_{Guid.NewGuid():N}");
        var cancellationToken = TestContext.Current.CancellationToken;

        try
        {
            int discId;
            await using (var dbContext = new CadenzaDbContext(options))
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);
                var disc = CreateDisc(907, "Canti Seriosi Nina Jeppesen, horn Marie Ziener, organ", 7);
                var composers = new[] { "Nielsen", "Litaize", "Strauss", "Krol", "Høeberg", "Poulenc", "Badings" };
                foreach (var (track, index) in disc.Tracks.OrderBy(track => track.TrackIndex).Select((track, index) => (track, index)))
                {
                    track.Composer = composers[index];
                    track.Title = index == 3 ? "Missa Muta: Five miniatures" : $"Work {index + 1}";
                }

                dbContext.Discs.Add(disc);
                await dbContext.SaveChangesAsync(cancellationToken);
                discId = disc.Id;
            }

            var repository = new AudioFileLocationRepository(new TestDbContextFactory(options));
            await repository.ReconcileScanAsync(
                new AudioLocationScanRequest("NeoclassicalMusic", AudioLocationScanScope.Root, []),
                CreateScan("NeoclassicalMusic", "0907 Canti Seriosi", 907, 13),
                cancellationToken);

            var snapshot = await repository.LoadSnapshotAsync(cancellationToken);
            snapshot.CatalogTracks.Where(track => track.DiscId == discId).Should().HaveCount(7);
            snapshot.AudioFileLocations.Should().HaveCount(13);
            snapshot.AudioFileLocations.Select(location => location.PhysicalTrackIndex)
                .Should().BeEquivalentTo(Enumerable.Range(1, 13).Select(index => (int?)index));
            snapshot.AudioFileLocations.Where(location => location.PhysicalTrackIndex is >= 6 and <= 10)
                .Should().HaveCount(5)
                .And.OnlyContain(location => location.RelativeFilePath.Contains("Missa Muta", StringComparison.Ordinal));
            snapshot.AudioFileLocations.Should().OnlyContain(location =>
                location.DiscLocation.CatalogDiscId == discId
                && location.Status == AudioLocationStatus.Known);

            await using var verifyContext = new CadenzaDbContext(options);
            verifyContext.Model.FindEntityType(typeof(AudioFileLocationEntity))!
                .FindProperty("TrackId").Should().BeNull("physical files are never linked to catalog tracks");
        }
        finally
        {
            await DeleteDatabaseAsync(options, cancellationToken);
        }
    }

    [Fact]
    public async Task Multiple_disc_occurrences_remain_known_instead_of_becoming_conflicts()
    {
        var options = CreateOptions($"Cadenza_AudioMultiple_{Guid.NewGuid():N}");
        var cancellationToken = TestContext.Current.CancellationToken;

        try
        {
            var seeded = await SeedCatalogAsync(options, 106, 1, cancellationToken);
            var repository = new AudioFileLocationRepository(new TestDbContextFactory(options));
            await repository.ReconcileScanAsync(
                new AudioLocationScanRequest("NeoclassicalCdRip", AudioLocationScanScope.Root, []),
                CreateScan("NeoclassicalCdRip", "0106 Dvorak", 106, 1),
                cancellationToken);
            await repository.ReconcileScanAsync(
                new AudioLocationScanRequest("NeoclassicalMusic", AudioLocationScanScope.Root, []),
                CreateScan("NeoclassicalMusic", "Dvorak #0106", 106, 1),
                cancellationToken);

            var snapshot = await repository.LoadSnapshotAsync(cancellationToken);
            snapshot.DiscLocations.Should().HaveCount(2)
                .And.OnlyContain(location =>
                    location.CatalogDiscId == seeded.DiscId
                    && location.Status == AudioLocationStatus.Known);
            snapshot.AudioFileLocations.Should().HaveCount(2)
                .And.OnlyContain(location => location.Status == AudioLocationStatus.Known);
        }
        finally
        {
            await DeleteDatabaseAsync(options, cancellationToken);
        }
    }

    [Fact]
    public async Task Snapshot_excludes_disabled_roots_and_observations_without_deleting_them()
    {
        var options = CreateOptions($"Cadenza_AudioDisabledRoot_{Guid.NewGuid():N}");
        var cancellationToken = TestContext.Current.CancellationToken;

        try
        {
            var seeded = await SeedCatalogAsync(options, 106, 1, cancellationToken);
            var repository = new AudioFileLocationRepository(new TestDbContextFactory(options));
            await repository.ReconcileScanAsync(
                new AudioLocationScanRequest("NeoclassicalCdRip", AudioLocationScanScope.Root, []),
                CreateScan("NeoclassicalCdRip", "0106 Dvorak", 106, 1),
                cancellationToken);
            await repository.ReconcileScanAsync(
                new AudioLocationScanRequest("NeoclassicalMusic", AudioLocationScanScope.Root, []),
                CreateScan("NeoclassicalMusic", "Dvorak #0106", 106, 1),
                cancellationToken);

            await using (var arrangeContext = new CadenzaDbContext(options))
            {
                var disabledRoot = await arrangeContext.AudioStorageRoots
                    .SingleAsync(root => root.Key == "NeoclassicalCdRip", cancellationToken);
                disabledRoot.IsEnabled = false;
                await arrangeContext.SaveChangesAsync(cancellationToken);
            }

            var snapshot = await repository.LoadSnapshotAsync(cancellationToken);

            snapshot.CatalogTracks.Should().ContainSingle(track => track.DiscId == seeded.DiscId);
            snapshot.Roots.Should().NotContain(root => root.Key == "NeoclassicalCdRip");
            snapshot.DiscLocations.Should().ContainSingle(location =>
                location.RootKey == "NeoclassicalMusic");
            snapshot.AudioFileLocations.Should().ContainSingle(location =>
                location.DiscLocation.RootKey == "NeoclassicalMusic");

            await using var verification = new CadenzaDbContext(options);
            (await verification.DiscFolderLocations.CountAsync(cancellationToken)).Should().Be(2);
            (await verification.AudioFileLocations.CountAsync(cancellationToken)).Should().Be(2);
        }
        finally
        {
            await DeleteDatabaseAsync(options, cancellationToken);
        }
    }

    [Fact]
    public async Task Remap_retires_location_and_scan_evidence_until_the_new_binding_is_scanned()
    {
        var options = CreateOptions($"Cadenza_Remap_{Guid.NewGuid():N}");
        var cancellationToken = TestContext.Current.CancellationToken;
        try
        {
            var seeded = await SeedCatalogAndLocationAsync(options, cancellationToken);
            const string rootKey = "NeoclassicalMusic";
            var databaseFactory = new TestDbContextFactory(options);
            var repository = new AudioFileLocationRepository(databaseFactory);
            var before = await repository.LoadSnapshotAsync(cancellationToken);
            var original = before.Roots.Single(root => root.Key == rootKey);
            original.LastSuccessfulScanUtc.Should().NotBeNull();
            var newPath = Path.Combine(Path.GetTempPath(), "CadenzaRemap-" + Guid.NewGuid().ToString("N"));

            var synchronizer = new AudioStorageRootSynchronizer(databaseFactory);
            await synchronizer.SynchronizeAsync([original with { RootPath = newPath }], cancellationToken);

            var remapped = await repository.LoadSnapshotAsync(cancellationToken);
            var reboundRoot = remapped.Roots.Should().ContainSingle().Which;
            reboundRoot.RootPath.Should().Be(newPath);
            reboundRoot.LastSuccessfulScanUtc.Should().BeNull();
            reboundRoot.LastFailedScanUtc.Should().BeNull();
            remapped.DiscLocations.Should().ContainSingle(location =>
                location.Status == AudioLocationStatus.Stale && location.LastVerifiedUtc == null);
            remapped.AudioFileLocations.Should().ContainSingle(file =>
                file.Status == AudioLocationStatus.Stale && file.LastVerifiedUtc == null);

            await repository.ReconcileScanAsync(
                new AudioLocationScanRequest(rootKey, AudioLocationScanScope.Root, []),
                CreateScan(rootKey, "Dvorak #0106", 106, 1), newPath, cancellationToken);
            var verified = await repository.LoadSnapshotAsync(cancellationToken);
            verified.DiscLocations.Should().ContainSingle(location =>
                location.Status == AudioLocationStatus.Known && location.CatalogDiscId == seeded.DiscId);
            verified.AudioFileLocations.Should().ContainSingle(file => file.Status == AudioLocationStatus.Known);
            verified.CatalogTracks.Should().BeEquivalentTo(before.CatalogTracks);
        }
        finally
        {
            await DeleteDatabaseAsync(options, cancellationToken);
        }
    }

    [Fact]
    public async Task Observation_from_a_previous_root_binding_cannot_update_the_index()
    {
        var options = CreateOptions($"Cadenza_StaleBinding_{Guid.NewGuid():N}");
        var cancellationToken = TestContext.Current.CancellationToken;
        try
        {
            await SeedCatalogAndLocationAsync(options, cancellationToken);
            const string rootKey = "NeoclassicalMusic";
            var repository = new AudioFileLocationRepository(new TestDbContextFactory(options));
            var before = await repository.LoadSnapshotAsync(cancellationToken);
            var previousPath = before.Roots.Single(root => root.Key == rootKey).RootPath;
            await using (var context = new CadenzaDbContext(options))
            {
                var configuredRoot = await context.AudioStorageRoots.SingleAsync(
                    root => root.Key == rootKey, cancellationToken);
                configuredRoot.RootPath = Path.Combine(Path.GetTempPath(), "CadenzaRemapped-" + Guid.NewGuid().ToString("N"));
                await context.SaveChangesAsync(cancellationToken);
            }

            var attempt = () => repository.ReconcileScanAsync(
                new AudioLocationScanRequest(rootKey, AudioLocationScanScope.Root, []),
                CreateSuccessfulEmptyScan(rootKey),
                previousPath,
                cancellationToken);
            await attempt.Should().ThrowAsync<InvalidOperationException>().WithMessage("*changed during the scan*");

            var after = await repository.LoadSnapshotAsync(cancellationToken);
            after.DiscLocations.Should().BeEquivalentTo(before.DiscLocations);
            after.AudioFileLocations.Should().BeEquivalentTo(before.AudioFileLocations);
        }
        finally
        {
            await DeleteDatabaseAsync(options, cancellationToken);
        }
    }

    [Fact]
    public async Task Failed_root_scan_preserves_last_known_disc_inventory()
    {
        var options = CreateOptions($"Cadenza_AudioUnavailable_{Guid.NewGuid():N}");
        var cancellationToken = TestContext.Current.CancellationToken;

        try
        {
            await SeedCatalogAsync(options, 106, 1, cancellationToken);
            var repository = new AudioFileLocationRepository(new TestDbContextFactory(options));
            var request = new AudioLocationScanRequest("NeoclassicalMusic", AudioLocationScanScope.Root, []);
            await repository.ReconcileScanAsync(
                request,
                CreateScan("NeoclassicalMusic", "Dvorak #0106", 106, 2),
                cancellationToken);
            var failedAt = DateTime.UtcNow;
            await repository.ReconcileScanAsync(
                request,
                new AudioLocationScanResult(
                    "NeoclassicalMusic", failedAt, failedAt, false, [], [],
                    [new AudioLocationScanIssue(
                        "unavailable-root", @"F:\MUSIC\NEOCLASSICAL",
                        AudioLocationStatus.UnavailableRoot, "unavailable")]),
                cancellationToken);

            var snapshot = await repository.LoadSnapshotAsync(cancellationToken);
            snapshot.DiscLocations.Should().ContainSingle(location => location.Status == AudioLocationStatus.Known);
            snapshot.AudioFileLocations.Should().HaveCount(2)
                .And.OnlyContain(location => location.Status == AudioLocationStatus.Known);
            snapshot.Roots.Single(root => root.Key == "NeoclassicalMusic")
                .LastFailedScanUtc.Should().Be(failedAt);
        }
        finally
        {
            await DeleteDatabaseAsync(options, cancellationToken);
        }
    }

    [Fact]
    public async Task Successful_scan_forgets_a_fully_relocated_missing_occurrence()
    {
        var options = CreateOptions($"Cadenza_AudioRelocated_{Guid.NewGuid():N}");
        var cancellationToken = TestContext.Current.CancellationToken;

        try
        {
            var seeded = await SeedCatalogAsync(options, 106, 1, cancellationToken);
            var repository = new AudioFileLocationRepository(new TestDbContextFactory(options));
            var incomingRequest = new AudioLocationScanRequest(
                "NeoclassicalCdRip",
                AudioLocationScanScope.Root,
                []);
            await repository.ReconcileScanAsync(
                incomingRequest,
                CreateScan(
                    "NeoclassicalCdRip",
                    "0106 Dvorak",
                    106,
                    "01 - Quartet.flac",
                    "02 - Finale.flac"),
                cancellationToken);
            await repository.ReconcileScanAsync(
                incomingRequest,
                CreateSuccessfulEmptyScan("NeoclassicalCdRip"),
                cancellationToken);
            await repository.ReconcileScanAsync(
                new AudioLocationScanRequest("NeoclassicalMusic", AudioLocationScanScope.Root, []),
                CreateScan(
                    "NeoclassicalMusic",
                    "Dvorak #0106",
                    106,
                    "01 - QUARTET.FLAC",
                    "02 - Finale.flac"),
                cancellationToken);

            var snapshot = await repository.LoadSnapshotAsync(cancellationToken);
            snapshot.DiscLocations.Should().ContainSingle()
                .Which.Should().Match<AudioDiscLocationObservation>(location =>
                    location.CatalogDiscId == seeded.DiscId
                    && location.RootKey == "NeoclassicalMusic"
                    && location.Status == AudioLocationStatus.Known);
            snapshot.AudioFileLocations.Should().HaveCount(2)
                .And.OnlyContain(location =>
                    location.DiscLocation.RootKey == "NeoclassicalMusic"
                    && location.Status == AudioLocationStatus.Known);
        }
        finally
        {
            await DeleteDatabaseAsync(options, cancellationToken);
        }
    }

    [Fact]
    public async Task Successful_scan_keeps_only_nonmatching_files_in_a_partially_relocated_missing_occurrence()
    {
        var options = CreateOptions($"Cadenza_AudioPartlyRelocated_{Guid.NewGuid():N}");
        var cancellationToken = TestContext.Current.CancellationToken;

        try
        {
            await SeedCatalogAsync(options, 106, 1, cancellationToken);
            var repository = new AudioFileLocationRepository(new TestDbContextFactory(options));
            var incomingRequest = new AudioLocationScanRequest(
                "NeoclassicalCdRip",
                AudioLocationScanScope.Root,
                []);
            await repository.ReconcileScanAsync(
                incomingRequest,
                CreateScan(
                    "NeoclassicalCdRip",
                    "0106 Dvorak",
                    106,
                    "01 - Quartet.flac",
                    "02 - Old finale.flac"),
                cancellationToken);
            await repository.ReconcileScanAsync(
                new AudioLocationScanRequest("NeoclassicalMusic", AudioLocationScanScope.Root, []),
                CreateScan(
                    "NeoclassicalMusic",
                    "Dvorak #0106",
                    106,
                    "01 - QUARTET.FLAC",
                    "03 - New finale.flac"),
                cancellationToken);
            await repository.ReconcileScanAsync(
                incomingRequest,
                CreateSuccessfulEmptyScan("NeoclassicalCdRip"),
                cancellationToken);

            var snapshot = await repository.LoadSnapshotAsync(cancellationToken);
            var incoming = snapshot.DiscLocations.Single(location =>
                location.RootKey == "NeoclassicalCdRip");
            incoming.Status.Should().Be(AudioLocationStatus.Missing);
            snapshot.AudioFileLocations
                .Where(location =>
                    location.DiscLocation.RootKey == incoming.RootKey
                    && location.DiscLocation.RelativeFolderPath == incoming.RelativeFolderPath)
                .Should().ContainSingle()
                .Which.Should().Match<AudioFileLocationObservation>(location =>
                    location.RelativeFilePath == "02 - Old finale.flac"
                    && location.Status == AudioLocationStatus.Missing);
            snapshot.AudioFileLocations.Should().NotContain(location =>
                location.DiscLocation.RootKey == "NeoclassicalCdRip"
                && location.RelativeFilePath == "01 - Quartet.flac");
        }
        finally
        {
            await DeleteDatabaseAsync(options, cancellationToken);
        }
    }

    [Fact]
    public async Task A_rescan_matches_a_renamed_disc_when_its_old_folder_and_files_were_last_seen_on_different_dates()
    {
        var options = CreateOptions($"Cadenza_NumberedMoveHistory_{Guid.NewGuid():N}");
        var token = TestContext.Current.CancellationToken;

        try
        {
            await SeedCatalogAsync(options, 1810, 1, token);
            var repository = new AudioFileLocationRepository(new TestDbContextFactory(options));
            var source = new AudioLocationScanRequest("ClassicalCdRip", AudioLocationScanScope.Root, []);
            var destination = new AudioLocationScanRequest("ClassicalMusic", AudioLocationScanScope.Root, []);
            const string relativeFolder = @"Haydn, Mozart\1810 London Symphony";
            var oldInventory = CreateScan(source.RootKey, relativeFolder, 1810, 12, "Original title");
            var earlierFileScan = oldInventory.StartedAtUtc.AddDays(-11);
            await repository.ReconcileScanAsync(source, oldInventory with
            {
                AudioFileLocations = oldInventory.AudioFileLocations.Select(file => file with
                {
                    LastSeenUtc = earlierFileScan,
                    LastVerifiedUtc = earlierFileScan
                }).ToArray()
            }, token);
            await repository.ReconcileScanAsync(source, CreateSuccessfulEmptyScan(source.RootKey), token);

            await repository.ReconcileScanAsync(destination,
                CreateScan(destination.RootKey, relativeFolder, 1810, 12, "Renamed title"), token);

            var snapshot = await repository.LoadSnapshotAsync(token);
            snapshot.DiscLocations.Should().ContainSingle().Which.RootKey.Should().Be(destination.RootKey);
            snapshot.AudioFileLocations.Should().HaveCount(12).And.OnlyContain(file =>
                file.Status == AudioLocationStatus.Known && file.RelativeFilePath.Contains("Renamed title"));
        }
        finally
        {
            await DeleteDatabaseAsync(options, token);
        }
    }

    [Theory]
    [InlineData(AudioLocationScanScope.Root, false)]
    [InlineData(AudioLocationScanScope.Selected, false)]
    [InlineData(AudioLocationScanScope.Root, true)]
    public async Task Reorganized_files_are_retired_only_when_the_missing_inventory_matches_within_the_same_folder(
        AudioLocationScanScope scope,
        bool includeAmbiguousDestination)
    {
        var options = CreateOptions($"Cadenza_ReorganizedFiles_{Guid.NewGuid():N}");
        var token = TestContext.Current.CancellationToken;

        try
        {
            var seeded = await SeedCatalogAsync(options, 19, 1, token);
            var repository = new AudioFileLocationRepository(new TestDbContextFactory(options));
            const string rootKey = "ClassicalMusic";
            const string folder = "0019 Bruch";
            string[] oldFiles =
            [
                @"disk 1\01 - Bruch - Violin Concerto No.1 in Gm Op.26 - 1. Allegro moderato; Masur w. Accardo & Orchestra.flac",
                @"disk 1\07 - Bruch - Serenade Op.75 - 1. Andante con moto; Masur w. Accardo.flac",
                @"disk 2\01 - Bruch - Serenade Op.75-4. Allegro energico; Masur w. Accardo.flac",
                @"disk 2\05 - Bruch - Scottish Fantasy for Vn & Orch Op.46 - Einleitung, Grave; Masur w. Accardo.flac"
            ];
            var currentFiles = new List<string>
            {
                @"Violin Concerto\01 - Bruch - Violin Concerto No.1 in G minor Op.26 - 1. Allegro moderato; Masur w. Accardo.flac",
                @"Serenade and Fantasy\01 - Bruch - Serenade Op.75 - 1. Andante con moto; Masur w. Accardo.flac",
                @"Serenade and Fantasy\04 - Bruch - Serenade Op.75 - 4. Allegro energico; Masur w. Accardo.flac",
                @"Serenade and Fantasy\05 - Bruch - Scottish Fantasy for Violin & Orchestra Op.46 - Einleitung, Grave; Masur w. Accardo.flac"
            };
            if (includeAmbiguousDestination)
            {
                currentFiles.Add(@"Other\10 - Bruch - Serenade Op.75 - 4. Allegro energico; Masur w. Accardo.flac");
            }

            await repository.ReconcileScanAsync(new AudioLocationScanRequest(rootKey, AudioLocationScanScope.Root, []),
                CreateScan(rootKey, folder, 19, oldFiles), token);
            var request = new AudioLocationScanRequest(rootKey, scope, [new AudioCatalogDiscIdentity(seeded.DiscId, 19)]);
            await repository.ReconcileScanAsync(request, CreateScan(rootKey, folder, 19, currentFiles.ToArray()), token);

            var snapshot = await repository.LoadSnapshotAsync(token);
            snapshot.DiscLocations.Should().ContainSingle().Which.Status.Should().Be(AudioLocationStatus.Known);
            snapshot.AudioFileLocations.Where(file => file.Status == AudioLocationStatus.Known)
                .Select(file => file.RelativeFilePath).Should().BeEquivalentTo(currentFiles);
            snapshot.AudioFileLocations.Where(file => file.Status == AudioLocationStatus.Missing)
                .Select(file => file.RelativeFilePath).Should().BeEquivalentTo(includeAmbiguousDestination ? oldFiles : []);
        }
        finally
        {
            await DeleteDatabaseAsync(options, token);
        }
    }

    [Fact]
    public async Task Matching_track_numbers_wait_until_a_missing_occurrence_root_is_available_again()
    {
        var options = CreateOptions($"Cadenza_NumberedMoveUnavailable_{Guid.NewGuid():N}");
        var token = TestContext.Current.CancellationToken;

        try
        {
            await SeedCatalogAsync(options, 106, 1, token);
            var repository = new AudioFileLocationRepository(new TestDbContextFactory(options));
            var source = new AudioLocationScanRequest("NeoclassicalCdRip", AudioLocationScanScope.Root, []);
            var destination = new AudioLocationScanRequest("NeoclassicalMusic", AudioLocationScanScope.Root, []);
            await repository.ReconcileScanAsync(source,
                CreateScan(source.RootKey, "0106 Dvorak", 106, "01 - Original.flac"), token);
            await repository.ReconcileScanAsync(source, CreateSuccessfulEmptyScan(source.RootKey), token);
            var failedAt = DateTime.UtcNow;
            await repository.ReconcileScanAsync(source,
                new AudioLocationScanResult(source.RootKey, failedAt, failedAt, false, [], [], []), token);
            await repository.ReconcileScanAsync(destination,
                CreateScan(destination.RootKey, "Dvorak #0106", 106, "01 - Renamed.flac"), token);

            var unavailable = await repository.LoadSnapshotAsync(token);
            unavailable.AudioFileLocations.Should().ContainSingle(file => file.DiscLocation.RootKey == source.RootKey)
                .Which.Status.Should().Be(AudioLocationStatus.Missing);

            await repository.ReconcileScanAsync(source, CreateSuccessfulEmptyScan(source.RootKey), token);
            var recovered = await repository.LoadSnapshotAsync(token);
            recovered.AudioFileLocations.Should().ContainSingle().Which.RelativeFilePath.Should().Be("01 - Renamed.flac");
        }
        finally
        {
            await DeleteDatabaseAsync(options, token);
        }
    }

    [Fact]
    public async Task Exact_filename_waits_for_verified_available_replacement_storage()
    {
        var options = CreateOptions($"Cadenza_ExactMoveUnavailable_{Guid.NewGuid():N}");
        var token = TestContext.Current.CancellationToken;
        try
        {
            await SeedCatalogAsync(options, 106, 1, token);
            var repository = new AudioFileLocationRepository(new TestDbContextFactory(options));
            var source = new AudioLocationScanRequest("NeoclassicalCdRip", AudioLocationScanScope.Root, []);
            var destination = new AudioLocationScanRequest("NeoclassicalMusic", AudioLocationScanScope.Root, []);
            const string commonName = "01 - Quartet.flac";
            await repository.ReconcileScanAsync(source,
                CreateScan(source.RootKey, "0106 Dvorak", 106, commonName, "02 - Remaining.flac"), token);
            var currentScan = CreateScan(destination.RootKey, "Dvorak #0106", 106, commonName);
            await repository.ReconcileScanAsync(destination, currentScan, token);

            await using var verification = new CadenzaDbContext(options);
            var mirror = await verification.AudioStorageRoots.SingleAsync(root => root.Key == destination.RootKey, token);
            var successfulScan = mirror.LastSuccessfulScanUtc;
            mirror.IsEnabled = false;
            await verification.SaveChangesAsync(token);
            await CheckMissingFilesAsync();

            mirror.IsEnabled = true;
            mirror.LastFailedScanUtc = successfulScan!.Value.AddSeconds(1);
            await verification.SaveChangesAsync(token);
            await CheckMissingFilesAsync();

            mirror.LastFailedScanUtc = null;
            mirror.LastSuccessfulScanUtc = null;
            await verification.SaveChangesAsync(token);
            await CheckMissingFilesAsync();

            await repository.ReconcileScanAsync(destination,
                CreateScan(destination.RootKey, "Dvorak #0106", 106, commonName), token);
            var recovered = await repository.LoadSnapshotAsync(token);
            recovered.AudioFileLocations.Should().ContainSingle(file => file.DiscLocation.RootKey == source.RootKey)
                .Which.RelativeFilePath.Should().Be("02 - Remaining.flac");
            recovered.AudioFileLocations.Should().ContainSingle(file => file.DiscLocation.RootKey == destination.RootKey)
                .Which.RelativeFilePath.Should().Be(commonName);

            async Task CheckMissingFilesAsync()
            {
                await repository.ReconcileScanAsync(source, CreateSuccessfulEmptyScan(source.RootKey), token);
                var snapshot = await repository.LoadSnapshotAsync(token);
                snapshot.AudioFileLocations.Where(file => file.DiscLocation.RootKey == source.RootKey)
                    .Should().HaveCount(2).And.OnlyContain(file => file.Status == AudioLocationStatus.Missing);
            }
        }
        finally
        {
            await DeleteDatabaseAsync(options, token);
        }
    }

    [Fact]
    public async Task Failed_scan_does_not_forget_a_possible_relocated_occurrence()
    {
        var options = CreateOptions($"Cadenza_AudioRelocationUnavailable_{Guid.NewGuid():N}");
        var cancellationToken = TestContext.Current.CancellationToken;

        try
        {
            await SeedCatalogAsync(options, 106, 1, cancellationToken);
            var repository = new AudioFileLocationRepository(new TestDbContextFactory(options));
            var incomingRequest = new AudioLocationScanRequest(
                "NeoclassicalCdRip",
                AudioLocationScanScope.Root,
                []);
            await repository.ReconcileScanAsync(
                incomingRequest,
                CreateScan(
                    "NeoclassicalCdRip",
                    "0106 Dvorak",
                    106,
                    "01 - Quartet.flac"),
                cancellationToken);
            await repository.ReconcileScanAsync(
                new AudioLocationScanRequest("NeoclassicalMusic", AudioLocationScanScope.Root, []),
                CreateScan(
                    "NeoclassicalMusic",
                    "Dvorak #0106",
                    106,
                    "01 - Quartet.flac"),
                cancellationToken);
            var failedAt = DateTime.UtcNow;
            await repository.ReconcileScanAsync(
                incomingRequest,
                new AudioLocationScanResult(
                    "NeoclassicalCdRip",
                    failedAt,
                    failedAt,
                    false,
                    [],
                    [],
                    [new AudioLocationScanIssue(
                        "unavailable-root",
                        @"F:\CD-RIP\NEOCLASSICAL",
                        AudioLocationStatus.UnavailableRoot,
                        "unavailable")]),
                cancellationToken);

            var snapshot = await repository.LoadSnapshotAsync(cancellationToken);
            snapshot.DiscLocations.Should().HaveCount(2)
                .And.OnlyContain(location => location.Status == AudioLocationStatus.Known);
            snapshot.AudioFileLocations.Should().HaveCount(2)
                .And.OnlyContain(location => location.Status == AudioLocationStatus.Known);
        }
        finally
        {
            await DeleteDatabaseAsync(options, cancellationToken);
        }
    }

    [Fact]
    public async Task Native_backup_round_trip_preserves_disc_owned_inventory_as_unverified_sql_data()
    {
        var options = CreateOptions($"Cadenza_AudioBackup_{Guid.NewGuid():N}");
        var cancellationToken = TestContext.Current.CancellationToken;
        var backupPath = Path.Combine(Path.GetTempPath(), $"Cadenza-{Guid.NewGuid():N}.cadenza.json");

        try
        {
            await SeedCatalogAsync(options, 106, 1, cancellationToken);
            var repository = new AudioFileLocationRepository(new TestDbContextFactory(options));
            await repository.ReconcileScanAsync(
                new AudioLocationScanRequest("NeoclassicalMusic", AudioLocationScanScope.Root, []),
                CreateScan("NeoclassicalMusic", "Dvorak #0106", 106, 3),
                cancellationToken);
            var service = new CadenzaBackupService(new TestDbContextFactory(options));

            await service.ExportAsync(backupPath, cancellationToken);

            await using (var stream = File.OpenRead(backupPath))
            {
                var document = await JsonSerializer.DeserializeAsync<CadenzaBackupDocument>(
                    stream,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true },
                    cancellationToken);
                document.Should().NotBeNull();
                document!.FormatVersion.Should().Be(CadenzaBackupService.CurrentFormatVersion);
                document.DiscFileLocations.Should().ContainSingle(location =>
                    location.CatalogDiscIndex == 106
                    && location.RelativeFolderPath == "Dvorak #0106");
                document.AudioFileLocations.Should().HaveCount(3);
            }

            await service.ReplaceFromBackupAsync(backupPath, cancellationToken);

            await using var verifyContext = new CadenzaDbContext(options);
            (await verifyContext.DiscFolderLocations.SingleAsync(cancellationToken))
                .Status.Should().Be(AudioLocationStatus.Unverified);
            (await verifyContext.AudioFileLocations.ToArrayAsync(cancellationToken))
                .Should().HaveCount(3)
                .And.OnlyContain(location => location.Status == AudioLocationStatus.Unverified);
        }
        finally
        {
            File.Delete(backupPath);
            await DeleteDatabaseAsync(options, cancellationToken);
        }
    }

    [Fact]
    public async Task Version_6_replacement_uses_root_keys_but_never_imports_foreign_physical_paths()
    {
        var options = CreateOptions($"Cadenza_AudioForeignRoots_{Guid.NewGuid():N}");
        var cancellationToken = TestContext.Current.CancellationToken;
        var backupPath = Path.Combine(Path.GetTempPath(), $"Cadenza-{Guid.NewGuid():N}.cadenza.json");

        try
        {
            await SeedCatalogAndLocationAsync(options, cancellationToken);
            var service = new CadenzaBackupService(new TestDbContextFactory(options));
            await service.ExportAsync(backupPath, cancellationToken);

            CadenzaBackupDocument document;
            await using (var input = File.OpenRead(backupPath))
            {
                document = (await JsonSerializer.DeserializeAsync<CadenzaBackupDocument>(
                    input,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true },
                    cancellationToken))!;
            }

            var localPaths = document.AudioStorageRoots!
                .ToDictionary(root => root.Key, root => root.RootPath, StringComparer.OrdinalIgnoreCase);
            var foreignDocument = document with
            {
                AudioStorageRoots = document.AudioStorageRoots!
                    .Select((root, index) => root with
                    {
                        RootPath = $@"X:\ForeignWorkstation\Root{index:D2}"
                    })
                    .ToArray()
            };
            await using (var output = File.Create(backupPath))
            {
                await JsonSerializer.SerializeAsync(output, foreignDocument, cancellationToken: cancellationToken);
            }

            await service.ReplaceFromBackupAsync(backupPath, cancellationToken);

            await using var verification = new CadenzaDbContext(options);
            var persistedRoots = await verification.AudioStorageRoots.ToArrayAsync(cancellationToken);
            persistedRoots.Should().OnlyContain(root => localPaths[root.Key] == root.RootPath);
            persistedRoots.Should().NotContain(root => root.RootPath.StartsWith(@"X:\ForeignWorkstation"));
        }
        finally
        {
            File.Delete(backupPath);
            await DeleteDatabaseAsync(options, cancellationToken);
        }
    }

    [Fact]
    public async Task Version_5_replacement_treats_missing_inventory_as_empty_and_keeps_prior_evidence_stale()
    {
        var options = CreateOptions($"Cadenza_AudioLegacy_{Guid.NewGuid():N}");
        var cancellationToken = TestContext.Current.CancellationToken;
        var backupPath = Path.Combine(Path.GetTempPath(), $"Cadenza-{Guid.NewGuid():N}.cadenza.json");

        try
        {
            await SeedCatalogAndLocationAsync(options, cancellationToken);
            var document = new CadenzaBackupDocument(
                5,
                DateTime.UtcNow,
                "Cadenza",
                "1.4.0",
                107,
                [new CadenzaBackupDisc(
                    106,
                    "Replacement Dvorak",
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
                    [CreateBackupTrack(1, "Quartet", DateTime.UtcNow)])]);
            await using (var stream = File.Create(backupPath))
            {
                await JsonSerializer.SerializeAsync(stream, document, cancellationToken: cancellationToken);
            }

            await new CadenzaBackupService(new TestDbContextFactory(options))
                .ReplaceFromBackupAsync(backupPath, cancellationToken);

            await using var verifyContext = new CadenzaDbContext(options);
            (await verifyContext.Discs.SingleAsync(cancellationToken)).Title.Should().Be("Replacement Dvorak");
            var location = await verifyContext.DiscFolderLocations.SingleAsync(cancellationToken);
            location.DiscId.Should().NotBeNull();
            location.Status.Should().Be(AudioLocationStatus.Stale);
            (await verifyContext.AudioFileLocations.SingleAsync(cancellationToken))
                .Status.Should().Be(AudioLocationStatus.Stale);
        }
        finally
        {
            File.Delete(backupPath);
            await DeleteDatabaseAsync(options, cancellationToken);
        }
    }

    [Fact]
    public async Task Incremental_import_updates_the_complete_inventory_once_for_an_affected_disc()
    {
        var options = CreateOptions($"Cadenza_AudioIncremental_{Guid.NewGuid():N}");
        var cancellationToken = TestContext.Current.CancellationToken;
        var backupPath = Path.Combine(Path.GetTempPath(), $"Cadenza-{Guid.NewGuid():N}.cadenza.json");

        try
        {
            Disc disc;
            Disc controlDisc;
            await using (var dbContext = new CadenzaDbContext(options))
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);
                disc = CreateDisc(106, "Dvorak", 2);
                controlDisc = CreateDisc(107, "Unaffected control", 1);
                dbContext.Discs.AddRange(disc, controlDisc);
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            var repository = new AudioFileLocationRepository(new TestDbContextFactory(options));
            await repository.ReconcileScanAsync(
                new AudioLocationScanRequest("NeoclassicalMusic", AudioLocationScanScope.Root, []),
                CreateScan("NeoclassicalMusic", "Dvorak #0106", 106, 2, "Old"),
                cancellationToken);
            await repository.ReconcileScanAsync(
                new AudioLocationScanRequest("NeoclassicalCdRip", AudioLocationScanScope.Root, []),
                CreateScan("NeoclassicalCdRip", "0107 Unaffected control", 107, 1, "Control"),
                cancellationToken);

            var tracks = disc.Tracks.OrderBy(track => track.TrackIndex).ToArray();
            var now = DateTime.UtcNow;
            var document = new CadenzaBackupDocument(
                6,
                now,
                "Cadenza",
                "2.0.0",
                107,
                [new CadenzaBackupDisc(
                    106, disc.Title, disc.Label, null, nameof(DiscMedia.CD),
                    null, null, null, null, null, nameof(DiscQuality.Good), string.Empty,
                    disc.LastModified,
                    [
                        CreateBackupTrack(1, "Updated catalog work", tracks[0].LastModified.AddMinutes(1)),
                        CreateBackupTrack(2, "Older catalog work", tracks[1].LastModified.AddMinutes(-1))
                    ])],
                [new CadenzaBackupStorageRoot(
                    "NeoclassicalMusic", "MUSIC", @"F:\MUSIC\NEOCLASSICAL",
                    nameof(AudioStorageRootRole.Curated), 0, true)],
                [new CadenzaBackupDiscLocation(
                    106, 106, "NeoclassicalMusic", "Dvorak #0106", null,
                    nameof(AudioFolderNamingFormat.TrailingHash), nameof(AudioLocationStatus.Known), now, now)],
                Enumerable.Range(1, 5).Select(index => new CadenzaBackupAudioFileLocation(
                    index,
                    "NeoclassicalMusic",
                    "Dvorak #0106",
                    $"{index:00} - Imported physical track.flac",
                    nameof(AudioLocationStatus.Known),
                    now,
                    now)).ToArray());
            await using (var stream = File.Create(backupPath))
            {
                await JsonSerializer.SerializeAsync(stream, document, cancellationToken: cancellationToken);
            }

            var service = new CadenzaBackupService(new TestDbContextFactory(options));
            var preview = await service.PrepareIncrementalImportAsync(backupPath, Guid.NewGuid(), cancellationToken);
            var match = preview.Changes.Single(change => change.LegacyMatch is not null).LegacyMatch!;
            var approval = (await service.ReviewLegacyImportMatchesAsync(
                preview, [match], Guid.NewGuid(), cancellationToken))!;
            var outcome = await service.ApplyIncrementalImportAsync(approval, cancellationToken);
            outcome.Status.Should().Be(CadenzaIncrementalImportStatus.Committed);
            var result = outcome.Result!;

            result.UpdatedTrackCount.Should().Be(1);
            result.SkippedTrackCount.Should().Be(1);
            await using var verifyContext = new CadenzaDbContext(options);
            var files = await verifyContext.AudioFileLocations.ToArrayAsync(cancellationToken);
            files.Should().Contain(location =>
                location.RelativeFilePath == "01 - Old physical track.flac"
                && location.Status == AudioLocationStatus.Stale);
            files.Count(location => location.Status == AudioLocationStatus.Unverified).Should().Be(5);
            files.Where(location => location.Status == AudioLocationStatus.Unverified)
                .Select(location => location.PhysicalTrackIndex)
                .Should().BeEquivalentTo(Enumerable.Range(1, 5).Select(index => (int?)index));
            files.Should().ContainSingle(location =>
                location.RelativeFilePath == "01 - Control physical track.flac"
                && location.Status == AudioLocationStatus.Known);
            (await verifyContext.Discs.SingleAsync(candidate => candidate.Id == controlDisc.Id, cancellationToken))
                .Title.Should().Be("Unaffected control");
        }
        finally
        {
            File.Delete(backupPath);
            await DeleteDatabaseAsync(options, cancellationToken);
        }
    }

    private static AudioLocationScanResult CreateScan(
        string rootKey,
        string relativeFolderPath,
        int discIndex,
        int physicalFileCount,
        string fileLabel = "Missa Muta")
    {
        var now = DateTime.UtcNow;
        var disc = new AudioDiscLocationObservation(
            rootKey,
            relativeFolderPath,
            discIndex,
            null,
            relativeFolderPath.StartsWith('0')
                ? AudioFolderNamingFormat.Leading
                : AudioFolderNamingFormat.TrailingHash,
            AudioLocationStatus.Known,
            null,
            now,
            now);
        var files = Enumerable.Range(1, physicalFileCount)
            .Select(index => new AudioFileLocationObservation(
                disc,
                $"{index:00} - {fileLabel} physical track.flac",
                index,
                AudioLocationStatus.Known,
                now,
                now))
            .ToArray();
        return new AudioLocationScanResult(rootKey, now, now, true, [disc], files, []);
    }

    private static AudioLocationScanResult CreateScan(
        string rootKey,
        string relativeFolderPath,
        int discIndex,
        params string[] relativeFilePaths)
    {
        var now = DateTime.UtcNow;
        var disc = new AudioDiscLocationObservation(
            rootKey,
            relativeFolderPath,
            discIndex,
            null,
            relativeFolderPath.StartsWith('0')
                ? AudioFolderNamingFormat.Leading
                : AudioFolderNamingFormat.TrailingHash,
            AudioLocationStatus.Known,
            null,
            now,
            now);
        var trackParser = new AudioTrackFileNameParser();
        var files = relativeFilePaths
            .Select(relativeFilePath => new AudioFileLocationObservation(
                disc,
                relativeFilePath,
                trackParser.TryParseTrackIndex(Path.GetFileName(relativeFilePath), out var trackNumber) ? trackNumber : null,
                AudioLocationStatus.Known,
                now,
                now))
            .ToArray();
        return new AudioLocationScanResult(rootKey, now, now, true, [disc], files, []);
    }

    private static AudioLocationScanResult CreateSuccessfulEmptyScan(string rootKey)
    {
        var now = DateTime.UtcNow;
        return new AudioLocationScanResult(rootKey, now, now, true, [], [], []);
    }

    private static async Task<SeededCatalog> SeedCatalogAndLocationAsync(
        DbContextOptions<CadenzaDbContext> options,
        CancellationToken cancellationToken)
    {
        var seeded = await SeedCatalogAsync(options, 106, 1, cancellationToken);
        await new AudioFileLocationRepository(new TestDbContextFactory(options)).ReconcileScanAsync(
            new AudioLocationScanRequest("NeoclassicalMusic", AudioLocationScanScope.Root, []),
            CreateScan("NeoclassicalMusic", "Dvorak #0106", 106, 1),
            cancellationToken);
        return seeded;
    }

    private static async Task<SeededCatalog> SeedCatalogAsync(
        DbContextOptions<CadenzaDbContext> options,
        int discIndex,
        int catalogTrackCount,
        CancellationToken cancellationToken)
    {
        await using var dbContext = new CadenzaDbContext(options);
        await dbContext.Database.EnsureCreatedAsync(cancellationToken);
        var disc = CreateDisc(discIndex, "Dvorak", catalogTrackCount);
        dbContext.Discs.Add(disc);
        await dbContext.SaveChangesAsync(cancellationToken);
        return new SeededCatalog(disc.Id, disc.Tracks.Select(track => track.Id).ToArray());
    }

    private static CadenzaBackupTrack CreateBackupTrack(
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

    private static Disc CreateDisc(int discIndex, string title, int catalogTrackCount)
    {
        var disc = new Disc
        {
            DiscIndex = discIndex,
            Title = title,
            Label = "Label",
            Quality = DiscQuality.Good
        };
        foreach (var index in Enumerable.Range(1, catalogTrackCount))
        {
            disc.Tracks.Add(new Track
            {
                TrackIndex = index,
                Genre = TrackGenre.Neoclassical,
                Composer = "Dvorak",
                Title = $"Catalog work {index}"
            });
        }

        return disc;
    }

    private static DiscFolderLocationEntity IndexFolder(
        Disc disc,
        AudioStorageRootEntity root,
        string? filePath = null,
        AudioLocationStatus status = AudioLocationStatus.Known)
    {
        var folder = new DiscFolderLocationEntity
        {
            Disc = disc,
            AudioStorageRoot = root,
            ObservedDiscIndex = disc.DiscIndex,
            RelativeFolderPath = $"{disc.DiscIndex} {disc.Title}",
            RelativeFolderPathKey = disc.DiscIndex.ToString("D64"),
            NamingFormat = AudioFolderNamingFormat.Leading,
            Status = status
        };
        if (filePath is not null)
        {
            folder.AudioFiles.Add(new AudioFileLocationEntity
            {
                RelativeFilePath = filePath,
                RelativeFilePathKey = new string('0', 64),
                PhysicalTrackIndex = 1,
                Status = AudioLocationStatus.Known
            });
        }

        return folder;
    }

    private static DbContextOptions<CadenzaDbContext> CreateOptions(string databaseName) =>
        new DbContextOptionsBuilder<CadenzaDbContext>()
            .UseSqlServer(
                $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False")
            .Options;

    private static async Task DeleteDatabaseAsync(
        DbContextOptions<CadenzaDbContext> options,
        CancellationToken cancellationToken)
    {
        await using var dbContext = new CadenzaDbContext(options);
        await dbContext.Database.EnsureDeletedAsync(cancellationToken);
    }

    // Carries the saved disc and tracks used to relate catalog edits to fixture inventory.
    private sealed record SeededCatalog(int DiscId, IReadOnlyCollection<int> TrackIds);

    // Opens independent EF contexts against the disposable catalog for repository assertions.
    private sealed class TestDbContextFactory : IDbContextFactory<CadenzaDbContext>
    {
        private readonly DbContextOptions<CadenzaDbContext> options;

        public TestDbContextFactory(DbContextOptions<CadenzaDbContext> options)
        {
            this.options = options;
        }

        public CadenzaDbContext CreateDbContext() => new(options);

        public ValueTask<CadenzaDbContext> CreateDbContextAsync(
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(CreateDbContext());
    }

}
