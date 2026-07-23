using FluentAssertions;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Application.Services;

namespace MusicLibrary.Tests;

public sealed class AudioLocationStartupScanTests
{
    [Fact]
    public async Task Start_is_non_blocking_runs_each_root_once_and_ignores_repeated_start()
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

        service.Start(TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => scan.Requests.Count == 1);
        service.Current.Phase.Should().Be(AudioLocationStartupScanPhase.Running);

        service.Start(TestContext.Current.CancellationToken);
        releaseFirstScan.SetResult();
        await service.Completion;

        scan.Requests.Select(request => request.RootKey).Should().Equal("One", "Two");
        snapshot.RefreshCount.Should().Be(2);
        scan.SnapshotRefreshModes.Should().OnlyContain(
            mode => mode == AudioLocationSnapshotRefreshMode.Deferred);
        service.Current.Should().Match<AudioLocationStartupScanState>(state =>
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

        service.Start(TestContext.Current.CancellationToken);
        await service.Completion;

        scan.Requests.Select(request => request.RootKey).Should().Equal("One", "Two", "Three");
        service.Current.Phase.Should().Be(AudioLocationStartupScanPhase.CompletedWithIssues);
        service.Current.CompletedRootCount.Should().Be(3);
        service.Current.Failures.Should().ContainSingle().Which.Should().Match<AudioLocationStartupScanFailure>(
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

        service.Start(cancellation.Token);
        await WaitUntilAsync(() => scan.Requests.Count == 1);
        cancellation.Cancel();
        await service.Completion;

        service.Current.Phase.Should().Be(AudioLocationStartupScanPhase.Cancelled);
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

        await Task.Delay(25, TestContext.Current.CancellationToken);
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
            [Result("One"), Result("Two")],
            [],
            null);
        var launcher = new FakeWorkerLauncher(async (publishProgress, cancellationToken) =>
        {
            publishProgress(new AudioLocationStartupScanState(
                AudioLocationStartupScanPhase.Running,
                1,
                2,
                "Two",
                [Result("One")],
                [],
                null));
            await releaseWorker.Task.WaitAsync(cancellationToken);
            return terminalState;
        });
        var service = new OutOfProcessAudioLocationStartupScanService(snapshot, launcher);
        var observedStates = new List<AudioLocationStartupScanState>();
        service.StateChanged += (_, _) => observedStates.Add(service.Current);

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
    public void Isolated_worker_protocol_round_trips_terminal_state_and_ignores_other_output()
    {
        var state = new AudioLocationStartupScanState(
            AudioLocationStartupScanPhase.CompletedWithIssues,
            1,
            1,
            null,
            [Result("One")],
            [new AudioLocationStartupScanFailure("One", "Unavailable")],
            null);

        StartupAudioScanWorkerProtocol.TryDeserialize(
                StartupAudioScanWorkerProtocol.Serialize(state),
                out var restored)
            .Should().BeTrue();
        restored.Should().BeEquivalentTo(state);
        StartupAudioScanWorkerProtocol.TryDeserialize("ordinary host output", out _)
            .Should().BeFalse();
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

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        while (!condition())
        {
            await Task.Delay(10, cancellation.Token);
        }
    }

    private sealed class FakeSnapshot(AudioLocationSnapshotState current) : IAudioLocationSnapshot
    {
        public AudioLocationSnapshotState Current { get; } = current;
        public int RefreshCount { get; private set; }

        public Task RefreshAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            RefreshCount++;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeScanService(
        Func<AudioLocationScanRequest, CancellationToken, Task<AudioLocationScanResult>> scan)
        : IAudioLocationScanService
    {
        public List<AudioLocationScanRequest> Requests { get; } = [];
        public List<AudioLocationSnapshotRefreshMode> SnapshotRefreshModes { get; } = [];

        public Task<AudioLocationScanResult> ScanAsync(
            AudioLocationScanRequest request,
            CancellationToken cancellationToken = default,
            IProgress<AudioLocationScanProgress>? progress = null,
            AudioLocationSnapshotRefreshMode snapshotRefreshMode =
                AudioLocationSnapshotRefreshMode.AfterScan)
        {
            Requests.Add(request);
            SnapshotRefreshModes.Add(snapshotRefreshMode);
            return scan(request, cancellationToken);
        }
    }

    private sealed class FakeWorkerLauncher(
        Func<
            Action<AudioLocationStartupScanState>,
            CancellationToken,
            Task<AudioLocationStartupScanState>> run)
        : IStartupAudioScanWorkerLauncher
    {
        public int RunCount { get; private set; }

        public Task<AudioLocationStartupScanState> RunAsync(
            Action<AudioLocationStartupScanState> publishProgress,
            CancellationToken cancellationToken)
        {
            RunCount++;
            return run(publishProgress, cancellationToken);
        }
    }
}
