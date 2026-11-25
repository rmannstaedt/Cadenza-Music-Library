using FluentAssertions;
using Microsoft.Extensions.Options;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Models;
using Cadenza.Application.Options;
using Cadenza.Application.Services;
using Cadenza.Application.Filesystem;
using Cadenza.Domain.Entities;

namespace Cadenza.Tests;

// Checks how startup orders migration, pending-folder recovery, root synchronization, and optional seed import.
public sealed class CadenzaInitializerTests
{
    [Fact]
    public async Task Empty_catalog_prompts_for_import_file_and_imports_selected_file()
    {
        var repository = new FakeDiscRepository();
        var backupService = new FakeCadenzaBackupService();
        var selectedPath = Path.Combine("C:", "Import", "music.cadenza.json");
        var pathProvider = new FakeStartupImportFilePathProvider(selectedPath);
        var initializer = CreateInitializer(repository, backupService, pathProvider);

        await initializer.InitializeAsync(TestContext.Current.CancellationToken);

        pathProvider.PromptCount.Should().Be(1);
        backupService.ReplacedImportFilePaths.Should().ContainSingle().Which.Should().Be(selectedPath);
        repository.AddedDiscs.Should().BeEmpty();
    }

    [Fact]
    public async Task Empty_catalog_cancel_starts_without_importing()
    {
        var repository = new FakeDiscRepository();
        var backupService = new FakeCadenzaBackupService();
        var pathProvider = new FakeStartupImportFilePathProvider(null);
        var initializer = CreateInitializer(repository, backupService, pathProvider);

        await initializer.InitializeAsync(TestContext.Current.CancellationToken);

        pathProvider.PromptCount.Should().Be(1);
        backupService.ReplacedImportFilePaths.Should().BeEmpty();
        repository.AddedDiscs.Should().BeEmpty();
    }

    [Fact]
    public async Task Existing_catalog_does_not_prompt_for_csv()
    {
        var repository = new FakeDiscRepository { HasAnyResult = true };
        var backupService = new FakeCadenzaBackupService();
        var pathProvider = new FakeStartupImportFilePathProvider(Path.Combine("C:", "Import", "music.cadenza.json"));
        var initializer = CreateInitializer(repository, backupService, pathProvider);

        await initializer.InitializeAsync(TestContext.Current.CancellationToken);

        pathProvider.PromptCount.Should().Be(0);
        backupService.ReplacedImportFilePaths.Should().BeEmpty();
        repository.AddedDiscs.Should().BeEmpty();
    }

    [Fact]
    public async Task Replacement_import_prompts_for_import_file()
    {
        var repository = new FakeDiscRepository { HasAnyResult = true };
        var backupService = new FakeCadenzaBackupService();
        var pathProvider = new FakeStartupImportFilePathProvider(Path.Combine("C:", "Import", "music.csv"));
        var options = new CadenzaImportOptions
        {
            ReplaceDatabaseFromCsvOnStartup = true
        };
        var initializer = CreateInitializer(repository, backupService, pathProvider, options);

        await initializer.InitializeAsync(TestContext.Current.CancellationToken);

        pathProvider.PromptCount.Should().Be(1);
        backupService.ReplacedImportFilePaths.Should().ContainSingle().Which.Should().Be(Path.Combine("C:", "Import", "music.csv"));
        repository.ReplacedDiscs.Should().BeEmpty();
        repository.AddedDiscs.Should().BeEmpty();
    }

    [Fact]
    public async Task Startup_recovers_incomplete_folder_journals_after_migration()
    {
        var repository = new FakeDiscRepository { HasAnyResult = true };
        var executionService = new FakeTransformationExecutionService();
        var initializer = CreateInitializer(
            repository,
            new FakeCadenzaBackupService(),
            new FakeStartupImportFilePathProvider(null),
            executionService: executionService);

        await initializer.InitializeAsync(TestContext.Current.CancellationToken);

        executionService.RecoveryCalls.Should().Be(1);
    }

    [Fact]
    public async Task Startup_preserves_browsing_but_defers_root_changes_and_import_while_recovery_is_blocked()
    {
        var events = new List<string>();
        var importPath = new FakeStartupImportFilePathProvider("pending.csv");
        var recovery = new FakeTransformationExecutionService(events)
        {
            Results =
            [
                new AudioFolderTransformationExecutionResult(Guid.NewGuid(), AudioFolderOperationState.Interrupted,
                    [], "Original root is unavailable")
            ]
        };
        var initializer = new CadenzaInitializer(
            new FakeMusicDatabaseMigrator(events),
            new FakeDiscRepository(),
            new CadenzaBackupOperations(new FakeCadenzaBackupService(), TestAudioLocationOperationAdmission.Instance),
            importPath,
            Options.Create(new CadenzaImportOptions { ReplaceDatabaseFromCsvOnStartup = true }),
            TestAudioLocationOperationAdmission.Instance,
            recovery,
            new FakeAudioStorageRootSynchronizer(events),
            Options.Create(new AudioStorageOptions()));

        var outcome = await initializer.InitializeAsync(TestContext.Current.CancellationToken);

        events.Should().Equal("migrate", "recover");
        importPath.PromptCount.Should().Be(0);
        outcome.Storage!.FailureMessage.Should().Contain("interrupted folder operation");
    }

    [Fact]
    public async Task Startup_recovers_with_persisted_bindings_before_synchronizing_workstation_roots()
    {
        var events = new List<string>();
        var synchronizer = new FakeAudioStorageRootSynchronizer(events);
        var initializer = new CadenzaInitializer(
            new FakeMusicDatabaseMigrator(events),
            new FakeDiscRepository { HasAnyResult = true },
            new CadenzaBackupOperations(new FakeCadenzaBackupService(), TestAudioLocationOperationAdmission.Instance),
            new FakeStartupImportFilePathProvider(null),
            Options.Create(new CadenzaImportOptions()),
            TestAudioLocationOperationAdmission.Instance,
            new FakeTransformationExecutionService(events),
            synchronizer,
            Options.Create(new AudioStorageOptions
            {
                CuratedBasePath = "C:\\Audio\\MUSIC",
                SecondaryBasePath = "C:\\Audio\\LESS GOOD",
                StagingBasePath = "C:\\Audio\\CD-RIP"
            }));

        var outcome = await initializer.InitializeAsync(TestContext.Current.CancellationToken);

        events.Should().Equal("migrate", "recover", "synchronize");
        synchronizer.Roots.Should().NotBeEmpty();
        synchronizer.Roots.Should().OnlyContain(root => Path.IsPathFullyQualified(root.RootPath));
        outcome.Storage!.EffectiveRoots.Should().BeEquivalentTo(synchronizer.Roots);
        outcome.Storage.FailureMessage.Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_storage_write_failure_preserves_catalog_startup_with_only_verified_roots(bool failRead)
    {
        var repository = new FakeDiscRepository { HasAnyResult = true };
        var current = new AudioStorageRoot("ClassicalCdRip", "INCOMING",
            @"D:\Committed\CLASSICAL", AudioStorageRootRole.Staging, 2);
        var synchronizer = new FakeAudioStorageRootSynchronizer([])
        {
            ExistingRoots = [current],
            ApplyException = new InvalidOperationException("Test blocked the storage update."),
            ReadException = failRead ? new InvalidOperationException("Test blocked the root read.") : null
        };
        var initializer = new CadenzaInitializer(
            new FakeMusicDatabaseMigrator(),
            repository,
            new CadenzaBackupOperations(new FakeCadenzaBackupService(), TestAudioLocationOperationAdmission.Instance),
            new FakeStartupImportFilePathProvider(null),
            Options.Create(new CadenzaImportOptions()),
            TestAudioLocationOperationAdmission.Instance,
            audioStorageRootSynchronizer: synchronizer,
            audioStorageOptions: Options.Create(new AudioStorageOptions { StagingBasePath = @"E:\Requested" }));

        var outcome = (await initializer.InitializeAsync(TestContext.Current.CancellationToken)).Storage;

        outcome!.FailureMessage.Should().Contain("Test blocked the storage update.");
        outcome.Requested.StagingBasePath.Should().Be(@"E:\Requested");
        if (failRead)
        {
            outcome.CommittedBindings.Should().BeNull();
            outcome.EffectiveRoots.Should().BeEmpty();
            outcome.EffectiveStagingBasePath.Should().BeNull();
            outcome.FailureMessage.Should().Contain("Test blocked the root read.");
        }
        else
        {
            outcome.EffectiveRoots.Should().Equal(current);
            outcome.EffectiveStagingBasePath.Should().Be(@"D:\Committed");
        }
    }

    private static CadenzaInitializer CreateInitializer(
        FakeDiscRepository repository,
        FakeCadenzaBackupService backupService,
        FakeStartupImportFilePathProvider pathProvider,
        CadenzaImportOptions? options = null,
        IAudioFolderTransformationExecutionService? executionService = null)
    {
        return new CadenzaInitializer(
            new FakeMusicDatabaseMigrator(),
            repository,
            new CadenzaBackupOperations(backupService, TestAudioLocationOperationAdmission.Instance),
            pathProvider,
            Options.Create(options ?? new CadenzaImportOptions()),
            TestAudioLocationOperationAdmission.Instance,
            executionService);
    }

    // Provides chosen recovery outcomes and records the initializer's recovery calls.
    private sealed class FakeTransformationExecutionService : IAudioFolderTransformationExecutionService
    {
        public Task<IReadOnlyCollection<AudioFolderRecoveryIssue>> ReadRecoveryIssuesAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyCollection<AudioFolderRecoveryIssue>>([]);

        private readonly List<string>? events;

        public FakeTransformationExecutionService(List<string>? events = null)
        {
            this.events = events;
        }

        public int RecoveryCalls { get; private set; }
        public IReadOnlyCollection<AudioFolderTransformationExecutionResult> Results { get; init; } = [];

        public Task<AudioFolderTransformationExecutionResult> ExecuteAsync(
            AudioFolderTransformationPlan plan,
            IReadOnlyCollection<string> approvedEntryIds,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<AudioFolderTransformationPlan> CreateReversePlanAsync(
            Guid operationId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyCollection<AudioFolderTransformationExecutionResult>> RecoverIncompleteAsync(
            CancellationToken cancellationToken = default)
        {
            RecoveryCalls++;
            events?.Add("recover");
            return Task.FromResult(Results);
        }
    }

    // Records when migration is requested so startup sequencing can be asserted.
    private sealed class FakeMusicDatabaseMigrator : IMusicDatabaseMigrator
    {
        private readonly List<string>? events;

        public FakeMusicDatabaseMigrator(List<string>? events = null)
        {
            this.events = events;
        }

        public Task MigrateAsync(CancellationToken cancellationToken = default)
        {
            events?.Add("migrate");
            return Task.CompletedTask;
        }
    }

    // Captures requested, restored, and committed storage bindings while recording initialization order.
    private sealed class FakeAudioStorageRootSynchronizer(List<string> events)
        : IAudioStorageRootSynchronizer
    {
        public Task RestoreJournalBindingsAsync(
            IReadOnlyCollection<AudioStorageRoot> configuredRoots,
            IReadOnlyCollection<AudioFolderOperationJournal> operations,
            CancellationToken cancellationToken = default) => Task.CompletedTask;

        public IReadOnlyCollection<AudioStorageRoot> Roots { get; private set; } = [];

        public IReadOnlyCollection<AudioStorageRoot> ExistingRoots { get; init; } = [];

        public Exception? ApplyException { get; init; }

        public Exception? ReadException { get; init; }

        public Task<IReadOnlyList<AudioStorageBinding>> ReadCommittedBindingsAsync(
            CancellationToken cancellationToken = default)
        {
            if (ReadException is not null)
            {
                return Task.FromException<IReadOnlyList<AudioStorageBinding>>(ReadException);
            }

            var committed = ApplyException is null ? Roots : ExistingRoots;
            return Task.FromResult<IReadOnlyList<AudioStorageBinding>>(
                committed.Select(root => new AudioStorageBinding(root, true)).ToArray());
        }

        public Task SynchronizeAsync(
            IReadOnlyCollection<AudioStorageRoot> configuredRoots,
            CancellationToken cancellationToken = default)
        {
            events.Add("synchronize");
            if (ApplyException is not null)
            {
                return Task.FromException(ApplyException);
            }

            Roots = configuredRoots;
            return Task.CompletedTask;
        }
    }

    // Supplies a chosen import path or cancellation and counts any unexpected prompts.
    private sealed class FakeStartupImportFilePathProvider(string? path) : IStartupImportFilePathProvider
    {
        public int PromptCount { get; private set; }

        public Task<string?> SelectImportFilePathAsync(CancellationToken cancellationToken = default)
        {
            PromptCount++;
            return Task.FromResult(path);
        }
    }

    // Records replacement requests and returns lightweight acceptance results without touching the catalog.
    private sealed class FakeCadenzaBackupService : ICadenzaBackupService
    {
        public List<string> ReplacedImportFilePaths { get; } = new();

        public Task ExportAsync(string filePath, CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task<CadenzaReplacementPreview> PrepareReplacementAsync(
            string filePath, CancellationToken cancellationToken = default) =>
            Task.FromResult<CadenzaReplacementPreview>(new Preview(filePath));

        public Task<CadenzaReplacementResult> ApplyReplacementAsync(
            CadenzaReplacementPreview preview, CancellationToken cancellationToken = default)
        {
            ReplacedImportFilePaths.Add(((Preview)preview).Path);
            return Task.FromResult(new CadenzaReplacementResult(0, 0, []));
        }

        // Carries the requested path through the fixture's two-phase replacement contract.
        private sealed record Preview(string Path) : CadenzaReplacementPreview(0, 0, []);

        public Task<CadenzaIncrementalImportApproval> PrepareIncrementalImportAsync(
            string filePath,
            Guid operationId,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<CadenzaIncrementalImportApproval?> ReviewLegacyImportMatchesAsync(
            CadenzaIncrementalImportApproval preview,
            IReadOnlyCollection<CadenzaLegacyImportMatch> matches,
            Guid operationId,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<CadenzaIncrementalImportOutcome> ApplyIncrementalImportAsync(
            CadenzaIncrementalImportApproval approval,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    // Represents the catalog's seeded or empty state and captures any import graphs sent to persistence.
    private sealed class FakeDiscRepository : IDiscRepository
    {
        public bool HasAnyResult { get; init; }

        public List<Disc> AddedDiscs { get; } = new();

        public List<Disc> ReplacedDiscs { get; } = new();

        public Task<bool> HasAnyAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(HasAnyResult);
        }

        public Task AddRangeAsync(IEnumerable<Disc> discs, CancellationToken cancellationToken = default)
        {
            AddedDiscs.AddRange(discs);
            return Task.CompletedTask;
        }

        public Task ReplaceAllAsync(IEnumerable<Disc> discs, CancellationToken cancellationToken = default)
        {
            ReplacedDiscs.AddRange(discs);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyCollection<Disc>> GetDiscsWithTracksAsync(
            string? genreFilter,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyCollection<Disc>>(Array.Empty<Disc>());
        }

        public Task<Disc?> GetDiscWithTracksByIdAsync(
            int discId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<Disc?>(null);
        }

        public Task<bool> DiscIndexExistsAsync(
            int discIndex,
            int? excludingDiscId = null,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(false);
        }

        public Task<int> AllocateNextDiscIndexAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(1);
        }

        public Task DeleteTracksAndDiscsAsync(
            IReadOnlyCollection<int> trackIds,
            IReadOnlyCollection<int> discIds,
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task<Disc> AddDiscAsync(Disc disc, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(disc);
        }

        public Task<Track> AddTrackAsync(
            int discId,
            Track track,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(track);
        }

        public Task<Track> UpdateDiscAndAddTrackAsync(
            Disc disc,
            Track track,
            CancellationToken cancellationToken = default,
            bool allowLocationChanges = false)
        {
            return Task.FromResult(track);
        }

        public Task<Track> UpdateTrackAsync(
            int discId,
            Track track,
            CancellationToken cancellationToken = default,
            bool applyGenre = true)
        {
            return Task.FromResult(track);
        }

        public Task UpdateDiscAsync(
            Disc disc,
            CancellationToken cancellationToken = default,
            bool allowLocationChanges = false,
            IReadOnlyCollection<int>? genreTrackIds = null)
        {
            return Task.CompletedTask;
        }

        public Task<IReadOnlyCollection<SavedTrackIdentity>> UpdateDiscsAndTracksAsync(
            IReadOnlyCollection<Disc> discsToUpdate,
            IReadOnlyCollection<Track> tracks,
            Disc? discToCreate,
            CancellationToken cancellationToken = default,
            bool allowLocationChanges = false,
            bool applyGenre = true)
        {
            return Task.FromResult<IReadOnlyCollection<SavedTrackIdentity>>(Array.Empty<SavedTrackIdentity>());
        }
    }
}
