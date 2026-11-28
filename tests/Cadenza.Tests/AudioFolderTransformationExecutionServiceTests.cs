using FluentAssertions;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Infrastructure.Filesystem;

namespace Cadenza.Tests;

// Exercises rename execution, interruption, reverse planning, and recovery with controlled filesystem and journal outcomes.
public sealed class AudioFolderTransformationExecutionServiceTests
{
    [Fact]
    public async Task A_failed_snapshot_publication_keeps_the_verified_rename_completed_and_reversible()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var harness = await TransformationHarness.CreateAsync(106);
        harness.UseSnapshotPublisher(new WarningSnapshotPublisher());
        var plan = await harness.CreatePlanAsync(AudioFolderTransformationTarget.TrailingHash);

        var result = await harness.Service.ExecuteAsync(plan, [plan.Entries.Single().EntryId], cancellationToken);

        result.State.Should().Be(AudioFolderOperationState.Completed);
        result.CanReverse.Should().BeTrue();
        result.SnapshotWarning.Should().Contain("could not be refreshed");
        harness.Repository.Operations.Should().ContainSingle().Which.State.Should().Be(AudioFolderOperationState.Completed);
        var reverse = await harness.Service.CreateReversePlanAsync(result.OperationId, cancellationToken);
        reverse.Entries.Should().ContainSingle().Which.IsAccepted.Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Recovery_resolves_a_cancelled_rename_by_inspecting_the_original_binding(bool moveBeforeCancellation)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var harness = await TransformationHarness.CreateAsync(106);
        var plan = await harness.CreatePlanAsync(AudioFolderTransformationTarget.TrailingHash);
        var mutation = new PausedFolderMutationAdapter(moveBeforeCancellation);
        harness.ReplaceMutationAdapter(mutation);
        using var commandCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var executing = harness.Service.ExecuteAsync(plan, [plan.Entries.Single().EntryId], commandCancellation.Token);
        try
        {
            await mutation.ReachedMoveBoundary.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        }
        finally
        {
            commandCancellation.Cancel();
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => executing);
        var recovery = await harness.Service.RecoverIncompleteAsync(cancellationToken);
        recovery.Should().ContainSingle().Which.State.Should().Be(
            moveBeforeCancellation ? AudioFolderOperationState.Completed : AudioFolderOperationState.Failed);
        Directory.Exists(harness.PathFor("Composer", "Album #0106")).Should().Be(moveBeforeCancellation);
        Directory.Exists(harness.PathFor("Composer", "0106 Album")).Should().Be(!moveBeforeCancellation);
    }

    [Fact]
    public async Task Recovery_and_reverse_refuse_an_identical_copy_under_a_remapped_root()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var harness = await TransformationHarness.CreateAsync(106);
        var originalRoot = harness.Repository.Current.Roots.Single();
        var plan = await harness.CreatePlanAsync(AudioFolderTransformationTarget.TrailingHash);
        harness.ReplaceMutationAdapter(new MoveThenThrowMutationAdapter());
        var interrupted = await harness.Service.ExecuteAsync(plan, [plan.Entries.Single().EntryId], cancellationToken);
        interrupted.State.Should().Be(AudioFolderOperationState.Interrupted);

        var mirrorRoot = harness.PathFor("Mirrored storage");
        var mirrorFolder = Path.Combine(mirrorRoot, "Composer", "Album #0106");
        Directory.CreateDirectory(mirrorFolder);
        var originalFile = harness.PathFor("Composer", "Album #0106", "01 Track.flac");
        var mirrorFile = Path.Combine(mirrorFolder, "01 Track.flac");
        File.Copy(originalFile, mirrorFile);
        File.SetLastWriteTimeUtc(mirrorFile, File.GetLastWriteTimeUtc(originalFile));
        harness.Repository.SetRootBinding(originalRoot with { RootPath = mirrorRoot });

        var recovery = await harness.Service.RecoverIncompleteAsync(cancellationToken);
        recovery.Should().ContainSingle().Which.State.Should().Be(AudioFolderOperationState.Interrupted);
        recovery.Single().Entries.Single().Message.Should().Contain("original storage root");
        File.Exists(mirrorFile).Should().BeTrue();
        harness.Repository.Current.DiscLocations.Single().RelativeFolderPath
            .Should().Be(Path.Combine("Composer", "0106 Album"));

        harness.Repository.SetRootBinding(originalRoot);
        recovery = await harness.Service.RecoverIncompleteAsync(cancellationToken);
        recovery.Single().State.Should().Be(AudioFolderOperationState.Completed);

        harness.Repository.SetRootBinding(originalRoot with { RootPath = mirrorRoot });
        var reverse = () => harness.Service.CreateReversePlanAsync(interrupted.OperationId, cancellationToken);
        await reverse.Should().ThrowAsync<InvalidOperationException>().WithMessage("*original storage root*");
        File.Exists(mirrorFile).Should().BeTrue();
    }

    [Fact]
    public async Task Recovery_keeps_a_started_entry_when_its_root_is_disabled_or_both_paths_exist()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var harness = await TransformationHarness.CreateAsync(106);
        var originalRoot = harness.Repository.Current.Roots.Single();
        var plan = await harness.CreatePlanAsync(AudioFolderTransformationTarget.TrailingHash);
        harness.ReplaceMutationAdapter(new MoveThenThrowMutationAdapter());
        await harness.Service.ExecuteAsync(plan, [plan.Entries.Single().EntryId], cancellationToken);

        harness.Repository.SetRootBinding(null);
        var disabledRecovery = await harness.Service.RecoverIncompleteAsync(cancellationToken);
        disabledRecovery.Single().State.Should().Be(AudioFolderOperationState.Interrupted);
        disabledRecovery.Single().Entries.Single().State.Should().Be(AudioFolderOperationEntryState.Started);

        harness.Repository.SetRootBinding(originalRoot);
        var sourceFolder = harness.PathFor("Composer", "0106 Album");
        Directory.CreateDirectory(sourceFolder);
        var duplicate = Path.Combine(sourceFolder, "01 Track.flac");
        var verifiedTarget = harness.PathFor("Composer", "Album #0106", "01 Track.flac");
        File.Copy(verifiedTarget, duplicate);
        File.SetLastWriteTimeUtc(duplicate, File.GetLastWriteTimeUtc(verifiedTarget));
        var ambiguousRecovery = await harness.Service.RecoverIncompleteAsync(cancellationToken);
        ambiguousRecovery.Single().State.Should().Be(AudioFolderOperationState.Interrupted);
        ambiguousRecovery.Single().Entries.Single().Message.Should().Contain("Both journaled folders exist");
        File.Exists(duplicate).Should().BeTrue();
        File.Exists(verifiedTarget).Should().BeTrue();

        File.Delete(duplicate);
        Directory.Delete(sourceFolder);
        var recovered = await harness.Service.RecoverIncompleteAsync(cancellationToken);
        recovered.Single().State.Should().Be(AudioFolderOperationState.Completed);
        File.Exists(verifiedTarget).Should().BeTrue();
    }

    [Fact]
    public async Task Rename_cannot_overtake_an_observed_scan_before_reconciliation()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var harness = await TransformationHarness.CreateAsync(106);
        var plan = await harness.CreatePlanAsync(AudioFolderTransformationTarget.TrailingHash);
        var reader = new PausedFilesystemReader();
        var scan = harness.CreateScanService(reader);
        var request = new AudioLocationScanRequest("TestRoot", AudioLocationScanScope.Root, []);
        var scanning = scan.ScanAsync(request, cancellationToken);
        try
        {
            var oldObservation = await reader.Observed.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            oldObservation.DiscLocations.Should().ContainSingle(disc =>
                disc.RelativeFolderPath == Path.Combine("Composer", "0106 Album"));

            var tryRename = () => harness.Service.ExecuteAsync(plan, [plan.Entries.Single().EntryId], cancellationToken);
            await tryRename.Should().ThrowAsync<InvalidOperationException>().WithMessage("*in progress*");
            harness.Repository.Operations.Should().BeEmpty();
            Directory.Exists(harness.PathFor("Composer", "0106 Album")).Should().BeTrue();
        }
        finally
        {
            reader.Continue.TrySetResult();
            await scanning;
        }

        var renamed = await harness.Service.ExecuteAsync(plan, [plan.Entries.Single().EntryId], cancellationToken);
        renamed.State.Should().Be(AudioFolderOperationState.Completed);
        var freshScan = await scan.ScanAsync(request, cancellationToken);
        freshScan.DiscLocations.Should().ContainSingle(disc =>
            disc.RelativeFolderPath == Path.Combine("Composer", "Album #0106"));
        harness.Repository.Current.DiscLocations.Should().ContainSingle(disc =>
            disc.RelativeFolderPath == Path.Combine("Composer", "Album #0106"));
    }

    [Fact]
    public async Task Scan_defers_to_a_started_move_and_requires_recovery_after_lost_sql_reconciliation()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var harness = await TransformationHarness.CreateAsync(106);
        var plan = await harness.CreatePlanAsync(AudioFolderTransformationTarget.TrailingHash);
        var mutation = new PausedFolderMutationAdapter();
        harness.ReplaceMutationAdapter(mutation);
        harness.Repository.ReconciliationFailure = new IOException("Simulated SQL connection loss.");
        var request = new AudioLocationScanRequest("TestRoot", AudioLocationScanScope.Root, []);
        var scan = harness.CreateScanService(new WindowsAudioFilesystemReader(
            new AudioFolderNameParser(), new AudioTrackFileNameParser()));
        var renaming = harness.Service.ExecuteAsync(plan, [plan.Entries.Single().EntryId], cancellationToken);
        try
        {
            await mutation.ReachedMoveBoundary.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            var attempt = () => scan.ScanAsync(request, cancellationToken);
            await attempt.Should().ThrowAsync<InvalidOperationException>().WithMessage("*in progress*");
            harness.Repository.LastScan.Should().BeNull();
        }
        finally
        {
            mutation.Continue.TrySetResult();
        }

        await Assert.ThrowsAsync<IOException>(() => renaming);
        harness.Repository.Operations.Single().Entries.Single().State.Should()
            .Be(AudioFolderOperationEntryState.Started);
        var attemptBeforeRecovery = () => scan.ScanAsync(request, cancellationToken);
        await attemptBeforeRecovery.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*must be recovered*");
        harness.Repository.LastScan.Should().BeNull();

        harness.Repository.ReconciliationFailure = null;
        var recovered = await harness.Service.RecoverIncompleteAsync(cancellationToken);
        recovered.Should().ContainSingle().Which.State.Should().Be(AudioFolderOperationState.Completed);
        var afterRecovery = await scan.ScanAsync(request, cancellationToken);
        afterRecovery.DiscLocations.Should().ContainSingle(disc =>
            disc.RelativeFolderPath == Path.Combine("Composer", "Album #0106"));
    }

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

    [Theory]
    [InlineData(false, "inventory")]
    [InlineData(true, "Both journaled folders exist")]
    public async Task Drift_after_the_first_move_stops_the_batch_before_the_second_move(
        bool createTargetCollision,
        string expectedReason)
    {
        await using var harness = await TransformationHarness.CreateAsync(106, 107, 108);
        var plan = await harness.CreatePlanAsync(AudioFolderTransformationTarget.TrailingHash);
        var changedFile = harness.PathFor("Composer", "0107 Album", "02 Added during batch.flac");
        var secondTarget = harness.PathFor("Composer", "Album #0107");
        var mutation = new CountingMutationAdapter(failOnAttempt: 0, afterFirstMove: async token =>
        {
            if (createTargetCollision)
            {
                Directory.CreateDirectory(secondTarget);
            }
            else
            {
                await File.WriteAllTextAsync(changedFile, "late inventory", token);
            }
        });
        harness.ReplaceMutationAdapter(mutation);
        var cancellationToken = TestContext.Current.CancellationToken;

        var result = await harness.Service.ExecuteAsync(
            plan, plan.Entries.Select(entry => entry.EntryId).ToArray(), cancellationToken);

        result.State.Should().Be(AudioFolderOperationState.Failed);
        result.Entries.Select(entry => entry.State).Should().Equal(
            AudioFolderOperationEntryState.Completed,
            AudioFolderOperationEntryState.Failed,
            AudioFolderOperationEntryState.NotStarted);
        result.Entries.ElementAt(1).Message.Should().Contain(expectedReason);
        mutation.Attempts.Should().Be(1);
        File.Exists(harness.PathFor("Composer", "Album #0106", "01 Track.flac")).Should().BeTrue();
        File.Exists(harness.PathFor("Composer", "0107 Album", "01 Track.flac")).Should().BeTrue();
        Directory.Exists(secondTarget).Should().Be(createTargetCollision);
        File.Exists(changedFile).Should().Be(!createTargetCollision);
        Directory.Exists(harness.PathFor("Composer", "0108 Album")).Should().BeTrue();
        var journal = await harness.Repository.LoadAsync(result.OperationId, cancellationToken);
        journal!.Entries.OrderBy(entry => entry.Sequence).Select(entry => entry.State)
            .Should().Equal(result.Entries.Select(entry => entry.State));
        (await harness.Service.RecoverIncompleteAsync(cancellationToken)).Should().BeEmpty();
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
        var root = Path.Combine(Path.GetTempPath(), $"Cadenza-OpenHandle-{Guid.NewGuid():N}");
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

    // Owns a disposable filesystem fixture and connects it to configurable journal, scan, and rename collaborators.
    private sealed class TransformationHarness : IAsyncDisposable
    {
        private readonly WindowsAudioFolderTransformationInspector inspector = new();
        private readonly AudioFolderTransformationPlanningService planningService;
        private IAudioFolderMutationAdapter mutationAdapter = new WindowsAudioFolderMutationAdapter();
        private IAudioLocationSnapshotPublisher? snapshotPublisher;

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
            var rootPath = Path.Combine(Path.GetTempPath(), $"Cadenza-Transform-{Guid.NewGuid():N}");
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

        // Uses the current fixture inventory to build the same kind of plan a user would approve.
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

        // Swaps the filesystem adapter to introduce specific failure timing while retaining the same journal.
        public void ReplaceMutationAdapter(IAudioFolderMutationAdapter replacement)
        {
            mutationAdapter = replacement;
            Service = CreateService();
        }

        // Uses the rename harness's admission state so the tests can coordinate a competing scan.
        public AudioLocationScanService CreateScanService(IAudioFilesystemReader reader) =>
            new(reader, Repository, Repository, CreateAdmission());

        // Uses the supplied publication outcome while preserving the existing fixture journal and roots.
        public void UseSnapshotPublisher(IAudioLocationSnapshotPublisher publisher)
        {
            snapshotPublisher = publisher;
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
            new(Repository, planningService, inspector, mutationAdapter, Repository, CreateAdmission(),
                snapshotPublisher: snapshotPublisher);

        private AudioLocationOperationAdmission CreateAdmission() =>
            new(new WindowsAudioLocationOperationLock(Path.Combine(RootPath, ".coordination")), Repository);
    }

    // Simulates a display publication failure after the rename journal commits.
    private sealed class WarningSnapshotPublisher : IAudioLocationSnapshotPublisher
    {
        public event EventHandler<AudioLocationPublicationWarningEventArgs>? PublicationWarning { add { } remove { } }

        public Task<AudioLocationPublicationResult> PublishAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(AudioLocationPublicationResult.Warning("The file-location display could not be refreshed."));
    }

    // Pauses after Windows enumeration and before the scan is allowed to reach SQL.
    private sealed class PausedFilesystemReader : IAudioFilesystemReader
    {
        private readonly WindowsAudioFilesystemReader inner = new(new AudioFolderNameParser(), new AudioTrackFileNameParser());

        public TaskCompletionSource<AudioLocationScanResult> Observed { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Continue { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<AudioLocationScanResult> ScanAsync(
            AudioStorageRoot root,
            AudioLocationScanRequest request,
            CancellationToken cancellationToken = default,
            IProgress<AudioLocationScanProgress>? progress = null)
        {
            var result = await inner.ScanAsync(root, request, cancellationToken, progress);
            Observed.TrySetResult(result);
            await Continue.Task.WaitAsync(cancellationToken);
            return result;
        }
    }

    // Exposes the interval after the actual Windows move and before the verification and journal commit.
    private sealed class PausedFolderMutationAdapter(bool move = true) : IAudioFolderMutationAdapter
    {
        private readonly WindowsAudioFolderMutationAdapter inner = new();

        public TaskCompletionSource ReachedMoveBoundary { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Continue { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task RenameAsync(string sourcePath, string targetPath, CancellationToken cancellationToken = default)
        {
            if (move)
            {
                await inner.RenameAsync(sourcePath, targetPath, cancellationToken);
            }

            ReachedMoveBoundary.TrySetResult();
            await Continue.Task.WaitAsync(cancellationToken);
        }
    }

    // Records each attempted rename so the tests can check fail-fast ordering.
    private sealed class CountingMutationAdapter : IAudioFolderMutationAdapter
    {
        private readonly int failOnAttempt;
        private readonly Func<CancellationToken, Task>? afterFirstMove;
        private readonly WindowsAudioFolderMutationAdapter inner = new();

        public CountingMutationAdapter(int failOnAttempt, Func<CancellationToken, Task>? afterFirstMove = null)
        {
            this.failOnAttempt = failOnAttempt;
            this.afterFirstMove = afterFirstMove;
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
            if (Attempts == 1 && afterFirstMove is not null)
            {
                await afterFirstMove(cancellationToken);
            }
        }
    }

    // Changes the filesystem before reporting a failure to exercise recovery from an uncertain move.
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

    // Hosts observations and journal state together so tests can inspect both sides of a verified rename.
    private sealed class InMemoryLocationAndOperationRepository :
        IAudioFileLocationRepository,
        IAudioFolderOperationRepository,
        IAudioLocationSnapshot
    {
        private readonly Dictionary<Guid, AudioFolderOperationJournal> operations = [];

        public InMemoryLocationAndOperationRepository(AudioLocationSnapshotState current)
        {
            Current = current;
        }

        public AudioLocationSnapshotState Current { get; private set; }

        public IReadOnlyCollection<AudioFolderOperationJournal> Operations => operations.Values;
        public AudioLocationScanResult? LastScan { get; private set; }
        public IOException? ReconciliationFailure { get; set; }
        public event EventHandler<AudioLocationSnapshotPublishedEventArgs>? Published { add { } remove { } }

        public void SetRootBinding(AudioStorageRoot? root) =>
            Current = Current with { Roots = root is null ? [] : [root] };

        public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<AudioLocationSnapshotState> LoadSnapshotAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Current);

        public Task ReconcileScanAsync(
            AudioLocationScanRequest request,
            AudioLocationScanResult result,
            string observedRootPath,
            CancellationToken cancellationToken = default)
        {
            LastScan = result;
            return Task.CompletedTask;
        }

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

        public async Task<bool> HasIncompleteAsync(CancellationToken cancellationToken = default) =>
            (await LoadIncompleteAsync(cancellationToken)).Count > 0;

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
            if (ReconciliationFailure is { } failure)
            {
                throw failure;
            }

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
