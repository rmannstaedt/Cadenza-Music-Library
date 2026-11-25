using FluentAssertions;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Services;
using Cadenza.Presentation.Services;

namespace Cadenza.Tests;

// Verifies root scan order, cancellation, parent snapshot publication, and worker progress framing.
public sealed class AudioLocationStartupScanTests
{
    [Fact]
    public async Task Worker_loads_only_enabled_roots_and_scans_each_root_once()
    {
        var snapshot = new FakeSnapshot(CreateState("One", "Two"));
        var releaseFirstScan = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var scan = new FakeScanService(async (request, cancellationToken) =>
        {
            if (request.RootKey == "One")
            {
                await releaseFirstScan.Task.WaitAsync(cancellationToken);
            }

            return Result(request.RootKey);
        });
        var service = new AudioLocationStartupScanService(
            snapshot,
            scan,
            new AudioLocationScanBatchGate());

        var progress = new List<AudioLocationStartupScanState>();
        var run = service.RunAsync((state, _) =>
        {
            progress.Add(state);
            return Task.CompletedTask;
        }, TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => scan.Requests.Count == 1);
        progress.Should().ContainSingle().Which.Phase.Should().Be(AudioLocationStartupScanPhase.Running);
        run.IsCompleted.Should().BeFalse();

        releaseFirstScan.SetResult();
        var terminal = await run;

        scan.Requests.Select(request => request.RootKey).Should().Equal("One", "Two");
        snapshot.RootLoadCount.Should().Be(1);
        snapshot.RefreshCount.Should().Be(0);
        scan.WaitForAvailability.Should().OnlyContain(value => value);
        terminal.Should().Match<AudioLocationStartupScanState>(state =>
            state.Phase == AudioLocationStartupScanPhase.Completed
            && state.CompletedRootCount == 2
            && state.TotalRootCount == 2);
    }

    [Fact]
    public async Task Root_failure_is_contained_and_independent_roots_continue()
    {
        var snapshot = new FakeSnapshot(CreateState("One", "Two", "Three"));
        var scan = new FakeScanService((request, _) =>
            request.RootKey == "Two"
                ? Task.FromException<AudioLocationScanResult>(
                    new IOException("Root is unavailable"))
                : Task.FromResult(Result(request.RootKey)));
        var service = new AudioLocationStartupScanService(
            snapshot,
            scan,
            new AudioLocationScanBatchGate());

        var terminal = await service.RunAsync((_, _) => Task.CompletedTask, TestContext.Current.CancellationToken);

        scan.Requests.Select(request => request.RootKey).Should().Equal("One", "Two", "Three");
        terminal.Phase.Should().Be(AudioLocationStartupScanPhase.CompletedWithIssues);
        terminal.CompletedRootCount.Should().Be(3);
        terminal.Failures.Should().ContainSingle().Which.Should().Match<AudioLocationStartupScanFailure>(
            failure => failure.RootKey == "Two" && failure.Message == "Root is unavailable");
    }

    [Fact]
    public async Task Shutdown_cancellation_is_contained_and_reported()
    {
        var snapshot = new FakeSnapshot(CreateState("One"));
        var scan = new FakeScanService(async (request, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return Result(request.RootKey);
        });
        var service = new AudioLocationStartupScanService(
            snapshot,
            scan,
            new AudioLocationScanBatchGate());
        using var cancellation = new CancellationTokenSource();

        var run = service.RunAsync((_, _) => Task.CompletedTask, cancellation.Token);
        await WaitUntilAsync(() => scan.Requests.Count == 1);
        cancellation.Cancel();
        var terminal = await run;

        terminal.Phase.Should().Be(AudioLocationStartupScanPhase.Cancelled);
        snapshot.RefreshCount.Should().Be(0);
    }

    [Fact]
    public async Task An_interrupted_worker_batch_publishes_confirmed_partial_results_once()
    {
        var snapshot = new FakeSnapshot(CreateState("One", "Two"));
        var reported = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var launcher = new FakeWorkerLauncher(async (publishProgress, cancellationToken) =>
        {
            publishProgress(new AudioLocationStartupScanState(
                AudioLocationStartupScanPhase.Running, 1, 2, "Two", [Summary("One")], [], null));
            reported.SetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException("The test did not cancel the worker.");
        });
        var service = new OutOfProcessAudioLocationStartupScanService(snapshot, launcher);
        using var cancellation = new CancellationTokenSource();

        service.Start(cancellation.Token);
        await reported.Task.WaitAsync(TestContext.Current.CancellationToken);
        cancellation.Cancel();
        await service.Completion.WaitAsync(TestContext.Current.CancellationToken);

        service.Current.Phase.Should().Be(AudioLocationStartupScanPhase.Cancelled);
        service.Current.Results.Should().ContainSingle();
        snapshot.RefreshCount.Should().Be(1);
    }

    [Fact]
    public async Task Lost_terminal_acknowledgement_still_publishes_the_committed_genre()
    {
        var token = TestContext.Current.CancellationToken;
        var track = new AudioCatalogTrack(10, 23, "Disc", 100, 1, "Work", "Baroque");
        var baseline = CreateState("One") with { CatalogTracks = [track] };
        var snapshot = new FakeSnapshot(baseline);
        var launcher = new FakeWorkerLauncher((progress, _) =>
        {
            progress(AudioLocationStartupScanState.Running(1) with
            {
                CompletedRootCount = 1,
                Results = [Summary("One")]
            });
            snapshot.NextState = baseline with { CatalogTracks = [track with { Genre = "Classical" }] };
            throw new InvalidOperationException("The worker sent no terminal acknowledgement.");
        });
        var service = new OutOfProcessAudioLocationStartupScanService(snapshot, launcher);
        var presentation = new AudioLocationPresentationService(snapshot, new UnusedRefreshService(), startupScanService: service);
        var invalidations = 0;
        presentation.CatalogGenresChanged += (_, _) => Interlocked.Increment(ref invalidations);

        service.Start(token);
        await service.Completion.WaitAsync(token);
        await WaitUntilAsync(() => Volatile.Read(ref invalidations) == 1);
        service.Current.UpdatedGenreDiscCount.Should().Be(0);
        presentation.Current.CatalogTracks.Single().Genre.Should().Be("Classical");

        await snapshot.RefreshAsync(token);
        invalidations.Should().Be(1);
    }

    [Fact]
    public async Task A_first_startup_snapshot_without_a_baseline_invalidates_catalog_rows_once()
    {
        var token = TestContext.Current.CancellationToken;
        var snapshot = new FakeSnapshot(AudioLocationSnapshotState.Empty)
        {
            NextState = CreateState("One")
        };
        var launcher = new FakeWorkerLauncher((_, _) => Task.FromResult(new AudioLocationStartupScanState(
            AudioLocationStartupScanPhase.Completed, 1, 1, null, [Summary("One")], [], null)));
        var worker = new OutOfProcessAudioLocationStartupScanService(snapshot, launcher);
        var presentation = new AudioLocationPresentationService(snapshot, new UnusedRefreshService(), startupScanService: worker);
        var invalidations = 0;
        presentation.CatalogGenresChanged += (_, _) => Interlocked.Increment(ref invalidations);

        worker.Start(token);
        await worker.Completion.WaitAsync(token);
        await WaitUntilAsync(() => Volatile.Read(ref invalidations) == 1);
        await snapshot.RefreshAsync(token);
        invalidations.Should().Be(1);
    }

    [Fact]
    public async Task Batch_gate_prevents_manual_and_startup_batches_from_interleaving()
    {
        var gate = new AudioLocationScanBatchGate();
        var releaseFirst = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var order = new List<string>();
        var first = gate.RunAsync(
            async _ =>
            {
                order.Add("startup-start");
                await releaseFirst.Task;
                order.Add("startup-end");
                return true;
            },
            TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => order.Count == 1);
        var second = gate.RunAsync(
            _ =>
            {
                order.Add("manual");
                return Task.FromResult(true);
            },
            TestContext.Current.CancellationToken);

        second.IsCompleted.Should().BeFalse(
            "the gate must not start manual work while startup work owns it");
        order.Should().Equal("startup-start");
        releaseFirst.SetResult();
        await Task.WhenAll(first, second);

        order.Should().Equal("startup-start", "startup-end", "manual");
    }

    [Fact]
    public async Task Isolated_worker_progress_is_forwarded_and_parent_snapshot_refreshes_once_at_completion()
    {
        var snapshot = new FakeSnapshot(CreateState("One", "Two"));
        var releaseWorker = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var terminalState = new AudioLocationStartupScanState(
            AudioLocationStartupScanPhase.Completed,
            2,
            2,
            null,
            [Summary("One"), Summary("Two")],
            [],
            null);
        var launcher = new FakeWorkerLauncher(async (publishProgress, cancellationToken) =>
        {
            publishProgress(new AudioLocationStartupScanState(
                AudioLocationStartupScanPhase.Running,
                1,
                2,
                "Two",
                [Summary("One")],
                [],
                null));
            await releaseWorker.Task.WaitAsync(cancellationToken);
            return terminalState;
        });
        var service = new OutOfProcessAudioLocationStartupScanService(snapshot, launcher);
        var observedStates = new System.Collections.Concurrent.ConcurrentQueue<AudioLocationStartupScanState>();
        service.StateChanged += (_, _) => observedStates.Enqueue(service.Current);

        service.Start(TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => observedStates.Any(state => state.CompletedRootCount == 1));

        service.Completion.IsCompleted.Should().BeFalse();
        snapshot.RefreshCount.Should().Be(0);
        launcher.RunCount.Should().Be(1);

        releaseWorker.SetResult();
        await service.Completion;

        snapshot.RefreshCount.Should().Be(1);
        service.Current.Should().Be(terminalState);
        observedStates.Should().Contain(state =>
            state.Phase == AudioLocationStartupScanPhase.Running
            && state.CompletedRootCount == 1);

        service.Start(TestContext.Current.CancellationToken);
        launcher.RunCount.Should().Be(1);
    }

    [Fact]
    public async Task Protocol_preserves_one_summary_per_root_and_bounded_issue_frames_for_a_54_root_batch()
    {
        var token = TestContext.Current.CancellationToken;
        await using var wire = new MemoryStream();
        var state = AudioLocationStartupScanState.Running(54) with { CurrentRootKey = "Root01" };
        await StartupAudioScanWorkerProtocol.WriteFrameAsync(wire, StartupAudioScanWorkerProtocol.Started(state), token);
        var expectedIssues = Enumerable.Range(1, 27).Select(index => new AudioLocationScanIssue(
            "InvalidFolderName", $@"C:\Folder {index}", AudioLocationStatus.Unverified, $"Issue {index}")).ToArray();
        for (var root = 1; root <= 54; root++)
        {
            var folderCount = root == 54 ? 153 : 152;
            var summary = new AudioLocationStartupRootSummary(
                $"Root{root:00}", true, folderCount, folderCount * 8, root == 42 ? expectedIssues : []);
            state = state with
            {
                CompletedRootCount = root, CurrentRootKey = root == 54 ? null : $"Root{root + 1:00}",
                Results = [.. state.Results, summary]
            };
            await StartupAudioScanWorkerProtocol.WriteCompletedRootAsync(wire, state, reconciled: true, token);
        }

        state = state with
        {
            Phase = AudioLocationStartupScanPhase.CompletedWithIssues,
            UpdatedGenreDiscCount = 2,
            RepairGenreDiscCount = 3
        };
        await StartupAudioScanWorkerProtocol.WriteFrameAsync(wire, StartupAudioScanWorkerProtocol.Terminal(state), token);
        wire.Length.Should().BeLessThan(30_000);
        var wireText = System.Text.Encoding.UTF8.GetString(wire.ToArray());
        wireText.Should().NotContain("AudioFileLocations").And.NotContain("DiscLocations");
        wire.Position = 0;
        var progress = new List<AudioLocationStartupScanState>();
        var decoded = await StartupAudioScanWorkerProtocol.ReadProgressAsync(wire, progress.Add, token);
        progress.Select(item => item.CompletedRootCount).Should().Equal(Enumerable.Range(0, 55));
        decoded.Phase.Should().Be(AudioLocationStartupScanPhase.CompletedWithIssues);
        decoded.UpdatedGenreDiscCount.Should().Be(2);
        decoded.RepairGenreDiscCount.Should().Be(3);
        decoded.Results.Sum(result => result.DiscLocationCount).Should().Be(8_209);
        decoded.Results.Sum(result => result.AudioFileCount).Should().Be(65_672);
        decoded.Results.Single(result => result.RootKey == "Root42").Issues.Should().Equal(expectedIssues);
    }

    [Theory]
    [InlineData("malformed")]
    [InlineData("duplicate-root")]
    [InlineData("duplicate-terminal")]
    [InlineData("missing-terminal")]
    [InlineData("missing-issue")]
    public async Task Protocol_rejects_incomplete_or_untrusted_progress(string defect)
    {
        var token = TestContext.Current.CancellationToken;
        await using var wire = new MemoryStream();
        var state = AudioLocationStartupScanState.Running(1) with { CurrentRootKey = "Root" };
        await StartupAudioScanWorkerProtocol.WriteFrameAsync(wire, StartupAudioScanWorkerProtocol.Started(state), token);
        var root = new StartupScanProgressFrame(StartupAudioScanWorkerProtocol.Version,
            StartupScanFrameKind.RootCompleted, 1, 1,
            Root: new StartupScanRootFrame("Root", true, 1, 1, defect == "missing-issue" ? 1 : 0));
        await StartupAudioScanWorkerProtocol.WriteFrameAsync(wire, root, token);
        var terminal = new StartupScanProgressFrame(StartupAudioScanWorkerProtocol.Version,
            StartupScanFrameKind.Terminal, 1, 1, TerminalPhase: AudioLocationStartupScanPhase.Completed);
        if (defect == "duplicate-root")
        {
            await StartupAudioScanWorkerProtocol.WriteFrameAsync(wire, root, token);
        }
        else if (defect == "duplicate-terminal")
        {
            await StartupAudioScanWorkerProtocol.WriteFrameAsync(wire, terminal, token);
            await StartupAudioScanWorkerProtocol.WriteFrameAsync(wire, terminal, token);
        }
        else if (defect == "malformed")
        {
            await wire.WriteAsync(new byte[] { 1, 0, 0, 0, 1 }, token);
        }

        wire.Position = 0;
        var read = () => StartupAudioScanWorkerProtocol.ReadProgressAsync(wire, _ => { }, token);
        await read.Should().ThrowAsync<InvalidDataException>();
    }

    private static AudioLocationSnapshotState CreateState(params string[] rootKeys) =>
        new(
            DateTime.UtcNow,
            rootKeys.Select((key, index) => new AudioStorageRoot(
                key,
                key,
                $@"C:\Audio\{key}",
                AudioStorageRootRole.Curated,
                index))
                .ToArray(),
            [],
            [],
            []);

    private static AudioLocationScanResult Result(string rootKey)
    {
        var now = DateTime.UtcNow;
        return new AudioLocationScanResult(rootKey, now, now, true, [], [], []);
    }

    private static AudioLocationStartupRootSummary Summary(string rootKey) =>
        AudioLocationStartupRootSummary.FromResult(Result(rootKey));

    private static Task WaitUntilAsync(Func<bool> condition) =>
        TestWait.UntilAsync(condition, timeout: TimeSpan.FromSeconds(2));

    // Provides controlled root and snapshot state while counting the reads and refreshes made by startup.
    private sealed class FakeSnapshot(AudioLocationSnapshotState current) : IAudioLocationSnapshot, IAudioStorageRootReader
    {
        public AudioLocationSnapshotState Current { get; private set; } = current;
        public AudioLocationSnapshotState? NextState { get; set; }
        public event EventHandler<AudioLocationSnapshotPublishedEventArgs>? Published;
        public int RefreshCount { get; private set; }
        public int RootLoadCount { get; private set; }

        public Task<IReadOnlyList<AudioStorageRoot>> LoadEnabledRootsAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            RootLoadCount++;
            return Task.FromResult<IReadOnlyList<AudioStorageRoot>>(Current.Roots.ToArray());
        }

        public Task RefreshAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            RefreshCount++;
            Current = (NextState ?? Current) with { Version = Current.Version + 1 };
            Published?.Invoke(this, new AudioLocationSnapshotPublishedEventArgs(Current));
            return Task.CompletedTask;
        }
    }

    // Fails if a startup-only scenario unexpectedly invokes the interactive refresh path.
    private sealed class UnusedRefreshService : IAudioLocationScanService
    {
        public Task<AudioLocationScanResult> ScanAsync(
            AudioLocationScanRequest request, CancellationToken cancellationToken = default,
            IProgress<AudioLocationScanProgress>? progress = null,
            AudioLocationSnapshotRefreshMode snapshotRefreshMode = AudioLocationSnapshotRefreshMode.AfterScan,
            bool waitForAvailability = false) => throw new NotSupportedException();
    }

    // Records each scan request and lease preference while a supplied callback controls its outcome.
    private sealed class FakeScanService(
        Func<AudioLocationScanRequest, CancellationToken, Task<AudioLocationScanResult>> scan)
        : IAudioLocationRootScanner
    {
        public List<AudioLocationScanRequest> Requests { get; } = [];
        public List<bool> WaitForAvailability { get; } = [];

        public Task<AudioLocationScanResult> ScanAsync(
            AudioStorageRoot root,
            AudioLocationScanRequest request,
            CancellationToken cancellationToken = default,
            IProgress<AudioLocationScanProgress>? progress = null,
            bool waitForAvailability = false)
        {
            Requests.Add(request);
            WaitForAvailability.Add(waitForAvailability);
            return scan(request, cancellationToken);
        }
    }

    // Runs a supplied progress script so parent startup behavior can be tested without launching a worker.
    private sealed class FakeWorkerLauncher(
        Func<
            Action<AudioLocationStartupScanState>,
            CancellationToken,
            Task<AudioLocationStartupScanState>> run)
        : IStartupAudioScanWorkerLauncher
    {
        public int RunCount { get; private set; }

        // Counts the attempted launch and forwards the test's progress and completion sequence.
        public Task<AudioLocationStartupScanState> RunAsync(
            Action<AudioLocationStartupScanState> publishProgress,
            CancellationToken cancellationToken)
        {
            RunCount++;
            return run(publishProgress, cancellationToken);
        }
    }
}
