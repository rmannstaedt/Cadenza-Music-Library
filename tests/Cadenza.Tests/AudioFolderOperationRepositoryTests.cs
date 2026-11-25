using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Services;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;
using Cadenza.Infrastructure.Filesystem;
using Cadenza.Infrastructure.Persistence;

namespace Cadenza.Tests;

// Verifies journal commits and filesystem moves against SQL, including inventory drift during a batch.
public sealed class AudioFolderOperationRepositoryTests
{
    [Fact]
    public async Task Completing_journal_entry_atomically_reconciles_disc_owned_location_inventory()
    {
        var options = CreateOptions($"Cadenza_FolderJournal_{Guid.NewGuid():N}");
        var cancellationToken = TestContext.Current.CancellationToken;

        try
        {
            int discId;
            await using (var dbContext = new CadenzaDbContext(options))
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
            var originalRoot = new AudioStorageRoot("TestRoot", "TEST", @"C:\Audio", AudioStorageRootRole.Curated, 0);
            var remappedRoot = originalRoot with { RootPath = @"C:\Remapped" };
            await using (var reboundContext = new CadenzaDbContext(options))
            {
                var reboundRoot = await reboundContext.AudioStorageRoots.SingleAsync(
                    root => root.Key == "TestRoot", cancellationToken);
                reboundRoot.RootPath = remappedRoot.RootPath;
                reboundRoot.IsEnabled = false;
                await reboundContext.SaveChangesAsync(cancellationToken);
            }

            var reconcileAtWrongRoot = () => repository.CompleteEntryAndReconcileAsync(
                operationId, entryId, verifiedAt, recovered: true, cancellationToken);
            await reconcileAtWrongRoot.Should().ThrowAsync<AudioFolderReconciliationConflictException>();
            var started = (await repository.LoadIncompleteAsync(cancellationToken)).Should().ContainSingle().Which;
            var synchronizer = new AudioStorageRootSynchronizer(factory);
            await synchronizer.RestoreJournalBindingsAsync([remappedRoot], [started], cancellationToken);
            await reconcileAtWrongRoot.Should().ThrowAsync<AudioFolderReconciliationConflictException>();
            await synchronizer.RestoreJournalBindingsAsync([originalRoot], [started], cancellationToken);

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

            await using var verifyContext = new CadenzaDbContext(options);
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
            await using var dbContext = new CadenzaDbContext(options);
            await dbContext.Database.EnsureDeletedAsync(cancellationToken);
        }
    }

    [Fact]
    public async Task A_folder_changed_mid_batch_keeps_its_source_and_a_terminal_sql_journal()
    {
        var options = CreateOptions($"Cadenza_RenameRecheck_{Guid.NewGuid():N}");
        var directory = Directory.CreateTempSubdirectory("Cadenza-RenameRecheck-");
        var cancellationToken = TestContext.Current.CancellationToken;
        var root = new AudioStorageRoot("RenameFixture", "TEST", directory.FullName, AudioStorageRootRole.Curated, 0);

        try
        {
            await using (var setup = new CadenzaDbContext(options))
            {
                await setup.Database.EnsureCreatedAsync(cancellationToken);
                setup.AudioStorageRoots.Add(new AudioStorageRootEntity
                {
                    Key = root.Key, DisplayName = root.DisplayName, RootPath = root.RootPath, Role = root.Role
                });
                foreach (var index in new[] { 106, 107, 108 })
                {
                    setup.Discs.Add(new Disc { DiscIndex = index, Title = $"Fixture {index}" });
                    var folder = directory.CreateSubdirectory($"{index:D4} Album");
                    await File.WriteAllTextAsync(Path.Combine(folder.FullName, "01 Track.flac"), "initial", cancellationToken);
                }

                await setup.SaveChangesAsync(cancellationToken);
            }

            var factory = new TestDbContextFactory(options);
            var locations = new AudioFileLocationRepository(factory);
            var parser = new AudioFolderNameParser();
            var filesystem = new WindowsAudioFilesystemReader(parser, new AudioTrackFileNameParser());
            var request = new AudioLocationScanRequest(root.Key, AudioLocationScanScope.Root, []);
            var scan = await filesystem.ScanAsync(root, request, cancellationToken);
            await locations.ReconcileScanAsync(request, scan, root.RootPath, cancellationToken);
            var inspector = new WindowsAudioFolderTransformationInspector();
            var planning = new AudioFolderTransformationPlanningService(
                inspector, new AudioFolderTransformationPlanner(parser, new AudioFolderNameFormatter()));
            var snapshot = await locations.LoadSnapshotAsync(cancellationToken);
            var plan = await planning.CreatePlanAsync(
                snapshot, snapshot.DiscLocations.Select(folder => new AudioFolderTransformationSelection(
                    folder.RootKey, folder.RelativeFolderPath)).ToArray(),
                AudioFolderTransformationTarget.TrailingHash, cancellationToken);
            var changedFile = Path.Combine(root.RootPath, "0107 Album", "02 Added.flac");
            var journal = new AudioFolderOperationRepository(factory);
            var executor = new AudioFolderTransformationExecutionService(
                locations, planning, inspector, new ChangeSecondFolderAfterMove(changedFile),
                journal, TestAudioLocationOperationAdmission.Instance);

            var result = await executor.ExecuteAsync(
                plan, plan.Entries.Select(entry => entry.EntryId).ToArray(), cancellationToken);

            File.Exists(changedFile).Should().BeTrue();
            Directory.Exists(Path.Combine(root.RootPath, "Album #0107")).Should().BeFalse();
            var saved = await journal.LoadAsync(result.OperationId, cancellationToken);
            saved!.State.Should().Be(AudioFolderOperationState.Failed);
            saved.Entries.OrderBy(entry => entry.Sequence).Select(entry => entry.State).Should().Equal(
                AudioFolderOperationEntryState.Completed,
                AudioFolderOperationEntryState.Failed,
                AudioFolderOperationEntryState.NotStarted);
            (await journal.LoadIncompleteAsync(cancellationToken)).Should().BeEmpty();
            var verified = await locations.LoadSnapshotAsync(cancellationToken);
            verified.DiscLocations.OrderBy(folder => folder.ObservedDiscIndex).Select(folder => folder.RelativeFolderPath)
                .Should().Equal("Album #0106", "0107 Album", "0108 Album");
        }
        finally
        {
            directory.Delete(recursive: true);
            await using var cleanup = new CadenzaDbContext(options);
            await cleanup.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    // Simulates an external change while the first approved rename is being processed.
    private sealed class ChangeSecondFolderAfterMove(string changedFile) : IAudioFolderMutationAdapter
    {
        private readonly WindowsAudioFolderMutationAdapter inner = new();

        public async Task RenameAsync(string sourcePath, string targetPath, CancellationToken cancellationToken = default)
        {
            await inner.RenameAsync(sourcePath, targetPath, cancellationToken);
            if (Path.GetFileName(sourcePath) == "0106 Album")
            {
                await File.WriteAllTextAsync(changedFile, "changed after first move", cancellationToken);
            }
        }
    }

    private static DbContextOptions<CadenzaDbContext> CreateOptions(string databaseName) =>
        new DbContextOptionsBuilder<CadenzaDbContext>()
            .UseSqlServer(
                $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False")
            .Options;

    // Creates fresh EF contexts over the journal fixture for each persistence attempt.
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
