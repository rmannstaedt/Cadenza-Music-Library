using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Domain.Entities;
using MusicLibrary.Domain.Enums;
using MusicLibrary.Infrastructure.Persistence;

namespace MusicLibrary.Tests;

public sealed class AudioFolderOperationRepositoryTests
{
    [Fact]
    public async Task Completing_journal_entry_atomically_reconciles_disc_owned_location_inventory()
    {
        var options = CreateOptions($"MusicLibrary_FolderJournal_{Guid.NewGuid():N}");
        var cancellationToken = TestContext.Current.CancellationToken;

        try
        {
            int discId;
            await using (var dbContext = new MusicLibraryDbContext(options))
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);
                var disc = new Disc
                {
                    DiscIndex = 106,
                    Title = "Album",
                    Label = "Label",
                    Quality = DiscQuality.Good
                };
                dbContext.Discs.Add(disc);
                dbContext.AudioStorageRoots.Add(new AudioStorageRootEntity
                {
                    Key = "TestRoot",
                    DisplayName = "TEST",
                    RootPath = @"C:\Audio",
                    Role = AudioStorageRootRole.Curated,
                    PreferencePriority = 0,
                    IsEnabled = true
                });
                await dbContext.SaveChangesAsync(cancellationToken);
                discId = disc.Id;
            }

            var factory = new TestDbContextFactory(options);
            var locationRepository = new AudioFileLocationRepository(factory);
            var sourceRelativePath = Path.Combine("Composer", "0106 Album");
            var targetRelativePath = Path.Combine("Composer", "Album #0106");
            var now = DateTime.UtcNow;
            var observation = new AudioDiscLocationObservation(
                "TestRoot",
                sourceRelativePath,
                106,
                null,
                AudioFolderNamingFormat.Leading,
                AudioLocationStatus.Known,
                discId,
                now,
                now);
            await locationRepository.ReconcileScanAsync(
                new AudioLocationScanRequest("TestRoot", AudioLocationScanScope.Root, []),
                new AudioLocationScanResult(
                    "TestRoot",
                    now,
                    now,
                    true,
                    [observation],
                    [new AudioFileLocationObservation(
                        observation,
                        "01 Track.flac",
                        1,
                        AudioLocationStatus.Known,
                        now,
                        now)],
                    []),
                cancellationToken);

            var operationId = Guid.NewGuid();
            var entryId = "journal-entry";
            var journal = new AudioFolderOperationJournal(
                operationId,
                Guid.NewGuid(),
                null,
                AudioFolderTransformationTarget.TrailingHash,
                AudioFolderOperationState.Prepared,
                now,
                null,
                null,
                null,
                [new AudioFolderOperationJournalEntry(
                    entryId,
                    0,
                    "TestRoot",
                    discId,
                    106,
                    sourceRelativePath,
                    targetRelativePath,
                    Path.Combine("C:\\Audio", sourceRelativePath),
                    Path.Combine("C:\\Audio", targetRelativePath),
                    AudioFolderNamingFormat.TrailingHash,
                    "fingerprint",
                    ["01 Track.flac"],
                    AudioFolderOperationEntryState.Pending)]);
            var repository = new AudioFolderOperationRepository(factory);
            await repository.CreateAsync(journal, cancellationToken);
            await repository.SetOperationStateAsync(
                operationId,
                AudioFolderOperationState.Running,
                now.AddSeconds(1),
                cancellationToken: cancellationToken);
            await repository.SetEntryStateAsync(
                operationId,
                entryId,
                AudioFolderOperationEntryState.Started,
                now.AddSeconds(1),
                cancellationToken: cancellationToken);

            var verifiedAt = now.AddSeconds(2);
            await repository.CompleteEntryAndReconcileAsync(
                operationId,
                entryId,
                verifiedAt,
                recovered: true,
                cancellationToken);
            await repository.SetOperationStateAsync(
                operationId,
                AudioFolderOperationState.Completed,
                verifiedAt,
                cancellationToken: cancellationToken);

            var loaded = await repository.LoadAsync(operationId, cancellationToken);
            loaded.Should().NotBeNull();
            loaded!.State.Should().Be(AudioFolderOperationState.Completed);
            loaded.Entries.Should().ContainSingle(entry =>
                entry.State == AudioFolderOperationEntryState.Completed
                && entry.Recovered
                && entry.PhysicalFilePaths.SequenceEqual(new[] { "01 Track.flac" }));

            await using var verifyContext = new MusicLibraryDbContext(options);
            var location = await verifyContext.DiscFolderLocations.SingleAsync(cancellationToken);
            location.RelativeFolderPath.Should().Be(targetRelativePath);
            location.NamingFormat.Should().Be(AudioFolderNamingFormat.TrailingHash);
            location.Status.Should().Be(AudioLocationStatus.Known);
            location.LastVerifiedUtc.Should().Be(verifiedAt);
            var file = await verifyContext.AudioFileLocations.SingleAsync(cancellationToken);
            file.Status.Should().Be(AudioLocationStatus.Known);
            file.LastVerifiedUtc.Should().Be(verifiedAt);
        }
        finally
        {
            await using var dbContext = new MusicLibraryDbContext(options);
            await dbContext.Database.EnsureDeletedAsync(cancellationToken);
        }
    }

    private static DbContextOptions<MusicLibraryDbContext> CreateOptions(string databaseName) =>
        new DbContextOptionsBuilder<MusicLibraryDbContext>()
            .UseSqlServer(
                $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False")
            .Options;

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
}
