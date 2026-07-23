using FluentAssertions;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Application.Services;
using MusicLibrary.Infrastructure.Filesystem;

namespace MusicLibrary.Tests;

public sealed class AudioFolderTransformationExecutionServiceTests
{
    [Fact]
    public async Task Approved_folder_is_renamed_verified_and_reconciled()
    {
        await using var harness = await TransformationHarness.CreateAsync(106);
        var plan = await harness.CreatePlanAsync(AudioFolderTransformationTarget.TrailingHash);

        var result = await harness.Service.ExecuteAsync(
            plan,
            [plan.Entries.Single().EntryId],
            TestContext.Current.CancellationToken);

        result.State.Should().Be(AudioFolderOperationState.Completed);
        Directory.Exists(harness.PathFor("Composer", "0106 Album")).Should().BeFalse();
        Directory.Exists(harness.PathFor("Composer", "Album #0106")).Should().BeTrue();
        harness.Repository.Current.DiscLocations.Should().ContainSingle(location =>
            location.RelativeFolderPath == Path.Combine("Composer", "Album #0106")
            && location.NamingFormat == AudioFolderNamingFormat.TrailingHash
            && location.Status == AudioLocationStatus.Known);
        harness.Repository.Current.AudioFileLocations.Should().ContainSingle(file =>
            file.DiscLocation.RelativeFolderPath == Path.Combine("Composer", "Album #0106")
            && file.Status == AudioLocationStatus.Known);
    }

    [Fact]
    public async Task Changed_inventory_after_preview_fails_whole_batch_before_any_rename()
    {
        await using var harness = await TransformationHarness.CreateAsync(106, 107);
        var plan = await harness.CreatePlanAsync(AudioFolderTransformationTarget.TrailingHash);
        await File.WriteAllTextAsync(
            harness.PathFor("Composer", "0107 Album", "02 Added after preview.flac"),
            "changed",
            TestContext.Current.CancellationToken);

        var result = await harness.Service.ExecuteAsync(
            plan,
            plan.Entries.Select(entry => entry.EntryId).ToArray(),
            TestContext.Current.CancellationToken);

        result.State.Should().Be(AudioFolderOperationState.Failed);
        result.Entries.Should().Contain(entry =>
            entry.State == AudioFolderOperationEntryState.Failed
            && entry.Message.Contains("inventory", StringComparison.OrdinalIgnoreCase));
        result.Entries.Should().Contain(entry => entry.State == AudioFolderOperationEntryState.NotStarted);
        Directory.Exists(harness.PathFor("Composer", "0106 Album")).Should().BeTrue();
        Directory.Exists(harness.PathFor("Composer", "0107 Album")).Should().BeTrue();
    }

    [Fact]
    public async Task Target_collision_introduced_after_preview_fails_before_any_rename()
    {
        await using var harness = await TransformationHarness.CreateAsync(106);
        var plan = await harness.CreatePlanAsync(AudioFolderTransformationTarget.TrailingHash);
        Directory.CreateDirectory(harness.PathFor("Composer", "Album #0106"));

        var result = await harness.Service.ExecuteAsync(
            plan,
            [plan.Entries.Single().EntryId],
            TestContext.Current.CancellationToken);

        result.State.Should().Be(AudioFolderOperationState.Failed);
        result.Entries.Single().Message.Should().Contain("target folder already exists");
        Directory.Exists(harness.PathFor("Composer", "0106 Album")).Should().BeTrue();
    }

    [Fact]
    public async Task Runtime_failure_stops_later_entries_without_attempting_them()
    {
        await using var harness = await TransformationHarness.CreateAsync(106, 107, 108);
        var plan = await harness.CreatePlanAsync(AudioFolderTransformationTarget.TrailingHash);
        var mutation = new CountingMutationAdapter(failOnAttempt: 2);
        harness.ReplaceMutationAdapter(mutation);

        var result = await harness.Service.ExecuteAsync(
            plan,
            plan.Entries.Select(entry => entry.EntryId).ToArray(),
            TestContext.Current.CancellationToken);

        result.State.Should().Be(AudioFolderOperationState.Failed);
        result.Entries.Select(entry => entry.State).Should().Equal(
            AudioFolderOperationEntryState.Completed,
            AudioFolderOperationEntryState.Failed,
            AudioFolderOperationEntryState.NotStarted);
        mutation.Attempts.Should().Be(2);
        Directory.Exists(harness.PathFor("Composer", "Album #0106")).Should().BeTrue();
        Directory.Exists(harness.PathFor("Composer", "0107 Album")).Should().BeTrue();
        Directory.Exists(harness.PathFor("Composer", "0108 Album")).Should().BeTrue();
    }

    [Fact]
    public async Task Recovery_finalizes_verified_move_without_repeating_the_rename()
    {
        await using var harness = await TransformationHarness.CreateAsync(106);
        var plan = await harness.CreatePlanAsync(AudioFolderTransformationTarget.TrailingHash);
        var mutation = new MoveThenThrowMutationAdapter();
        harness.ReplaceMutationAdapter(mutation);

        var interrupted = await harness.Service.ExecuteAsync(
            plan,
            [plan.Entries.Single().EntryId],
            TestContext.Current.CancellationToken);

        interrupted.State.Should().Be(AudioFolderOperationState.Interrupted);
        interrupted.Entries.Single().State.Should().Be(AudioFolderOperationEntryState.Started);
        mutation.Attempts.Should().Be(1);

        var recovered = await harness.Service.RecoverIncompleteAsync(TestContext.Current.CancellationToken);

        recovered.Should().ContainSingle().Which.State.Should().Be(AudioFolderOperationState.Completed);
        recovered.Single().Entries.Single().Message.Should().Contain("recovery");
        mutation.Attempts.Should().Be(1, "recovery must inspect journaled state, never repeat a rename");
        harness.Repository.Current.DiscLocations.Single().RelativeFolderPath
            .Should().Be(Path.Combine("Composer", "Album #0106"));
    }

    [Fact]
    public async Task Incomplete_journal_blocks_another_operation_until_recovery_runs()
    {
        await using var harness = await TransformationHarness.CreateAsync(106, 107);
        var plan = await harness.CreatePlanAsync(AudioFolderTransformationTarget.TrailingHash);
        var firstEntry = plan.Entries.Single(entry => entry.ObservedDiscIndex == 106);
        var secondEntry = plan.Entries.Single(entry => entry.ObservedDiscIndex == 107);
        harness.ReplaceMutationAdapter(new MoveThenThrowMutationAdapter());
        var interrupted = await harness.Service.ExecuteAsync(
            plan,
            [firstEntry.EntryId],
            TestContext.Current.CancellationToken);
        interrupted.State.Should().Be(AudioFolderOperationState.Interrupted);

        var secondAttempt = () => harness.Service.ExecuteAsync(
            plan,
            [secondEntry.EntryId],
            TestContext.Current.CancellationToken);

        await secondAttempt.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*must be recovered*");
        Directory.Exists(harness.PathFor("Composer", "0107 Album")).Should().BeTrue();
        harness.Repository.Operations.Should().ContainSingle();
    }

    [Fact]
    public async Task Fresh_retry_after_a_failed_unchanged_move_can_complete_as_a_new_journaled_operation()
    {
        await using var harness = await TransformationHarness.CreateAsync(106);
        var plan = await harness.CreatePlanAsync(AudioFolderTransformationTarget.TrailingHash);
        harness.ReplaceMutationAdapter(new CountingMutationAdapter(failOnAttempt: 1));
        var failed = await harness.Service.ExecuteAsync(
            plan,
            [plan.Entries.Single().EntryId],
            TestContext.Current.CancellationToken);
        failed.State.Should().Be(AudioFolderOperationState.Failed);

        harness.ReplaceMutationAdapter(new WindowsAudioFolderMutationAdapter());
        var retried = await harness.Service.ExecuteAsync(
            plan,
            [plan.Entries.Single().EntryId],
            TestContext.Current.CancellationToken);

        retried.State.Should().Be(AudioFolderOperationState.Completed);
        retried.OperationId.Should().NotBe(failed.OperationId);
        harness.Repository.Operations.Should().HaveCount(2);
        Directory.Exists(harness.PathFor("Composer", "Album #0106")).Should().BeTrue();
    }

    [Fact]
    public async Task Verified_completed_operation_can_be_reversed_through_a_new_approved_plan()
    {
        await using var harness = await TransformationHarness.CreateAsync(106);
        var forwardPlan = await harness.CreatePlanAsync(AudioFolderTransformationTarget.TrailingHash);
        var forward = await harness.Service.ExecuteAsync(
            forwardPlan,
            [forwardPlan.Entries.Single().EntryId],
            TestContext.Current.CancellationToken);

        var reversePlan = await harness.Service.CreateReversePlanAsync(
            forward.OperationId,
            TestContext.Current.CancellationToken);

        reversePlan.ReverseOfOperationId.Should().Be(forward.OperationId);
        reversePlan.Entries.Should().ContainSingle(entry =>
            entry.IsAccepted
            && entry.SourceRelativePath == Path.Combine("Composer", "Album #0106")
            && entry.TargetRelativePath == Path.Combine("Composer", "0106 Album"));

        var reverse = await harness.Service.ExecuteAsync(
            reversePlan,
            [reversePlan.Entries.Single().EntryId],
            TestContext.Current.CancellationToken);

        reverse.State.Should().Be(AudioFolderOperationState.Completed);
        Directory.Exists(harness.PathFor("Composer", "0106 Album")).Should().BeTrue();
        Directory.Exists(harness.PathFor("Composer", "Album #0106")).Should().BeFalse();
        harness.Repository.Operations.Single(operation => operation.OperationId == reverse.OperationId)
            .ReverseOfOperationId.Should().Be(forward.OperationId);
    }

    [Fact]
    public async Task Open_file_handle_causes_windows_adapter_to_leave_source_and_target_unchanged()
    {
        var root = Path.Combine(Path.GetTempPath(), $"MusicLibrary-OpenHandle-{Guid.NewGuid():N}");
        var source = Path.Combine(root, "0106 Album");
        var target = Path.Combine(root, "Album #0106");
        Directory.CreateDirectory(source);
        var filePath = Path.Combine(source, "01 Track.flac");
        await File.WriteAllTextAsync(filePath, "locked", TestContext.Current.CancellationToken);

        try
        {
            await using var lockedFile = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.ReadWrite,
                FileShare.None);
            var action = () => new WindowsAudioFolderMutationAdapter().RenameAsync(
                source,
                target,
                TestContext.Current.CancellationToken);

            await action.Should().ThrowAsync<IOException>();
            Directory.Exists(source).Should().BeTrue();
            Directory.Exists(target).Should().BeFalse();
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    private sealed class TransformationHarness : IAsyncDisposable
    {
        private readonly WindowsAudioFolderTransformationInspector inspector = new();
        private readonly AudioFolderTransformationPlanningService planningService;
        private IAudioFolderMutationAdapter mutationAdapter = new WindowsAudioFolderMutationAdapter();

        private TransformationHarness(string rootPath, InMemoryLocationAndOperationRepository repository)
        {
            RootPath = rootPath;
            Repository = repository;
            planningService = new AudioFolderTransformationPlanningService(
                inspector,
                new AudioFolderTransformationPlanner(new AudioFolderNameParser(), new AudioFolderNameFormatter()));
            Service = CreateService();
        }

        public string RootPath { get; }

        public InMemoryLocationAndOperationRepository Repository { get; }

        public AudioFolderTransformationExecutionService Service { get; private set; }

        public static async Task<TransformationHarness> CreateAsync(params int[] discIndexes)
        {
            var rootPath = Path.Combine(Path.GetTempPath(), $"MusicLibrary-Transform-{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path.Combine(rootPath, "Composer"));
            var root = new AudioStorageRoot(
                "TestRoot",
                "TEST",
                rootPath,
                AudioStorageRootRole.Curated,
                0);
            var discLocations = new List<AudioDiscLocationObservation>();
            var fileLocations = new List<AudioFileLocationObservation>();
            foreach (var discIndex in discIndexes)
            {
                var relativeFolder = Path.Combine("Composer", $"{discIndex:D4} Album");
                var folder = Path.Combine(rootPath, relativeFolder);
                Directory.CreateDirectory(folder);
                var relativeFile = "01 Track.flac";
                await File.WriteAllTextAsync(Path.Combine(folder, relativeFile), $"disc-{discIndex}");
                var now = DateTime.UtcNow;
                var disc = new AudioDiscLocationObservation(
                    root.Key,
                    relativeFolder,
                    discIndex,
                    null,
                    AudioFolderNamingFormat.Leading,
                    AudioLocationStatus.Known,
                    discIndex,
                    now,
                    now);
                discLocations.Add(disc);
                fileLocations.Add(new AudioFileLocationObservation(
                    disc,
                    relativeFile,
                    1,
                    AudioLocationStatus.Known,
                    now,
                    now));
            }

            var state = new AudioLocationSnapshotState(
                DateTime.UtcNow,
                [root],
                [],
                discLocations,
                fileLocations);
            return new TransformationHarness(rootPath, new InMemoryLocationAndOperationRepository(state));
        }

        public string PathFor(params string[] components) =>
            components.Aggregate(RootPath, Path.Combine);

        public Task<AudioFolderTransformationPlan> CreatePlanAsync(AudioFolderTransformationTarget target) =>
            planningService.CreatePlanAsync(
                Repository.Current,
                Repository.Current.DiscLocations
                    .Select(location => new AudioFolderTransformationSelection(
                        location.RootKey,
                        location.RelativeFolderPath))
                    .ToArray(),
                target,
                TestContext.Current.CancellationToken);

        public void ReplaceMutationAdapter(IAudioFolderMutationAdapter replacement)
        {
            mutationAdapter = replacement;
            Service = CreateService();
        }

        public ValueTask DisposeAsync()
        {
            if (Directory.Exists(RootPath))
            {
                Directory.Delete(RootPath, recursive: true);
            }

            return ValueTask.CompletedTask;
        }

        private AudioFolderTransformationExecutionService CreateService() =>
            new(Repository, planningService, inspector, mutationAdapter, Repository);
    }

    private sealed class CountingMutationAdapter : IAudioFolderMutationAdapter
    {
        private readonly int failOnAttempt;
        private readonly WindowsAudioFolderMutationAdapter inner = new();

        public CountingMutationAdapter(int failOnAttempt)
        {
            this.failOnAttempt = failOnAttempt;
        }

        public int Attempts { get; private set; }

        public async Task RenameAsync(string sourcePath, string targetPath, CancellationToken cancellationToken = default)
        {
            Attempts++;
            if (Attempts == failOnAttempt)
            {
                throw new IOException("Simulated open handle prevented the rename.");
            }

            await inner.RenameAsync(sourcePath, targetPath, cancellationToken);
        }
    }

    private sealed class MoveThenThrowMutationAdapter : IAudioFolderMutationAdapter
    {
        private readonly WindowsAudioFolderMutationAdapter inner = new();

        public int Attempts { get; private set; }

        public async Task RenameAsync(string sourcePath, string targetPath, CancellationToken cancellationToken = default)
        {
            Attempts++;
            await inner.RenameAsync(sourcePath, targetPath, cancellationToken);
            throw new IOException("Simulated interruption after the operating-system rename.");
        }
    }

    private sealed class InMemoryLocationAndOperationRepository :
        IAudioFileLocationRepository,
        IAudioFolderOperationRepository
    {
        private readonly Dictionary<Guid, AudioFolderOperationJournal> operations = [];

        public InMemoryLocationAndOperationRepository(AudioLocationSnapshotState current)
        {
            Current = current;
        }

        public AudioLocationSnapshotState Current { get; private set; }

        public IReadOnlyCollection<AudioFolderOperationJournal> Operations => operations.Values;

        public Task<AudioLocationSnapshotState> LoadSnapshotAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Current);

        public Task ReconcileScanAsync(
            AudioLocationScanRequest request,
            AudioLocationScanResult result,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<AudioLocationForgetResult> ForgetLocationsAsync(
            IReadOnlyCollection<AudioLocationForgetTarget> targets,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task CreateAsync(
            AudioFolderOperationJournal operation,
            CancellationToken cancellationToken = default)
        {
            operations.TryAdd(operation.OperationId, operation);
            return Task.CompletedTask;
        }

        public Task<AudioFolderOperationJournal?> LoadAsync(
            Guid operationId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(operations.GetValueOrDefault(operationId));

        public Task<IReadOnlyCollection<AudioFolderOperationJournal>> LoadIncompleteAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyCollection<AudioFolderOperationJournal>>(
                operations.Values.Where(operation => operation.State is
                    AudioFolderOperationState.Prepared
                    or AudioFolderOperationState.Running
                    or AudioFolderOperationState.Interrupted).ToArray());

        public Task SetOperationStateAsync(
            Guid operationId,
            AudioFolderOperationState state,
            DateTime changedAtUtc,
            string? error = null,
            CancellationToken cancellationToken = default)
        {
            var operation = operations[operationId];
            operations[operationId] = operation with
            {
                State = state,
                StartedAtUtc = state == AudioFolderOperationState.Running
                    ? operation.StartedAtUtc ?? changedAtUtc
                    : operation.StartedAtUtc,
                CompletedAtUtc = state is AudioFolderOperationState.Completed or AudioFolderOperationState.Failed
                    ? changedAtUtc
                    : operation.CompletedAtUtc,
                Error = error
            };
            return Task.CompletedTask;
        }

        public Task SetEntryStateAsync(
            Guid operationId,
            string entryId,
            AudioFolderOperationEntryState state,
            DateTime changedAtUtc,
            string? error = null,
            CancellationToken cancellationToken = default)
        {
            UpdateEntry(operationId, entryId, entry => entry with
            {
                State = state,
                StartedAtUtc = state == AudioFolderOperationEntryState.Started
                    ? entry.StartedAtUtc ?? changedAtUtc
                    : entry.StartedAtUtc,
                CompletedAtUtc = state is AudioFolderOperationEntryState.Completed
                    or AudioFolderOperationEntryState.Failed
                    or AudioFolderOperationEntryState.NotStarted
                    ? changedAtUtc
                    : entry.CompletedAtUtc,
                Error = error
            });
            return Task.CompletedTask;
        }

        public Task CompleteEntryAndReconcileAsync(
            Guid operationId,
            string entryId,
            DateTime verifiedAtUtc,
            bool recovered,
            CancellationToken cancellationToken = default)
        {
            var journalEntry = operations[operationId].Entries.Single(entry => entry.EntryId == entryId);
            var sourceDisc = Current.DiscLocations.Single(location =>
                location.RootKey == journalEntry.RootKey
                && (location.RelativeFolderPath == journalEntry.SourceRelativePath
                    || location.RelativeFolderPath == journalEntry.TargetRelativePath));
            var targetDisc = sourceDisc with
            {
                RelativeFolderPath = journalEntry.TargetRelativePath,
                NamingFormat = journalEntry.TargetNamingFormat,
                Status = AudioLocationStatus.Known,
                LastSeenUtc = verifiedAtUtc,
                LastVerifiedUtc = verifiedAtUtc
            };
            Current = Current with
            {
                DiscLocations = Current.DiscLocations
                    .Select(location => ReferenceEquals(location, sourceDisc) ? targetDisc : location)
                    .ToArray(),
                AudioFileLocations = Current.AudioFileLocations
                    .Select(file => ReferenceEquals(file.DiscLocation, sourceDisc)
                        ? file with
                        {
                            DiscLocation = targetDisc,
                            Status = AudioLocationStatus.Known,
                            LastSeenUtc = verifiedAtUtc,
                            LastVerifiedUtc = verifiedAtUtc
                        }
                        : file)
                    .ToArray()
            };
            UpdateEntry(operationId, entryId, entry => entry with
            {
                State = AudioFolderOperationEntryState.Completed,
                StartedAtUtc = entry.StartedAtUtc ?? verifiedAtUtc,
                CompletedAtUtc = verifiedAtUtc,
                Error = null,
                Recovered = recovered
            });
            return Task.CompletedTask;
        }

        private void UpdateEntry(
            Guid operationId,
            string entryId,
            Func<AudioFolderOperationJournalEntry, AudioFolderOperationJournalEntry> update)
        {
            var operation = operations[operationId];
            operations[operationId] = operation with
            {
                Entries = operation.Entries
                    .Select(entry => entry.EntryId == entryId ? update(entry) : entry)
                    .ToArray()
            };
        }
    }
}
