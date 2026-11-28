using System.IO;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;
using Cadenza.Infrastructure.Backup;
using Cadenza.Infrastructure.Filesystem;
using Cadenza.Infrastructure.Persistence;
using Cadenza.Presentation.ViewModels;

namespace Cadenza.Tests;

// Verifies portable identities and legacy review decisions across independent native backup restores.
public sealed class PortableCatalogBackupTests
{
    private const string RootKey = "NeoclassicalMusic";
    private static readonly DateTime OriginalDate = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Version_eight_presentation_restores_with_the_catalog_and_legacy_or_invalid_preferences_remain_recoverable()
    {
        var token = TestContext.Current.CancellationToken;
        await using var source = await BackupCatalog.CreateAsync(token);
        await using var target = await BackupCatalog.CreateAsync(token);
        await source.AddDiscsAsync([20], token);
        var sourceGenres = new GenreStore(source.Factory);
        var before = await sourceGenres.ReadCatalogAsync(token);
        var labels = new AudioTierLabels("Primary", "Intake", "Archive");
        var layout = before.NavigationLayout.Reverse().Prepend(GenreNavigationEntry.ForSpacer(Guid.NewGuid(), "◇")).ToArray();
        await sourceGenres.SetTierLabelsAsync(before.TierLabels, labels, token);
        await sourceGenres.SetNavigationAsync(before.NavigationLayout, layout, token);
        await source.Service.ExportAsync(source.BackupPath, token);
        var document = await ReadAsync(source.BackupPath, token);
        document.FormatVersion.Should().Be(8);
        document.GenrePresentation.Should().NotBeNull();

        var preview = await target.Service.PrepareReplacementAsync(source.BackupPath, token);
        preview.GenreChanges.Should().Contain(text => text.Contains("tier names and navigation order"));
        var targetGenres = new GenreStore(target.Factory);
        var temporaryNames = AudioTierLabels.Default with { Secondary = "Local archive" };
        await targetGenres.SetTierLabelsAsync(AudioTierLabels.Default, temporaryNames, token);
        var applyStale = () => target.Service.ApplyReplacementAsync(preview, token);
        await applyStale.Should().ThrowAsync<CadenzaReplacementExpiredException>().WithMessage("*tier names or navigation*");

        var restored = await target.Service.ReplaceFromBackupAsync(source.BackupPath, token);
        restored.DiscCount.Should().Be(1);
        var saved = await targetGenres.ReadCatalogAsync(token);
        saved.TierLabels.Should().Be(labels);
        saved.CustomLayout.Should().Equal(layout);

        foreach (var format in new[] { 7, 8 })
        {
            var legacy = document with { FormatVersion = format, GenrePresentation = null };
            await File.WriteAllTextAsync(source.BackupPath, JsonSerializer.Serialize(legacy), token);
            (await target.Service.ReplaceFromBackupAsync(source.BackupPath, token)).DiscCount.Should().Be(1);
            saved = await targetGenres.ReadCatalogAsync(token);
            saved.TierLabels.Should().Be(labels);
            saved.CustomLayout.Should().Equal(layout);
        }

        var invalid = document with { GenrePresentation = JsonSerializer.SerializeToElement("damaged optional settings") };
        await File.WriteAllTextAsync(source.BackupPath, JsonSerializer.Serialize(invalid), token);
        var recovered = await target.Service.ReplaceFromBackupAsync(source.BackupPath, token);
        recovered.DiscCount.Should().Be(1);
        recovered.Issues.Should().Contain(issue => issue.Reason.Contains("navigation order are unusable"));
        saved = await targetGenres.ReadCatalogAsync(token);
        saved.TierLabels.Should().Be(labels);
        saved.CustomLayout.Should().Equal(layout);
    }

    [Fact]
    public async Task A_common_portable_baseline_preserves_identity_through_renumber_move_reuse_and_incremental_replay()
    {
        var token = TestContext.Current.CancellationToken;
        await using var source = await BackupCatalog.CreateAsync(token);
        await using var target = await BackupCatalog.CreateAsync(token);
        await source.AddDiscsAsync([10, 20, 30, 40, 50], token);
        await source.Service.ExportAsync(source.BackupPath, token);
        var baseline = await ReadAsync(source.BackupPath, token);
        baseline.FormatVersion.Should().Be(CadenzaBackupService.CurrentFormatVersion);
        baseline.Discs.Should().OnlyContain(disc => disc.PortableId != null && disc.PortableId != Guid.Empty);
        baseline.Discs.SelectMany(disc => disc.Tracks).Should()
            .OnlyContain(track => track.PortableId != null && track.PortableId != Guid.Empty);

        await target.Service.ReplaceFromBackupAsync(source.BackupPath, token);
        await target.Service.ExportAsync(target.BackupPath, token);
        var restoredBaseline = await ReadAsync(target.BackupPath, token);
        restoredBaseline.Discs.Select(disc => (disc.DiscIndex, disc.PortableId)).Should()
            .Equal(baseline.Discs.Select(disc => (disc.DiscIndex, disc.PortableId)));
        restoredBaseline.Discs.SelectMany(disc => disc.Tracks).Select(track => track.PortableId).Should()
            .Equal(baseline.Discs.SelectMany(disc => disc.Tracks).Select(track => track.PortableId));

        await using (var dbContext = target.CreateDbContext())
        {
            var reusedTrack = await dbContext.Tracks.Include(track => track.Disc)
                .SingleAsync(track => track.Disc.DiscIndex == 40, token);
            var discId = reusedTrack.DiscId;
            dbContext.Tracks.Remove(reusedTrack);
            await dbContext.SaveChangesAsync(token);
            var replacement = NewTrack("Different work at reused number", discId);
            dbContext.Tracks.Add(replacement);
            await dbContext.SaveChangesAsync(token);
            await dbContext.DiscFolderLocations.ExecuteUpdateAsync(
                update => update.SetProperty(folder => folder.Status, AudioLocationStatus.Known), token);
            await dbContext.AudioFileLocations.ExecuteUpdateAsync(
                update => update.SetProperty(file => file.Status, AudioLocationStatus.Known), token);
        }

        var originalInventory = await target.ReadInventoryAsync(token);
        await ApplySourceChangesAsync(source, token);
        await source.Service.ExportAsync(source.BackupPath, token);
        var approval = await target.Service.PrepareIncrementalImportAsync(source.BackupPath, Guid.NewGuid(), token);

        approval.Changes.Should().Contain(change => change.DiscIndex == 11 && change.TrackIndex == null
            && change.Action == CadenzaIncrementalImportChangeKind.ManualReview
            && change.Description.Contains("Disc ID 10"));
        approval.Changes.Should().Contain(change => change.DiscIndex == 30 && change.TrackIndex == 2
            && change.Action == CadenzaIncrementalImportChangeKind.ManualReview
            && change.Description.Contains("Disc ID 20"));
        approval.Changes.Should().Contain(change => change.DiscIndex == 40 && change.TrackIndex == 1
            && change.Action == CadenzaIncrementalImportChangeKind.Conflict);
        approval.Summary.AddedDiscCount.Should().Be(1);
        approval.Summary.AddedTrackCount.Should().Be(1);
        approval.Summary.UpdatedTrackCount.Should().Be(1);

        var outcome = await target.Service.ApplyIncrementalImportAsync(approval, token);
        outcome.Status.Should().Be(CadenzaIncrementalImportStatus.Committed);
        outcome.Result.Should().Be(approval.Summary);
        (await target.Service.ApplyIncrementalImportAsync(approval, token)).Should().Be(outcome);

        var freshPreview = await target.Service.PrepareIncrementalImportAsync(source.BackupPath, Guid.NewGuid(), token);
        freshPreview.Summary.AppliedCount.Should().Be(0);
        var after = await target.ReadInventoryAsync(token);
        after.Where(row => row.DiscIndex is 10 or 20 or 30 or 40).Should()
            .Equal(originalInventory.Where(row => row.DiscIndex is 10 or 20 or 30 or 40));
        after.Single(row => row.DiscIndex == 50).Status.Should().Be(AudioLocationStatus.Unverified);
        await using var verify = target.CreateDbContext();
        var discs = await verify.Discs.Include(disc => disc.Tracks).OrderBy(disc => disc.DiscIndex).ToArrayAsync(token);
        discs.Select(disc => disc.DiscIndex).Should().Equal(10, 20, 30, 40, 50, 60);
        discs.Single(disc => disc.DiscIndex == 10).Title.Should().Be("Disc 10");
        var sourceDisc = discs.Single(disc => disc.DiscIndex == 20);
        sourceDisc.Tracks.Should().ContainSingle()
            .Which.PortableId.Should().Be(baseline.Discs.Single(disc => disc.DiscIndex == 20).Tracks.Single().PortableId!.Value);
        discs.Single(disc => disc.DiscIndex == 30).Tracks.Should().ContainSingle();
        discs.Single(disc => disc.DiscIndex == 40).Tracks.Should().ContainSingle()
            .Which.Title.Should().Be("Different work at reused number");
        discs.Single(disc => disc.DiscIndex == 50).Tracks.Should().ContainSingle()
            .Which.Title.Should().Be("Independent metadata update");
        discs.Single(disc => disc.DiscIndex == 60).Tracks.Should().ContainSingle()
            .Which.Title.Should().Be("Original work 60");
    }

    [Fact]
    public async Task Version_eight_restores_managed_genres_and_keeps_foreign_sources_inactive()
    {
        var token = TestContext.Current.CancellationToken;
        await using var source = await BackupCatalog.CreateAsync(token);
        await using var target = await BackupCatalog.CreateAsync(token);
        var active = new GenreDefinition(new TrackGenre("test-music-box"), "Mechanical Music", GenreType.Composition,
            GenreCreditPolicy.AllowBlank);
        var empty = new GenreDefinition(new TrackGenre("test-empty"), "Spoken Music", GenreType.Disc,
            GenreCreditPolicy.RequireComposerOrPerformer);
        var paths = new[] { @"W:\Music boxes", @"W:\More music boxes" };
        const string foreignNew = @"W:\Rips\-incoming-";
        const string localNew = @"D:\Local imports";
        await AddGenreAsync(source, new GenreChangeRequest(active, Sources: paths
            .Select(path => new GenreSourceDraft(path, AudioStorageRootRole.Curated)).ToArray()), token);
        await AddGenreAsync(source, new GenreChangeRequest(empty), token);
        await AddGenreAsync(source, new GenreChangeRequest(null,
            Sources: [new GenreSourceDraft(foreignNew, AudioStorageRootRole.Staging)]), token);
        await AddGenreAsync(target, new GenreChangeRequest(null,
            Sources: [new GenreSourceDraft(localNew, AudioStorageRootRole.Staging)]), token);
        var targetRepository = new AudioFileLocationRepository(target.Factory);
        var localRoot = (await targetRepository.LoadEnabledRootsAsync(token)).Single(root => root.RootPath == localNew);
        var now = DateTime.UtcNow;
        await targetRepository.ReconcileScanAsync(new AudioLocationScanRequest(localRoot.Key, AudioLocationScanScope.Root, []),
            new AudioLocationScanResult(localRoot.Key, now, now, true, [], [], []) { LooseAudioFilePaths = ["Loose.flac"] },
            localRoot.RootPath, token);
        await source.AddDiscsAsync([10, 20], token);
        await using (var context = source.CreateDbContext())
        {
            var tracks = await context.Tracks.Include(track => track.Disc).OrderBy(track => track.Disc.DiscIndex).ToArrayAsync(token);
            tracks[0].Genre = active.Key;
            tracks[0].Composer = string.Empty;
            tracks[1].Genre = TrackGenre.Unassigned;
            var explicitSourceId = await context.GenreSourceBindings.Where(binding => binding.Genre == active.Key)
                .OrderBy(binding => binding.AudioStorageRootId).Select(binding => binding.AudioStorageRootId).FirstAsync(token);
            var originalFolder = await context.DiscFolderLocations.SingleAsync(folder => folder.ObservedDiscIndex == 10, token);
            originalFolder.AudioStorageRootId = explicitSourceId;
            await context.SaveChangesAsync(token);
        }

        await source.Service.ExportAsync(source.BackupPath, token);
        var preview = await target.Service.PrepareReplacementAsync(source.BackupPath, token);
        preview.GenreChanges.Should().Contain(line => line.Contains("add or reactivate 2"));
        preview.Issues.Should().NotContain(issue => issue.DiscIndex == 10 && issue.Reason.Contains("composer or performer"));
        await target.Service.ApplyReplacementAsync(preview, token);

        var definitions = await new GenreStore(target.Factory).ReadDefinitionsAsync(token);
        definitions.Should().Contain([active, empty]);
        await using var verification = target.CreateDbContext();
        var restored = await verification.Tracks.OrderBy(track => track.Id).Select(track => track.Genre).ToArrayAsync(token);
        restored.Should().BeEquivalentTo([active.Key, TrackGenre.Unassigned]);
        var bindings = await new AudioStorageRootSynchronizer(target.Factory).ReadCommittedBindingsAsync(token);
        var importedSources = bindings.Where(binding => binding.Root.GenreKey == active.Key).ToArray();
        importedSources.Select(binding => binding.Root.RootPath).Should().BeEquivalentTo(paths);
        importedSources.Should().OnlyContain(binding => !binding.IsEnabled);
        bindings.Should().ContainSingle(binding => binding.Root.RootPath == foreignNew)
            .Which.Should().Match<AudioStorageBinding>(binding => !binding.IsEnabled && binding.Root.GenreKey == null);
        bindings.Should().ContainSingle(binding => binding.Root.Key == localRoot.Key && binding.IsEnabled);
        var snapshot = await targetRepository.LoadSnapshotAsync(token);
        snapshot.UnmatchedLocations.Should().BeEmpty();
        snapshot.RepairIssues.Should().Contain(issue => issue.Genre == active.Name
            && issue.DiscIndex == 10 && issue.RelativePath != null && issue.DiscId != null);
        await target.Service.ExportAsync(target.BackupPath, token);
        var exported = await ReadAsync(target.BackupPath, token);
        exported.Genres.Should().Contain(genre => genre.Key == empty.Key.Key);
        var exportedSources = exported.AudioStorageRoots!.Where(root => root.GenreKey == active.Key.Key).ToArray();
        exportedSources.Select(root => root.RootPath).Should().BeEquivalentTo(paths);
        exportedSources.Should().OnlyContain(root => !root.IsEnabled);
        exported.AudioStorageRoots.Should().ContainSingle(root => root.RootPath == foreignNew
            && root.GenreKey == null && !root.IsEnabled);
    }

    [Fact]
    public async Task Version_eight_incremental_import_retains_foreign_genreless_sources_without_adding_genres()
    {
        var token = TestContext.Current.CancellationToken;
        await using var source = await BackupCatalog.CreateAsync(token);
        await using var target = await BackupCatalog.CreateAsync(token);
        const string path = @"W:\Rips without a genre";
        await AddGenreAsync(source, new GenreChangeRequest(null,
            Sources: [new GenreSourceDraft(path, AudioStorageRootRole.Staging)]), token);
        await source.AddDiscsAsync([10], token);
        await source.Service.ExportAsync(source.BackupPath, token);

        var approval = await target.Service.PrepareIncrementalImportAsync(source.BackupPath, Guid.NewGuid(), token);
        approval.Summary.AddedGenreCount.Should().Be(0);
        await target.Service.ApplyIncrementalImportAsync(approval, token);
        await target.Service.ApplyIncrementalImportAsync(approval, token);
        var bindings = await new AudioStorageRootSynchronizer(target.Factory).ReadCommittedBindingsAsync(token);
        bindings.Should().ContainSingle(binding => binding.Root.RootPath == path)
            .Which.Should().Match<AudioStorageBinding>(binding => !binding.IsEnabled && binding.Root.GenreKey == null);
    }

    [Fact]
    public async Task Version_eight_incremental_import_adds_genres_once_and_exposes_local_conflicts()
    {
        var token = TestContext.Current.CancellationToken;
        await using var source = await BackupCatalog.CreateAsync(token);
        await using var target = await BackupCatalog.CreateAsync(token);
        var imported = new GenreDefinition(new TrackGenre("test-blues-import"), "Blues", GenreType.Disc, GenreCreditPolicy.AllowBlank);
        var baroque = new GenreCatalogSnapshot(await new GenreStore(source.Factory).ReadDefinitionsAsync(token)).FindActive(TrackGenre.Baroque)!;
        await AddGenreAsync(source, new GenreChangeRequest(imported), token);
        await AddGenreAsync(source, new GenreChangeRequest(baroque with { Name = "Early Works" }), token);
        await source.AddDiscsAsync([10], token);
        await using (var context = source.CreateDbContext())
        {
            var track = await context.Tracks.SingleAsync(token);
            track.Genre = imported.Key;
            track.Composer = string.Empty;
            await context.SaveChangesAsync(token);
        }

        await source.Service.ExportAsync(source.BackupPath, token);
        var approval = await target.Service.PrepareIncrementalImportAsync(source.BackupPath, Guid.NewGuid(), token);
        approval.Summary.AddedGenreCount.Should().Be(1);
        approval.Changes.Should().Contain(change => change.Action == CadenzaIncrementalImportChangeKind.Conflict
            && change.Description.Contains("Early Works"));
        approval.Changes.Should().NotContain(change => change.Action == CadenzaIncrementalImportChangeKind.RepairIssue);
        var result = await target.Service.ApplyIncrementalImportAsync(approval, token);
        result.Result.Should().Be(approval.Summary);
        (await target.Service.ApplyIncrementalImportAsync(approval, token)).Should().Be(result);
        (await new GenreStore(target.Factory).ReadDefinitionsAsync(token)).Should().Contain([imported, baroque]);
        await using var verification = target.CreateDbContext();
        (await verification.Tracks.SingleAsync(token)).Genre.Should().Be(imported.Key);
    }

    private static async Task AddGenreAsync(BackupCatalog catalog, GenreChangeRequest change, CancellationToken token)
    {
        var store = new GenreStore(catalog.Factory);
        var state = await store.ReadChangeStateAsync(change.Definition?.Key, token);
        await store.ApplyAsync(GenreChangePlanner.Prepare(Guid.NewGuid(), change, state), token);
    }

    [Fact]
    public async Task Independently_restored_legacy_catalogs_get_distinct_ids_and_legacy_parent_matches_are_explicit()
    {
        var token = TestContext.Current.CancellationToken;
        await using var source = await BackupCatalog.CreateAsync(token);
        await using var target = await BackupCatalog.CreateAsync(token);
        var original = LegacyDocument();
        await File.WriteAllTextAsync(source.BackupPath, JsonSerializer.Serialize(original), token);
        await source.Service.ReplaceFromBackupAsync(source.BackupPath, token);
        await target.Service.ReplaceFromBackupAsync(source.BackupPath, token);

        await source.Service.ExportAsync(source.BackupPath, token);
        var foreign = await target.Service.PrepareIncrementalImportAsync(source.BackupPath, Guid.NewGuid(), token);
        foreign.Changes.Should().Contain(change => change.Action == CadenzaIncrementalImportChangeKind.Conflict);
        foreign.Summary.AppliedCount.Should().Be(0);

        var existing = original.Discs.Single();
        var modified = OriginalDate.AddDays(1);
        var changed = original with
        {
            Discs = [existing with
            {
                Tracks =
                [
                    existing.Tracks.Single() with { Title = "Proposed overwrite", LastModifiedUtc = modified },
                    existing.Tracks.Single() with { TrackIndex = 2, Title = "Independent addition to this parent", LastModifiedUtc = modified }
                ]
            }]
        };
        await File.WriteAllTextAsync(source.BackupPath, JsonSerializer.Serialize(changed), token);
        var preview = await target.Service.PrepareIncrementalImportAsync(source.BackupPath, Guid.NewGuid(), token);
        preview.Summary.AppliedCount.Should().Be(0);
        preview.Changes.Count(change => change.LegacyMatch is not null).Should().Be(2);
        var review = new IncrementalImportReviewViewModel(preview, allowLegacyReview: true);
        review.CanContinue.Should().BeFalse();
        review.Rows.Single(row => row.Change.TrackIndex == 2).IsMatchConfirmed = true;
        review.CanContinue.Should().BeTrue();
        review.ContinueLabel.Should().Be("Review confirmed matches");

        var refined = await target.Service.ReviewLegacyImportMatchesAsync(
            preview, review.GetConfirmedMatches(), Guid.NewGuid(), token);
        refined.Should().NotBeNull();
        refined!.Summary.AddedTrackCount.Should().Be(1);
        refined.Summary.UpdatedTrackCount.Should().Be(0);

        var outcome = await target.Service.ApplyIncrementalImportAsync(refined, token);
        outcome.Status.Should().Be(CadenzaIncrementalImportStatus.Committed);
        await using var dbContext = target.CreateDbContext();
        var tracks = await dbContext.Tracks.OrderBy(track => track.TrackIndex).ToArrayAsync(token);
        tracks.Select(track => track.Title).Should().Equal("Legacy work", "Independent addition to this parent");
        tracks.Select(track => track.PortableId).Should().OnlyHaveUniqueItems().And.NotContain(Guid.Empty);
        var oldConfirmation = await target.Service.ReviewLegacyImportMatchesAsync(
            preview, review.GetConfirmedMatches(), Guid.NewGuid(), token);
        oldConfirmation.Should().BeNull();
    }

    [Theory]
    [InlineData("missing-disc")]
    [InlineData("duplicate-disc")]
    [InlineData("missing-track")]
    [InlineData("duplicate-track")]
    [InlineData("inconsistent-track-number")]
    public void A_malformed_v7_identity_is_rejected_before_import_planning(string defect)
    {
        var legacy = LegacyDocument();
        var first = legacy.Discs.Single() with { PortableId = Guid.NewGuid() };
        var work = first.Tracks.Single() with { PortableId = Guid.NewGuid() };
        first = first with { Tracks = [work] };
        var second = first with { DiscIndex = first.DiscIndex + 1, PortableId = Guid.NewGuid() };
        second = second with { Tracks = [work with { PortableId = Guid.NewGuid() }] };
        var modifiedRows = defect switch
        {
            "missing-disc" => new[] { first with { PortableId = null }, second },
            "duplicate-disc" => [first, second with { PortableId = first.PortableId }],
            "missing-track" => [first with { Tracks = [work with { PortableId = Guid.Empty }] }, second],
            "duplicate-track" => [first, second with { Tracks = [work] }],
            _ => [first with { Tracks = [work, work with { PortableId = Guid.NewGuid() }] }, second]
        };
        var broken = legacy with
        {
            FormatVersion = 7, Discs = modifiedRows, AudioStorageRoots = [], DiscFileLocations = [], AudioFileLocations = []
        };

        var validate = () => CadenzaBackupValidator.ValidateDocument(broken, 7, validateReplacementRows: false);
        validate.Should().Throw<InvalidDataException>().WithMessage("*identity*");
    }

    private static async Task ApplySourceChangesAsync(BackupCatalog source, CancellationToken token)
    {
        var repository = new DiscRepository(source.Factory);
        await using var read = source.CreateDbContext();
        var discIds = await read.Discs.ToDictionaryAsync(disc => disc.DiscIndex, disc => disc.Id, token);
        var renumbered = (await repository.GetDiscWithTracksByIdAsync(discIds[10], token))!;
        var portableId = renumbered.PortableId;
        renumbered.DiscIndex = 11;
        renumbered.Title = "Renumbered in the source catalog";
        await repository.UpdateDiscAsync(renumbered, token, allowLocationChanges: true);
        (await repository.GetDiscWithTracksByIdAsync(renumbered.Id, token))!.PortableId.Should().Be(portableId);
        var moving = (await repository.GetDiscWithTracksByIdAsync(discIds[20], token))!.Tracks.Single();
        moving.DiscId = discIds[30];
        await repository.UpdateDiscsAndTracksAsync([], [moving], null, token, allowLocationChanges: true);
        (await repository.GetDiscWithTracksByIdAsync(discIds[20], token)).Should().BeNull();
        (await repository.GetDiscWithTracksByIdAsync(discIds[30], token))!.Tracks.Should()
            .Contain(track => track.PortableId == moving.PortableId && track.TrackIndex == 2);

        var track40 = (await repository.GetDiscWithTracksByIdAsync(discIds[40], token))!.Tracks.Single();
        track40.Title = "Updated original work at reused number";
        await repository.UpdateTrackAsync(discIds[40], track40, token);
        var track50 = (await repository.GetDiscWithTracksByIdAsync(discIds[50], token))!.Tracks.Single();
        track50.Title = "Independent metadata update";
        await repository.UpdateTrackAsync(discIds[50], track50, token);
        await source.AddDiscsAsync([60], token);
    }

    private static CadenzaBackupDocument LegacyDocument() =>
        new(5, OriginalDate, "Cadenza", null, 43,
        [
            new CadenzaBackupDisc(42, "Legacy disc", "", null, nameof(DiscMedia.CD),
                null, null, null, null, null, nameof(DiscQuality.Good), "", OriginalDate,
                [
                    new CadenzaBackupTrack(1, nameof(TrackGenre.Classical), "Legacy composer", null,
                        "Legacy work", null, null, null, null, "", OriginalDate)
                ])
        ]);

    private static async Task<CadenzaBackupDocument> ReadAsync(string path, CancellationToken token)
    {
        await using var stream = File.OpenRead(path);
        return (await JsonSerializer.DeserializeAsync<CadenzaBackupDocument>(stream,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true }, token))!;
    }

    private static Track NewTrack(string title, int discId = 0) =>
        new()
        {
            DiscId = discId, TrackIndex = 1, Genre = TrackGenre.Classical, Composer = "Fixture composer",
            Title = title, LastModified = OriginalDate
        };

    // Owns one disposable SQL catalog and native backup path for cross-catalog identity scenarios.
    private sealed class BackupCatalog : IAsyncDisposable
    {
        private BackupCatalog(string name)
        {
            BackupPath = Path.Combine(Path.GetTempPath(), $"{name}.cadenza.json");
            Factory = new BackupContextFactory(new DbContextOptionsBuilder<CadenzaDbContext>()
                .UseSqlServer($@"Server=(localdb)\MSSQLLocalDB;Database={name};Trusted_Connection=True;Encrypt=False")
                .Options);
            Service = new CadenzaBackupService(Factory);
        }

        public string BackupPath { get; }
        public IDbContextFactory<CadenzaDbContext> Factory { get; }
        public CadenzaBackupService Service { get; }
        public CadenzaDbContext CreateDbContext() => Factory.CreateDbContext();

        public static async Task<BackupCatalog> CreateAsync(CancellationToken token)
        {
            var fixture = new BackupCatalog($"Cadenza_PortableBackup_{Guid.NewGuid():N}");
            try
            {
                await using var context = fixture.CreateDbContext();
                await context.Database.EnsureCreatedAsync(token);
                return fixture;
            }
            catch
            {
                await fixture.DisposeAsync();
                throw;
            }
        }

        public async Task AddDiscsAsync(IReadOnlyCollection<int> indexes, CancellationToken token)
        {
            await using var context = CreateDbContext();
            var root = await context.AudioStorageRoots.SingleAsync(candidate => candidate.Key == RootKey, token);
            foreach (var index in indexes)
            {
                var disc = new Disc { DiscIndex = index, Title = $"Disc {index}", LastModified = OriginalDate };
                disc.Tracks.Add(NewTrack($"Original work {index}"));
                var folderPath = $"Album #{index:0000}";
                var folder = new DiscFolderLocationEntity
                {
                    Disc = disc, AudioStorageRoot = root, RelativeFolderPath = folderPath, ObservedDiscIndex = index,
                    RelativeFolderPathKey = AudioPathKey.Create(folderPath), NamingFormat = AudioFolderNamingFormat.TrailingHash,
                    Status = AudioLocationStatus.Known, LastSeenUtc = OriginalDate, LastVerifiedUtc = OriginalDate
                };
                folder.AudioFiles.Add(new AudioFileLocationEntity
                {
                    PhysicalTrackIndex = 1, RelativeFilePath = "01 - Fixture.flac",
                    RelativeFilePathKey = AudioPathKey.Create("01 - Fixture.flac"), Status = AudioLocationStatus.Known,
                    LastSeenUtc = OriginalDate, LastVerifiedUtc = OriginalDate
                });
                context.DiscFolderLocations.Add(folder);
            }

            await context.SaveChangesAsync(token);
        }

        public async Task<InventoryRow[]> ReadInventoryAsync(CancellationToken token)
        {
            await using var context = CreateDbContext();
            return await context.AudioFileLocations.OrderBy(file => file.DiscFolderLocation.ObservedDiscIndex)
                .Select(file => new InventoryRow(file.DiscFolderLocation.ObservedDiscIndex, file.DiscFolderLocation.DiscId,
                    file.DiscFolderLocation.RelativeFolderPath, file.RelativeFilePath, file.Status, file.LastVerifiedUtc))
                .ToArrayAsync(token);
        }

        public async ValueTask DisposeAsync()
        {
            File.Delete(BackupPath);
            await using var context = CreateDbContext();
            await context.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    // Carries retained location and verification fields for comparing backup and restore inventory.
    private sealed record InventoryRow(
        int DiscIndex, int? DiscId, string Folder, string Path, AudioLocationStatus Status, DateTime? VerifiedAt);

    // Creates new SQL contexts for the same isolated backup fixture catalog.
    private sealed class BackupContextFactory(DbContextOptions<CadenzaDbContext> options)
        : IDbContextFactory<CadenzaDbContext>
    {
        public CadenzaDbContext CreateDbContext() => new(options);
    }
}
