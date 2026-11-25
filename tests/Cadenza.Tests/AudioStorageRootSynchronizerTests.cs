using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Options;
using Cadenza.Domain.Enums;
using Cadenza.Infrastructure.Filesystem;
using Cadenza.Infrastructure.Persistence;

namespace Cadenza.Tests;

// Exercises committed root swaps, path handovers, and preservation of history in SQL.
public sealed class AudioStorageRootSynchronizerTests
{
    [Fact]
    public async Task Tier_handover_and_swap_are_atomic_and_preserve_disabled_history()
    {
        var databaseName = $"Cadenza_AudioRoots_{Guid.NewGuid():N}";
        var options = new DbContextOptionsBuilder<CadenzaDbContext>()
            .UseSqlServer(
                $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False")
            .Options;
        var token = TestContext.Current.CancellationToken;
        var synchronizer = new AudioStorageRootSynchronizer(new TestDbContextFactory(options));
        var prime = new AudioStorageRoot("ClassicalMusic", "MUSIC", @"C:\Workstation\A\CLASSICAL", AudioStorageRootRole.Curated, 0)
        { GenreKey = TrackGenre.Classical, LegacyFolderName = "CLASSICAL" };
        var secondary = new AudioStorageRoot("ClassicalMusicLessGood", "LESS GOOD", @"C:\Workstation\B\CLASSICAL", AudioStorageRootRole.Secondary, 1)
        { GenreKey = TrackGenre.Classical, LegacyFolderName = "CLASSICAL" };
        var oldScan = DateTime.UtcNow.AddDays(-1);

        await using var setup = new CadenzaDbContext(options);
        try
        {
            await setup.Database.EnsureCreatedAsync(token);
            await synchronizer.SynchronizeAsync([prime, secondary], token);
            var original = await setup.AudioStorageRoots.SingleAsync(root => root.Key == prime.Key, token);
            original.LastSuccessfulScanUtc = oldScan;
            setup.DiscFolderLocations.Add(new DiscFolderLocationEntity
            {
                AudioStorageRootId = original.Id,
                ObservedDiscIndex = 61,
                RelativeFolderPath = "0061 Album",
                RelativeFolderPathKey = AudioPathKey.Create("0061 Album"),
                NamingFormat = AudioFolderNamingFormat.Leading,
                Status = AudioLocationStatus.Known,
                LastVerifiedUtc = oldScan
            });
            await setup.SaveChangesAsync(token);

            await synchronizer.SynchronizeAsync([secondary with { RootPath = prime.RootPath }], token);
            var committed = await synchronizer.ReadCommittedBindingsAsync(token);
            var retained = committed.Single(binding => binding.Root.Key == prime.Key);
            retained.IsEnabled.Should().BeFalse();
            retained.Root.RootPath.Should().Be(prime.RootPath);
            retained.Root.LastSuccessfulScanUtc.Should().Be(oldScan);
            committed.Should().ContainSingle(binding => binding.IsEnabled)
                .Which.Root.Should().Be(secondary with { RootPath = prime.RootPath });
            var folder = await setup.DiscFolderLocations.AsNoTracking().SingleAsync(token);
            folder.AudioStorageRootId.Should().Be(original.Id);
            folder.Status.Should().Be(AudioLocationStatus.Known);
            folder.LastVerifiedUtc.Should().Be(oldScan);

            await synchronizer.SynchronizeAsync([prime, secondary], token);
            var swapped = new[] { prime with { RootPath = secondary.RootPath }, secondary with { RootPath = prime.RootPath } };
            await synchronizer.SynchronizeAsync(swapped, token);
            committed = await synchronizer.ReadCommittedBindingsAsync(token);
            committed.Where(binding => binding.IsEnabled).Select(binding => binding.Root).Should().BeEquivalentTo(swapped);
            (await setup.DiscFolderLocations.AsNoTracking().SingleAsync(token)).Status.Should().Be(AudioLocationStatus.Stale);

            await setup.Database.ExecuteSqlRawAsync(
                """
                ALTER TABLE dbo.AudioStorageRoots ADD CONSTRAINT CK_TestRejectBinding
                CHECK (RootPath <> N'C:\Workstation\Rejected\CLASSICAL');
                """, token);
            var attempt = () => synchronizer.SynchronizeAsync(
                [prime with { RootPath = @"C:\Workstation\Rejected\CLASSICAL" }], token);
            await attempt.Should().ThrowAsync<DbUpdateException>();
            committed = await synchronizer.ReadCommittedBindingsAsync(token);
            committed.Where(binding => binding.IsEnabled).Select(binding => binding.Root).Should().BeEquivalentTo(swapped);
        }
        finally
        {
            await setup.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Synchronize_updates_paths_and_enablement_by_stable_key_without_replacing_observations()
    {
        var databaseName = $"Cadenza_AudioRoots_{Guid.NewGuid():N}";
        var options = new DbContextOptionsBuilder<CadenzaDbContext>()
            .UseSqlServer(
                $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False")
            .Options;
        var cancellationToken = TestContext.Current.CancellationToken;

        try
        {
            int originalId;
            var successfulScan = new DateTime(2026, 7, 1, 12, 30, 0, DateTimeKind.Utc);
            await using (var dbContext = new CadenzaDbContext(options))
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);
                var existing = await dbContext.AudioStorageRoots
                    .SingleAsync(root => root.Key == "ClassicalMusic", cancellationToken);
                originalId = existing.Id;
                existing.IsEnabled = false;
                existing.LastSuccessfulScanUtc = successfulScan;
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            var configured = AudioGenreStorageCatalog.CreateConfiguredRoots(new AudioStorageOptions
            {
                CuratedBasePath = "C:\\Workstation\\MUSIC",
                SecondaryBasePath = "C:\\Workstation\\LESS GOOD",
                StagingBasePath = "C:\\Workstation\\CD-RIP"
            });
            var synchronizer = new AudioStorageRootSynchronizer(new TestDbContextFactory(options));

            await synchronizer.SynchronizeAsync(configured, cancellationToken);

            await using var verification = new CadenzaDbContext(options);
            var updated = await verification.AudioStorageRoots
                .SingleAsync(root => root.Key == "ClassicalMusic", cancellationToken);
            updated.Id.Should().Be(originalId);
            updated.RootPath.Should().Be("C:\\Workstation\\MUSIC\\CLASSICAL");
            updated.IsEnabled.Should().BeTrue();
            updated.LastSuccessfulScanUtc.Should().BeNull();

            var withoutSecondary = new AudioStorageOptions
            {
                CuratedBasePath = "C:\\Workstation\\MUSIC",
                SecondaryBasePath = string.Empty,
                StagingBasePath = "C:\\Workstation\\CD-RIP"
            };
            await synchronizer.SynchronizeAsync(
                AudioGenreStorageCatalog.CreateConfiguredRoots(withoutSecondary),
                cancellationToken);

            var secondary = await verification.AudioStorageRoots
                .SingleAsync(root => root.Key == "ClassicalMusicLessGood", cancellationToken);
            var secondaryId = secondary.Id;
            var secondaryPath = secondary.RootPath;
            secondary.IsEnabled.Should().BeFalse();

            await synchronizer.SynchronizeAsync(configured, cancellationToken);
            await verification.Entry(secondary).ReloadAsync(cancellationToken);
            secondary.Id.Should().Be(secondaryId);
            secondaryPath.Should().NotBeNullOrWhiteSpace();
            secondary.RootPath.Should().Be("C:\\Workstation\\LESS GOOD\\CLASSICAL");
            secondary.IsEnabled.Should().BeTrue();

            updated.LastSuccessfulScanUtc = successfulScan;
            await verification.SaveChangesAsync(cancellationToken);
            await synchronizer.SynchronizeAsync([], cancellationToken);
            await verification.Entry(updated).ReloadAsync(cancellationToken);
            await verification.Entry(secondary).ReloadAsync(cancellationToken);
            updated.IsEnabled.Should().BeFalse();
            secondary.IsEnabled.Should().BeFalse();
            updated.RootPath.Should().Be("C:\\Workstation\\MUSIC\\CLASSICAL");
            secondary.RootPath.Should().Be("C:\\Workstation\\LESS GOOD\\CLASSICAL");
            await synchronizer.SynchronizeAsync(configured, cancellationToken);
            await verification.Entry(updated).ReloadAsync(cancellationToken);
            updated.IsEnabled.Should().BeTrue();
            updated.LastSuccessfulScanUtc.Should().Be(successfulScan);
        }
        finally
        {
            await using var cleanup = new CadenzaDbContext(options);
            await cleanup.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    // Creates isolated binding and verification contexts over the same disposable catalog.
    private sealed class TestDbContextFactory(DbContextOptions<CadenzaDbContext> options)
        : IDbContextFactory<CadenzaDbContext>
    {
        public CadenzaDbContext CreateDbContext() => new(options);

        public ValueTask<CadenzaDbContext> CreateDbContextAsync(
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(CreateDbContext());
    }
}
