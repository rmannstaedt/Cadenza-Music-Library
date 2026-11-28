using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;
using Cadenza.Infrastructure.Filesystem;
using Cadenza.Infrastructure.Import;
using Cadenza.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace Cadenza.Tests;

// Exercises the full replacement and rollback boundary on an isolated LocalDB catalog.
public sealed class GenreConfigurationStoreTests
{
    [Fact]
    public async Task Replacement_reviews_every_removal_and_commits_track_dispositions_and_source_swaps_once()
    {
        var token = TestContext.Current.CancellationToken;
        var factory = CreateFactory();
        await using var db = factory.CreateDbContext();
        try
        {
            await db.Database.MigrateAsync(token);
            var store = new GenreConfigurationStore(factory);
            var inventory = await store.ReadInventoryAsync(token);
            var original = AsConfiguration(inventory);
            var removed = inventory.Catalog.FindActive(TrackGenre.Techno)!;
            var baroque = inventory.Catalog.FindActive(TrackGenre.Baroque)!;
            var classical = inventory.Catalog.FindActive(TrackGenre.Classical)!;
            var track = new Track { TrackIndex = 1, Genre = removed.Key, Title = "Before", Opus = "Kept" };
            var disc = new Disc { DiscIndex = 761, Title = "Reviewed removal" };
            disc.Tracks.Add(track);
            db.Discs.Add(disc);
            await db.SaveChangesAsync(token);

            var first = original.Sources.First(source => source.Genre == baroque.Key);
            var second = original.Sources.First(source => source.Genre == classical.Key);
            var untouched = inventory.Bindings.First(binding => binding.IsEnabled && binding.Root.GenreKey == TrackGenre.Ethnic).Root;
            var desired = original with
            {
                Genres = original.Genres.Where(genre => genre != removed).Select(genre =>
                    genre == baroque ? genre with { Name = classical.Name } :
                    genre == classical ? genre with { Name = baroque.Name } : genre).ToArray(),
                Layout = original.Layout.Where(entry => entry.GenreKey != removed.Key.Key).Reverse().ToArray(),
                TierLabels = original.TierLabels with { Secondary = "Secondary" },
                Sources = original.Sources.Where(source => source.Genre != removed.Key).Select(source =>
                    source == first ? source with { Genre = classical.Key } :
                    source == second ? source with { Genre = baroque.Key } : source).ToArray()
            };
            var preview = await store.ReviewAsync(desired, token);
            preview.ReleasedSources.Select(root => root.RootPath).Should().BeEquivalentTo(original.Sources
                .Where(source => source == first || source == second || source.Genre == removed.Key)
                .Select(source => source.Folder.Path));
            preview.Retirements.Should().ContainSingle().Which.Should().Be(new GenreRetirement(removed, 1, 1));
            var missingDisposition = () => GenreConfigurationPlanner.Confirm(preview, new Dictionary<TrackGenre, TrackGenre>());
            missingDisposition.Should().Throw<InvalidOperationException>();

            var destinations = new Dictionary<TrackGenre, TrackGenre> { [removed.Key] = TrackGenre.Unassigned };
            var approved = GenreConfigurationPlanner.Confirm(preview, destinations);
            track.Title = "Changed after review";
            await db.SaveChangesAsync(token);
            var stale = () => store.ApplyAsync(approved, token);
            await stale.Should().ThrowAsync<InvalidOperationException>().WithMessage("*changed*");
            (await store.ReadInventoryAsync(token)).Catalog.TierLabels.Should().Be(original.TierLabels);
            approved = GenreConfigurationPlanner.Confirm(await store.ReviewAsync(desired, token), destinations);

            await db.Database.ExecuteSqlRawAsync("""
                CREATE TRIGGER [RejectGenreReceipt] ON [GenreChangeReceipts] AFTER INSERT AS
                THROW 50103, 'Simulated transaction failure', 1;
                """, token);
            var interrupted = () => store.ApplyAsync(approved, token);
            (await interrupted.Should().ThrowAsync<DbUpdateException>()).Which.InnerException
                .Should().BeOfType<Microsoft.Data.SqlClient.SqlException>();
            var rolledBack = await store.ReadInventoryAsync(token);
            rolledBack.Catalog.FindActive(removed.Key).Should().Be(removed);
            rolledBack.Bindings.Where(binding => binding.IsEnabled).Should().BeEquivalentTo(inventory.Bindings.Where(binding => binding.IsEnabled));
            (await db.Tracks.AsNoTracking().SingleAsync(token)).Genre.Should().Be(removed.Key);
            await db.Database.ExecuteSqlRawAsync("DROP TRIGGER [RejectGenreReceipt];", token);

            var committed = await store.ApplyAsync(approved, token);
            committed.FindActive(removed.Key).Should().BeNull();
            committed.FindActive(baroque.Key)!.Name.Should().Be(classical.Name);
            committed.FindActive(classical.Key)!.Name.Should().Be(baroque.Name);
            committed.TierLabels.Should().Be(desired.TierLabels);
            committed.NavigationLayout.Should().Equal(desired.Layout);
            var savedTrack = await db.Tracks.AsNoTracking().SingleAsync(token);
            savedTrack.Genre.Should().Be(TrackGenre.Unassigned);
            savedTrack.Opus.Should().Be("Kept");
            var swapped = await store.ReadInventoryAsync(token);
            swapped.Bindings.Should().Contain(binding => binding.IsEnabled && binding.Root.Key == untouched.Key);
            swapped.Bindings.Should().Contain(binding => binding.IsEnabled && binding.Root.GenreKey == classical.Key
                && binding.Root.RootPath == first.Folder.Path);
            swapped.Bindings.Should().Contain(binding => !binding.IsEnabled && binding.Root.GenreKey == baroque.Key
                && binding.Root.RootPath == first.Folder.Path);

            await store.ApplyAsync(approved, token);
            (await store.ReadInventoryAsync(token)).Bindings.Should().HaveCount(swapped.Bindings.Count);
            (await db.Tracks.AsNoTracking().SingleAsync(token)).LastModified.Should().Be(savedTrack.LastModified);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Import_rejects_a_file_changed_after_review_before_the_catalog_is_written()
    {
        var token = TestContext.Current.CancellationToken;
        var factory = CreateFactory();
        await using var db = factory.CreateDbContext();
        var directory = Directory.CreateTempSubdirectory("Cadenza-GenreReview-");
        try
        {
            await db.Database.MigrateAsync(token);
            var store = new GenreConfigurationStore(factory);
            var workflow = CreateWorkflow(factory, store, directory.FullName);
            var path = Path.Combine(directory.FullName, "configuration.csv");
            await workflow.ExportAsync(path, token);
            var exported = await File.ReadAllTextAsync(path, token);
            const string previous = @"F:\MUSIC\BAROQUE";
            const string firstEdit = @"D:\First edit\BAROQUE";
            await File.WriteAllTextAsync(path, exported.Replace(previous, firstEdit), token);

            var draft = await workflow.ReadImportAsync(path, token);
            var review = await workflow.ReviewImportAsync(draft, new Dictionary<string, AudioStorageRootRole>(), token);
            review.Review.HasChanges.Should().BeTrue();
            review.Review.AddedSources.Should().ContainSingle().Which.Folder.Path.Should().Be(firstEdit);
            var approved = GenreConfigurationPlanner.Confirm(review.Review, new Dictionary<TrackGenre, TrackGenre>());
            await File.WriteAllTextAsync(path, exported.Replace(previous, @"D:\Second edit\BAROQUE"), token);
            var apply = () => workflow.ApplyImportAsync(review, approved, token);
            await apply.Should().ThrowAsync<InvalidOperationException>().WithMessage("*file has changed*");
            (await store.ReadInventoryAsync(token)).Bindings.Should()
                .Contain(binding => binding.IsEnabled && binding.Root.RootPath == previous);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync(CancellationToken.None);
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Import_maps_to_current_tiers_and_preserves_saved_layout_and_tracks_when_folders_are_removed()
    {
        var token = TestContext.Current.CancellationToken;
        var factory = CreateFactory();
        await using var db = factory.CreateDbContext();
        var directory = Directory.CreateTempSubdirectory("Cadenza-GenreMapping-");
        try
        {
            await db.Database.MigrateAsync(token);
            var store = new GenreConfigurationStore(factory);
            var workflow = CreateWorkflow(factory, store, directory.FullName);
            var genreStore = new GenreStore(factory);
            var original = await genreStore.ReadCatalogAsync(token);
            var layout = original.NavigationLayout.Reverse().ToArray();
            await genreStore.SetNavigationAsync(original.NavigationLayout, layout, token);
            var disc = new Disc { DiscIndex = 763, Title = "Track in a genre whose folders are omitted" };
            disc.Tracks.Add(new Track { TrackIndex = 1, Title = "Folk song", Genre = TrackGenre.Folk });
            db.Discs.Add(disc);
            await db.SaveChangesAsync(token);

            var path = Path.Combine(directory.FullName, "ordered.csv");
            await File.WriteAllTextAsync(path, """
                TierName,GenreName,SourcePath
                PORTABLE,Classical,D:\Music\Classical
                PRIME,Baroque,D:\Music\Baroque
                PORTABLE,,D:\Intake
                """, token);
            var mappings = new Dictionary<string, AudioStorageRootRole> { ["PORTABLE"] = AudioStorageRootRole.Secondary };
            var stale = await workflow.ReadImportAsync(path, token);
            var renamedTiers = stale.Catalog.TierLabels with { Secondary = "ARCHIVE" };
            await genreStore.SetTierLabelsAsync(stale.Catalog.TierLabels, renamedTiers, token);
            var reviewStale = () => workflow.ReviewImportAsync(stale, mappings, token);
            await reviewStale.Should().ThrowAsync<InvalidOperationException>().WithMessage("*configuration has changed*");

            var draft = await workflow.ReadImportAsync(path, token);
            draft.UnmatchedTierNames.Should().Equal("PORTABLE");
            var reviewed = await workflow.ReviewImportAsync(draft, mappings, token);
            reviewed.Review.Desired.TierLabels.Should().Be(renamedTiers);
            reviewed.Review.ChangedGenres.Should().BeEmpty();
            reviewed.Review.Retirements.Should().BeEmpty();
            reviewed.Review.AffectedTracks.Should().BeEmpty();
            reviewed.Review.ReleasedSources.Should().Contain(root => root.GenreKey == TrackGenre.Folk);

            var destinations = new Dictionary<TrackGenre, TrackGenre>();
            var approved = GenreConfigurationPlanner.Confirm(reviewed.Review, destinations);
            await workflow.ApplyImportAsync(reviewed, approved, token);

            var saved = await store.ReadInventoryAsync(token);
            saved.Catalog.TierLabels.Should().Be(renamedTiers);
            saved.Catalog.HasSameDefinitions(original).Should().BeTrue();
            saved.Catalog.CustomLayout.Should().Equal(layout);
            saved.Bindings.Should().Contain(binding => binding.IsEnabled && binding.Root.Role == AudioStorageRootRole.Secondary
                && binding.Root.GenreKey == TrackGenre.Classical && binding.Root.RootPath == @"D:\Music\Classical");
            saved.Bindings.Should().Contain(binding => binding.IsEnabled && binding.Root.Role == AudioStorageRootRole.Secondary
                && binding.Root.GenreKey == null && binding.Root.RootPath == @"D:\Intake");
            (await db.Tracks.AsNoTracking().SingleAsync(token)).Genre.Should().Be(TrackGenre.Folk);

            await File.WriteAllLinesAsync(path, ["TierName,GenreName,SourcePath", "", ",,"], token);
            var empty = await workflow.ReadImportAsync(path, token);
            var clear = await workflow.ReviewImportAsync(empty, new Dictionary<string, AudioStorageRootRole>(), token);
            clear.Review.ReleasedSources.Should().BeEquivalentTo(saved.Bindings.Where(binding => binding.IsEnabled)
                .Select(binding => binding.Root));
            clear.Review.Retirements.Should().BeEmpty();
            (await store.ReadInventoryAsync(token)).Bindings.Should().Contain(binding => binding.IsEnabled);
            await workflow.ApplyImportAsync(clear, GenreConfigurationPlanner.Confirm(clear.Review, destinations), token);
            var cleared = await store.ReadInventoryAsync(token);
            cleared.Bindings.Should().OnlyContain(binding => !binding.IsEnabled);
            cleared.Catalog.HasSameDefinitions(original).Should().BeTrue();
            cleared.Catalog.CustomLayout.Should().Equal(layout);
            cleared.Catalog.TierLabels.Should().Be(renamedTiers);
            (await db.Tracks.AsNoTracking().SingleAsync(token)).Genre.Should().Be(TrackGenre.Folk);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync(CancellationToken.None);
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Reset_uses_the_historical_paths_requires_a_disposition_and_honors_the_pending_journal()
    {
        var token = TestContext.Current.CancellationToken;
        var factory = CreateFactory();
        await using var db = factory.CreateDbContext();
        var directory = Directory.CreateTempSubdirectory("Cadenza-GenreReset-");
        try
        {
            await db.Database.MigrateAsync(token);
            var store = new GenreConfigurationStore(factory);
            var workflow = CreateWorkflow(factory, store, directory.FullName);
            var inventory = await store.ReadInventoryAsync(token);
            var original = AsConfiguration(inventory);
            var custom = new GenreDefinition(new TrackGenre("reset-custom"), "Tape Archive", GenreType.Disc, GenreCreditPolicy.AllowBlank);
            var priorSource = original.Sources.Single(source => source.Folder.Path.Equals(@"F:\MUSIC\BAROQUE",
                StringComparison.OrdinalIgnoreCase));
            var retainedBefore = inventory.Bindings.Single(binding => binding.Root.RootPath == priorSource.Folder.Path).Root.Key;
            var moved = priorSource with { Folder = new GenreSourceDraft(@"D:\Catalog\Baroque", AudioStorageRootRole.Curated) };
            var customSource = new GenreConfigurationSource(custom.Key, new GenreSourceDraft(@"D:\Catalog\Tapes", AudioStorageRootRole.Secondary));
            var modified = original with
            {
                TierLabels = new AudioTierLabels("Primary", "Intake", "Archive"),
                Genres = original.Genres.Where(genre => genre.Key != TrackGenre.Gregorian).Select(genre => genre.Key == TrackGenre.Baroque
                    ? genre with { Name = "Early works" } : genre).Append(custom).ToArray(),
                Layout = original.Layout.Where(entry => entry.GenreKey != TrackGenre.Gregorian.Key)
                    .Prepend(GenreNavigationEntry.ForSpacer(Guid.NewGuid())).Append(GenreNavigationEntry.ForGenre(custom.Key)).ToArray(),
                Sources = [priorSource, moved, customSource]
            };
            var change = await store.ReviewAsync(modified, token);
            await store.ApplyAsync(GenreConfigurationPlanner.Confirm(change, new Dictionary<TrackGenre, TrackGenre>()), token);

            var disc = new Disc { DiscIndex = 762, Title = "Needs reviewed reassignment" };
            disc.Tracks.Add(new Track { TrackIndex = 1, Title = "Tape", Genre = custom.Key });
            db.Discs.Add(disc);
            await db.SaveChangesAsync(token);

            var historical = HistoricalGenreConfiguration.Create();
            var preview = await workflow.ReviewAsync(historical, token);
            preview.Desired.Genres.Should().BeEquivalentTo(BuiltInGenres.Definitions);
            preview.Desired.Layout.Select(entry => entry.GenreKey ?? "*").Take(7)
                .Should().Equal("Baroque", "Classical", "ClassicCompilations", "Gregorian", "Neoclassical", "*", "Christmas");
            preview.Desired.Sources.Should().HaveCount(55);
            preview.Desired.Sources.Should().Contain(new GenreConfigurationSource(null,
                new GenreSourceDraft(@"F:\CD-RIP\-incoming-", AudioStorageRootRole.Staging)));
            preview.Desired.Sources.Where(source => source.Genre is not null)
                .Select(source => (source.Folder.Path, source.Folder.Tier)).Should().BeEquivalentTo(
                    original.Sources.Select(source => (source.Folder.Path, source.Folder.Tier)));
            preview.Availability!.UnavailablePaths.Should().HaveCount(55);
            preview.Retirements.Should().ContainSingle().Which.Genre.Should().Be(custom);
            var beforeApply = await store.ReadInventoryAsync(token);
            beforeApply.Catalog.FindActive(custom.Key).Should().NotBeNull();
            beforeApply.Bindings.Where(binding => binding.IsEnabled).Should().HaveCount(3);

            var stale = GenreConfigurationPlanner.Confirm(preview,
                new Dictionary<TrackGenre, TrackGenre> { [custom.Key] = TrackGenre.SoundsOther });
            var names = new GenreStore(factory);
            await names.SetTierLabelsAsync(modified.TierLabels, modified.TierLabels with { Secondary = "Secondary" }, token);
            var applyStale = () => workflow.ApplyAsync(stale, token);
            await applyStale.Should().ThrowAsync<InvalidOperationException>().WithMessage("*changed*");
            (await workflow.LoadForManagementAsync(token)).Catalog.TierLabels.Secondary.Should().Be("Secondary");
            preview = await workflow.ReviewAsync(historical, token);
            var approved = GenreConfigurationPlanner.Confirm(preview, stale.Reassignments);

            var journal = new AudioFolderOperationEntity
            {
                Id = Guid.NewGuid(), PlanId = Guid.NewGuid(), State = AudioFolderOperationState.Running,
                CreatedAtUtc = DateTime.UtcNow
            };
            db.AudioFolderOperations.Add(journal);
            await db.SaveChangesAsync(token);
            var blocked = () => workflow.ApplyAsync(approved, token);
            await blocked.Should().ThrowAsync<InvalidOperationException>().WithMessage("*incomplete folder operation*");
            db.AudioFolderOperations.Remove(journal);
            await db.SaveChangesAsync(token);

            var reset = await workflow.ApplyAsync(approved, token);
            reset.Active.Should().BeEquivalentTo(BuiltInGenres.Definitions);
            reset.FindActive(TrackGenre.SoundsOther)!.Type.Should().Be(GenreType.Disc);
            reset.TierLabels.Should().Be(AudioTierLabels.Default);
            reset.CustomLayout.Should().BeNull();
            var after = await store.ReadInventoryAsync(token);
            after.Bindings.Should().Contain(binding => !binding.IsEnabled && binding.Root.RootPath == customSource.Folder.Path);
            after.Bindings.Should().Contain(binding => binding.IsEnabled && binding.Root.Key == retainedBefore);
            after.Bindings.Should().Contain(binding => binding.IsEnabled && binding.Root.Role == AudioStorageRootRole.Staging
                && binding.Root.GenreKey == null && binding.Root.RootPath == @"F:\CD-RIP\-incoming-" && binding.Root.IsUnavailable);
            (await db.Tracks.AsNoTracking().SingleAsync(token)).Genre.Should().Be(TrackGenre.SoundsOther);
            (await workflow.ReviewAsync(historical, token)).HasChanges.Should().BeFalse();
        }
        finally
        {
            await db.Database.EnsureDeletedAsync(CancellationToken.None);
            directory.Delete(recursive: true);
        }
    }

    private static GenreConfigurationWorkflow CreateWorkflow(TestFactory factory, GenreConfigurationStore store, string directory)
    {
        var snapshot = new AudioLocationSnapshot(new AudioFileLocationRepository(factory));
        var publisher = new AudioLocationSnapshotPublisher(snapshot);
        var admission = new AudioLocationOperationAdmission(
            new WindowsAudioLocationOperationLock(directory), new AudioFolderOperationRepository(factory));
        var catalog = new GenreCatalog(new GenreStore(factory), admission, publisher);
        return new GenreConfigurationWorkflow(store, new GenreConfigurationCsv(), catalog, admission, publisher, new OfflineFolders());
    }

    private static GenreConfiguration AsConfiguration(GenreConfigurationInventory inventory) =>
        new(inventory.Catalog.TierLabels, inventory.Catalog.Active, inventory.Catalog.NavigationLayout,
            inventory.Bindings.Where(binding => binding.IsEnabled)
                .Select(binding => new GenreConfigurationSource(binding.Root.GenreKey, new(binding.Root.RootPath, binding.Root.Role))).ToArray());

    private static TestFactory CreateFactory()
    {
        var database = $"CadenzaGenreConfiguration_{Guid.NewGuid():N}";
        var options = new DbContextOptionsBuilder<CadenzaDbContext>()
            .UseSqlServer($@"Server=(localdb)\MSSQLLocalDB;Database={database};Trusted_Connection=True;Encrypt=False")
            .Options;
        return new TestFactory(options);
    }

    private sealed class TestFactory(DbContextOptions<CadenzaDbContext> options) : IDbContextFactory<CadenzaDbContext>
    {
        public CadenzaDbContext CreateDbContext() => new(options);
    }

    // Keeps the verification independent of the availability of the owner's historical files.
    private sealed class OfflineFolders : IAudioSourceAvailability
    {
        public Task<IReadOnlySet<string>> FindUnavailableAsync(IReadOnlyList<string> paths, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlySet<string>>(paths.ToHashSet(StringComparer.OrdinalIgnoreCase));
    }
}
