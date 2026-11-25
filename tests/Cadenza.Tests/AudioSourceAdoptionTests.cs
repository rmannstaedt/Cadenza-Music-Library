using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Options;
using Cadenza.Application.Services;
using Cadenza.Infrastructure.Persistence;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Cadenza.Tests;

// Verifies one-time path adoption using disposable catalogs at the supported upgrade boundaries.
public sealed class AudioSourceAdoptionTests
{
    [Fact]
    public async Task Upgrade_keeps_committed_root_identity_and_adopts_only_the_effective_intake()
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = new CatalogFixture();
        await using var db = fixture.CreateDbContext();
        await db.GetService<IMigrator>().MigrateAsync("20261125004216_AddMusicIndexTrackPositions", token);
        await new AudioStorageRootSynchronizer(fixture).SynchronizeAsync(AudioGenreStorageCatalog.CreateConfiguredRoots(new AudioStorageOptions
        {
            CuratedBasePath = @"D:\SavedPrime", StagingBasePath = @"D:\SavedNew", SecondaryBasePath = string.Empty
        }), token);
        var old = await db.AudioStorageRoots.AsNoTracking().OrderBy(root => root.Id).Select(root =>
            new { root.Id, root.Key, root.Role, root.RootPath, root.IsEnabled }).ToArrayAsync(token);
        (await AudioSourceAdoptionStore.RecordOriginAsync(db, token)).Should().BeFalse();
        await db.Database.MigrateAsync(token);

        var service = new AudioSourceAdoptionStore(fixture);
        var result = await service.AdoptAsync(@"D:\PendingNew", token);
        result.Review.Should().BeNull();
        var added = result.Bindings.Should().ContainSingle(binding => binding.Root.GenreKey == null).Which;
        added.IsEnabled.Should().BeTrue();
        added.Root.Role.Should().Be(AudioStorageRootRole.Staging);
        added.Root.RootPath.Should().Be(@"D:\SavedNew\-incoming-");
        (await service.AdoptAsync(@"D:\OtherPendingNew", token)).Bindings.Should().BeEquivalentTo(result.Bindings);
        var oldIds = old.Select(root => root.Id).ToArray();
        (await db.AudioStorageRoots.AsNoTracking().Where(root => oldIds.Contains(root.Id)).OrderBy(root => root.Id)
            .Select(root => new { root.Id, root.Key, root.Role, root.RootPath, root.IsEnabled }).ToArrayAsync(token)).Should().Equal(old);
    }

    [Fact]
    public async Task Fresh_catalog_origin_survives_retry_and_inactive_seeds_remain_inactive()
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = new CatalogFixture();
        await using var db = fixture.CreateDbContext();
        await db.GetService<IRelationalDatabaseCreator>().CreateAsync(token);
        (await AudioSourceAdoptionStore.RecordOriginAsync(db, token)).Should().BeTrue();
        await db.Database.MigrateAsync(token);
        (await AudioSourceAdoptionStore.RecordOriginAsync(db, token)).Should().BeTrue();
        await AudioSourceAdoptionStore.CompleteFreshCatalogAsync(db, token);

        var result = await new AudioSourceAdoptionStore(fixture).AdoptAsync(@"F:\CD-RIP", token);
        (await db.Genres.CountAsync(token)).Should().Be(18);
        result.Bindings.Should().OnlyContain(binding => !binding.IsEnabled);
        result.Review.Should().BeNull();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Independent_intake_uses_reviewed_ownership_and_empty_setting_leaves_it_disabled(bool hasSetting, bool conflict)
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = new CatalogFixture();
        await using var db = fixture.CreateDbContext();
        await db.Database.MigrateAsync(token);
        await db.AudioStorageRoots.Where(root => root.Role == AudioStorageRootRole.Staging)
            .ExecuteUpdateAsync(update => update.SetProperty(root => root.IsEnabled, false), token);
        var stagingRoots = db.AudioStorageRoots.Where(root => root.Role == AudioStorageRootRole.Staging).Select(root => root.Id);
        await db.GenreSourceBindings.Where(binding => stagingRoots.Contains(binding.AudioStorageRootId))
            .ExecuteUpdateAsync(update => update.SetProperty(binding => binding.LegacyFolderName, (string?)null), token);
        const string basePath = @"D:\Independent";
        const string intake = @"D:\Independent\-incoming-";
        if (conflict)
        {
            db.AudioStorageRoots.Add(new AudioStorageRootEntity
            {
                Key = "prime-existing-owner", DisplayName = "PRIME", Role = AudioStorageRootRole.Curated, RootPath = intake
            });
            await db.SaveChangesAsync(token);
        }

        await AudioSourceAdoptionStore.RecordOriginAsync(db, token);
        var store = new AudioSourceAdoptionStore(fixture);
        var result = await store.AdoptAsync(hasSetting ? basePath : string.Empty, token);
        var matching = result.Bindings.Where(binding => binding.IsEnabled && binding.Root.RootPath == intake).ToArray();
        if (!hasSetting)
        {
            matching.Should().BeEmpty();
            result.Review.Should().BeNull();
            return;
        }

        matching.Should().ContainSingle().Which.Root.Role.Should().Be(conflict ? AudioStorageRootRole.Curated : AudioStorageRootRole.Staging);
        if (!conflict)
        {
            result.Review.Should().BeNull();
            return;
        }

        result.Review!.Message.Should().Contain("PRIME");
        var genreStore = new GenreStore(fixture);
        var request = new GenreChangeRequest(null, Sources: [new GenreSourceDraft(intake, AudioStorageRootRole.Staging)]);
        var change = GenreChangePlanner.Prepare(Guid.NewGuid(), request, await genreStore.ReadChangeStateAsync(null, token));
        change.ReleasedSources.Should().ContainSingle().Which.Key.Should().Be("prime-existing-owner");
        await genreStore.ApplyAsync(change, token);
        await genreStore.ApplyAsync(change, token);
        var reviewed = await store.AdoptAsync(basePath, token);
        reviewed.Review.Should().BeNull();
        reviewed.Bindings.Should().Contain(binding => binding.Root.Key == "prime-existing-owner" && !binding.IsEnabled);
        reviewed.Bindings.Should().ContainSingle(binding => binding.IsEnabled && binding.Root.RootPath == intake)
            .Which.Root.Role.Should().Be(AudioStorageRootRole.Staging);
    }

    // Creates and removes a unique local catalog for each source adoption scenario.
    private sealed class CatalogFixture : IDbContextFactory<CadenzaDbContext>, IAsyncDisposable
    {
        private readonly DbContextOptions<CadenzaDbContext> options = new DbContextOptionsBuilder<CadenzaDbContext>()
            .UseSqlServer($@"Server=(localdb)\MSSQLLocalDB;Database=Cadenza_SourceAdoption_{Guid.NewGuid():N};Trusted_Connection=True;Encrypt=False")
            .Options;

        public CadenzaDbContext CreateDbContext() => new(options);

        public async ValueTask DisposeAsync()
        {
            await using var db = CreateDbContext();
            await db.Database.EnsureDeletedAsync();
        }
    }
}
