using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Options;
using Cadenza.Application.Services;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;
using Cadenza.Infrastructure.Persistence;
using Cadenza.Infrastructure.Filesystem;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace Cadenza.Tests;

// Exercises reviewed genre changes against an isolated catalog with real bindings and tracks.
public sealed class GenreStoreTests
{
    [Fact]
    public async Task Explicit_layout_retains_spacer_ids_and_appends_new_genres()
    {
        var token = TestContext.Current.CancellationToken;
        var name = $"CadenzaGenreLayout_{Guid.NewGuid():N}";
        var options = new DbContextOptionsBuilder<CadenzaDbContext>()
            .UseSqlServer($@"Server=(localdb)\MSSQLLocalDB;Database={name};Trusted_Connection=True;Encrypt=False")
            .Options;
        var factory = new TestFactory(options);
        await using var setup = factory.CreateDbContext();
        try
        {
            await setup.Database.MigrateAsync(token);
            var store = new GenreStore(factory);
            var before = await store.ReadCatalogAsync(token);
            var last = before.NavigationLayout.Last();
            var spacer = GenreNavigationEntry.ForSpacer(Guid.NewGuid());
            GenreNavigationEntry[] layout = [last, spacer, .. before.NavigationLayout.SkipLast(1)];
            await store.SetNavigationAsync(before.NavigationLayout, layout, token);

            var reloaded = await new GenreStore(factory).ReadCatalogAsync(token);
            reloaded.NavigationLayout.Should().Equal(layout);
            var stale = () => store.SetNavigationAsync(before.NavigationLayout, layout.Reverse().ToArray(), token);
            await stale.Should().ThrowAsync<InvalidOperationException>().WithMessage("*changed*");

            var added = new GenreDefinition(new TrackGenre("layout-added"), "Later", GenreType.Composition,
                GenreCreditPolicy.AllowBlank);
            var request = new GenreChangeRequest(added);
            var review = GenreChangePlanner.Prepare(Guid.NewGuid(), request, await store.ReadChangeStateAsync(added.Key, token));
            await store.ApplyAsync(review, token);
            (await store.ReadCatalogAsync(token)).NavigationLayout.Should().Equal([.. layout, GenreNavigationEntry.ForGenre(added.Key)]);
        }
        finally
        {
            await setup.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Tier_names_persist_with_stable_roles_and_reject_a_stale_review()
    {
        var token = TestContext.Current.CancellationToken;
        var name = $"CadenzaTierNames_{Guid.NewGuid():N}";
        var options = new DbContextOptionsBuilder<CadenzaDbContext>()
            .UseSqlServer($@"Server=(localdb)\MSSQLLocalDB;Database={name};Trusted_Connection=True;Encrypt=False")
            .Options;
        var factory = new TestFactory(options);
        await using var setup = factory.CreateDbContext();
        try
        {
            await setup.Database.MigrateAsync(token);
            var store = new GenreStore(factory);
            var previous = await store.ReadCatalogAsync(token);
            previous.TierLabels.Should().Be(AudioTierLabels.Default);
            var roots = await setup.AudioStorageRoots.AsNoTracking().OrderBy(root => root.Id)
                .Select(root => new { root.Id, root.Role, root.RootPath, root.IsEnabled }).ToArrayAsync(token);
            var requested = previous.TierLabels with { Secondary = " SECONDARY " };

            var saved = await store.SetTierLabelsAsync(previous.TierLabels, requested, token);
            saved.TierLabels.For(LibraryDataScope.SecondSort).Should().Be("SECONDARY");
            saved.TierLabels.For(LibraryDataScope.All).Should().Be("ALL");
            (await new GenreStore(factory).ReadCatalogAsync(token)).TierLabels.Should().Be(saved.TierLabels);
            (await new AudioFileLocationRepository(factory).LoadSnapshotAsync(token)).Genres.TierLabels.Should().Be(saved.TierLabels);

            var stale = () => store.SetTierLabelsAsync(previous.TierLabels, requested with { Secondary = "BAD" }, token);
            await stale.Should().ThrowAsync<InvalidOperationException>().WithMessage("*changed*");
            (await setup.AudioStorageRoots.AsNoTracking().OrderBy(root => root.Id)
                .Select(root => new { root.Id, root.Role, root.RootPath, root.IsEnabled }).ToArrayAsync(token)).Should().Equal(roots);
        }
        finally
        {
            await setup.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Deletion_rechecks_review_preserves_work_and_can_reassign_or_leave_tracks_unassigned()
    {
        var token = TestContext.Current.CancellationToken;
        var name = $"CadenzaGenreStore_{Guid.NewGuid():N}";
        var options = new DbContextOptionsBuilder<CadenzaDbContext>()
            .UseSqlServer($@"Server=(localdb)\MSSQLLocalDB;Database={name};Trusted_Connection=True;Encrypt=False")
            .Options;
        var factory = new TestFactory(options);
        await using var setup = factory.CreateDbContext();
        try
        {
            await setup.Database.MigrateAsync(token);
            var store = new GenreStore(factory);
            var blues = new GenreDefinition(new TrackGenre(Guid.NewGuid().ToString("N")),
                "Blues", GenreType.Disc, GenreCreditPolicy.AllowBlank);
            await store.ApplyAsync(await ReviewAsync(new GenreChangeRequest(blues)), token);

            var first = new Track { TrackIndex = 1, Genre = blues.Key, Title = "First", Opus = "Op. 1" };
            var second = new Track { TrackIndex = 2, Genre = TrackGenre.Techno, Title = "Second" };
            var disc = new Disc { DiscIndex = 75, Title = "Genre test" };
            disc.Tracks.Add(first);
            disc.Tracks.Add(second);
            setup.Discs.Add(disc);
            await setup.SaveChangesAsync(token);
            var firstId = first.Id;
            var firstRevision = first.LastModified;

            var renamed = blues with { Name = "Acoustic Blues", Type = GenreType.Composition };
            var active = await store.ApplyAsync(await ReviewAsync(new GenreChangeRequest(renamed)), token);
            active.Should().Contain(renamed);
            (await setup.Tracks.AsNoTracking().SingleAsync(track => track.Id == firstId, token))
                .LastModified.Should().Be(firstRevision);

            var delete = new GenreChangeRequest(renamed with { IsRetired = true }, TrackGenre.Classical);
            var stale = await ReviewAsync(delete);
            stale.CreditIssueCount.Should().Be(1);
            first.Title = "Changed after review";
            await setup.SaveChangesAsync(token);
            var applyStale = () => store.ApplyAsync(stale, token);
            await applyStale.Should().ThrowAsync<InvalidOperationException>().WithMessage("*changed*");
            (await store.ReadDefinitionsAsync(token)).Should().Contain(renamed);

            var approved = await ReviewAsync(delete);
            approved.TrackCount.Should().Be(1);
            await store.ApplyAsync(approved, token);
            var reassigned = await setup.Tracks.AsNoTracking().SingleAsync(track => track.Id == firstId, token);
            reassigned.Genre.Should().Be(TrackGenre.Classical);
            reassigned.Opus.Should().Be("Op. 1");
            reassigned.Title.Should().Be("Changed after review");
            await store.ApplyAsync(approved, token);
            (await setup.Tracks.AsNoTracking().SingleAsync(track => track.Id == firstId, token))
                .LastModified.Should().Be(reassigned.LastModified);

            var classical = active.Single(genre => genre.Key == TrackGenre.Classical);
            var unassign = await ReviewAsync(new GenreChangeRequest(classical with { IsRetired = true }, TrackGenre.Unassigned));
            unassign.CurrentSources.Should().HaveCount(3);
            await store.ApplyAsync(unassign, token);
            var tracks = await setup.Tracks.AsNoTracking().OrderBy(track => track.Id).ToArrayAsync(token);
            tracks.Select(track => track.Genre).Should().Equal(TrackGenre.Unassigned, TrackGenre.Techno);
            (await setup.AudioStorageRoots.AsNoTracking().CountAsync(
                root => root.Key.StartsWith("Classical") && !root.IsEnabled, token)).Should().Be(3);
            var locations = await new AudioFileLocationRepository(factory).LoadSnapshotAsync(token);
            locations.RepairIssues.Should().Contain(issue => issue.TrackId == firstId && issue.Genre == null);

            async Task<GenreChangePreview> ReviewAsync(GenreChangeRequest request) =>
                GenreChangePlanner.Prepare(Guid.NewGuid(), request,
                    await store.ReadChangeStateAsync(request.Definition?.Key, token));
        }
        finally
        {
            await setup.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Same_tier_sources_keep_distinct_roots_and_nested_content_has_one_owner()
    {
        var token = TestContext.Current.CancellationToken;
        var name = $"CadenzaGenreSources_{Guid.NewGuid():N}";
        var options = new DbContextOptionsBuilder<CadenzaDbContext>()
            .UseSqlServer($@"Server=(localdb)\MSSQLLocalDB;Database={name};Trusted_Connection=True;Encrypt=False")
            .Options;
        var directory = Directory.CreateTempSubdirectory("Cadenza-Genre-Sources-");
        var factory = new TestFactory(options);
        await using var setup = factory.CreateDbContext();
        try
        {
            await setup.Database.MigrateAsync(token);
            var parent = Directory.CreateDirectory(Path.Combine(directory.FullName, "Parent")).FullName;
            var child = Directory.CreateDirectory(Path.Combine(parent, "Nested")).FullName;
            var offline = Path.Combine(directory.FullName, "Disconnected");
            var parentAlbum = Directory.CreateDirectory(Path.Combine(parent, "0123 Parent"));
            var childAlbum = Directory.CreateDirectory(Path.Combine(child, "0124 Nested"));
            await File.WriteAllTextAsync(Path.Combine(parentAlbum.FullName, "01 - Parent.flac"), "parent", token);
            await File.WriteAllTextAsync(Path.Combine(childAlbum.FullName, "01 - Nested.flac"), "child", token);

            var previous = await setup.AudioStorageRoots.SingleAsync(root => root.Key == "BaroqueMusic", token);
            previous.RootPath = parent;
            await setup.SaveChangesAsync(token);

            var store = new GenreStore(factory);
            var genre = new GenreDefinition(new TrackGenre(Guid.NewGuid().ToString("N")),
                "Source fixture", GenreType.Disc, GenreCreditPolicy.AllowBlank);
            var requested = new GenreChangeRequest(genre, Sources:
            [
                new GenreSourceDraft(parent, AudioStorageRootRole.Curated),
                new GenreSourceDraft(offline, AudioStorageRootRole.Curated),
                new GenreSourceDraft(child, AudioStorageRootRole.Secondary)
            ]);
            var unavailable = await new WindowsAudioSourceAvailability().FindUnavailableAsync([parent, child, offline], token);
            unavailable.Should().ContainSingle().Which.Should().Be(offline);
            var review = GenreChangePlanner.Prepare(Guid.NewGuid(), requested, await store.ReadChangeStateAsync(genre.Key, token))
                with { SourceAvailability = new GenreSourceAvailabilityCheck(DateTime.UtcNow, unavailable) };
            review.ReleasedSources.Should().ContainSingle().Which.Key.Should().Be(previous.Key);
            review.NestedAddedSources.Should().ContainSingle().Which.Path.Should().Be(child);
            await store.ApplyAsync(review, token);

            var repository = new AudioFileLocationRepository(factory);
            var effective = (await repository.LoadEnabledRootsAsync(token)).Where(root => root.GenreKey == genre.Key).ToArray();
            effective.Where(root => root.Role == AudioStorageRootRole.Curated).Should().HaveCount(2);
            effective.Select(root => root.Key).Should().OnlyHaveUniqueItems();
            var parentRoot = effective.Single(root => root.RootPath == parent);
            var childRoot = effective.Single(root => root.RootPath == child);
            parentRoot.NestedSourcePaths.Should().Equal(child);
            var scanner = new WindowsAudioFilesystemReader(new AudioFolderNameParser(), new AudioTrackFileNameParser());
            var parentScan = await scanner.ScanAsync(parentRoot, new(parentRoot.Key, AudioLocationScanScope.Root, []), token);
            parentScan.DiscLocations.Should().ContainSingle().Which.ObservedDiscIndex.Should().Be(123);
            parentScan.AudioFileLocations.Should().ContainSingle();
            var childScan = await scanner.ScanAsync(childRoot, new(childRoot.Key, AudioLocationScanScope.Root, []), token);
            childScan.DiscLocations.Should().ContainSingle().Which.ObservedDiscIndex.Should().Be(124);
            var absentRoot = effective.Single(root => root.RootPath == offline);
            absentRoot.IsUnavailable.Should().BeTrue();
            var absentScan = await scanner.ScanAsync(absentRoot, new(absentRoot.Key, AudioLocationScanScope.Root, []), token);
            absentScan.RootEnumerationSucceeded.Should().BeFalse();

            var committed = await new AudioStorageRootSynchronizer(factory).ReadCommittedBindingsAsync(token);
            committed.Single(binding => binding.Root.Key == previous.Key).IsEnabled.Should().BeFalse();
            await AudioSourceAdoptionStore.RecordOriginAsync(setup, token);
            var adopted = await new AudioSourceAdoptionStore(factory).AdoptAsync(Path.Combine(directory.FullName, "Pending NEW"), token);
            adopted.Bindings.Where(binding => binding.IsEnabled && binding.Root.GenreKey == genre.Key)
                .Select(binding => binding.Root.RootPath)
                .Should().BeEquivalentTo(new[] { parent, child, offline });
            adopted.Bindings.Should().ContainSingle(binding => binding.Root.Key == previous.Key && !binding.IsEnabled);
        }
        finally
        {
            await setup.Database.EnsureDeletedAsync(CancellationToken.None);
            directory.Delete(recursive: true);
        }
    }

    // Gives each retry a fresh context for the same disposable database.
    private sealed class TestFactory(DbContextOptions<CadenzaDbContext> options) : IDbContextFactory<CadenzaDbContext>
    {
        public CadenzaDbContext CreateDbContext() => new(options);
    }
}
