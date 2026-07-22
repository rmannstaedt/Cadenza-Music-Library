using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Application.Options;
using MusicLibrary.Infrastructure.Persistence;

namespace MusicLibrary.Tests;

public sealed class AudioStorageRootSynchronizerTests
{
    [Fact]
    public async Task Synchronize_updates_physical_paths_by_stable_key_without_replacing_local_state()
    {
        var databaseName = $"MusicLibrary_AudioRoots_{Guid.NewGuid():N}";
        var options = new DbContextOptionsBuilder<MusicLibraryDbContext>()
            .UseSqlServer(
                $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False")
            .Options;
        var cancellationToken = TestContext.Current.CancellationToken;

        try
        {
            int originalId;
            var successfulScan = new DateTime(2026, 7, 1, 12, 30, 0, DateTimeKind.Utc);
            await using (var dbContext = new MusicLibraryDbContext(options))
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

            await using var verification = new MusicLibraryDbContext(options);
            var updated = await verification.AudioStorageRoots
                .SingleAsync(root => root.Key == "ClassicalMusic", cancellationToken);
            updated.Id.Should().Be(originalId);
            updated.RootPath.Should().Be("C:\\Workstation\\MUSIC\\CLASSICAL");
            updated.IsEnabled.Should().BeFalse();
            updated.LastSuccessfulScanUtc.Should().Be(successfulScan);
        }
        finally
        {
            await using var cleanup = new MusicLibraryDbContext(options);
            await cleanup.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    private sealed class TestDbContextFactory(DbContextOptions<MusicLibraryDbContext> options)
        : IDbContextFactory<MusicLibraryDbContext>
    {
        public MusicLibraryDbContext CreateDbContext() => new(options);

        public ValueTask<MusicLibraryDbContext> CreateDbContextAsync(
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(CreateDbContext());
    }
}
