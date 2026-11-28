using FluentAssertions;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Services;

namespace Cadenza.Tests;

// Checks that subscribers see complete snapshots and publication errors preserve committed outcomes.
public sealed class AudioLocationSnapshotPublisherTests
{
    [Fact]
    public async Task A_successful_snapshot_publishes_its_version_once_and_failed_reads_keep_the_previous_state()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var repository = new SnapshotReadRepository();
        var snapshot = new AudioLocationSnapshot(repository);
        var publisher = new AudioLocationSnapshotPublisher(snapshot);
        var observed = new List<AudioLocationSnapshotState>();
        snapshot.Published += (_, _) => throw new InvalidOperationException("observer failed");
        snapshot.Published += (_, args) =>
        {
            args.State.Should().BeSameAs(snapshot.Current);
            observed.Add(args.State);
        };

        await snapshot.RefreshAsync(cancellationToken);
        var first = snapshot.Current;
        first.Version.Should().Be(1);
        repository.Failure = new IOException("Read failed.");
        var warning = await publisher.PublishAsync(cancellationToken);
        warning.Succeeded.Should().BeFalse();
        snapshot.Current.Should().BeSameAs(first);
        observed.Should().ContainSingle().Which.Should().BeSameAs(first);

        repository.Failure = null;
        await snapshot.RefreshAsync(cancellationToken);
        observed.Select(state => state.Version).Should().Equal(1, 2);
    }

    [Fact]
    public async Task Successful_refresh_returns_success_without_warning()
    {
        var publisher = new AudioLocationSnapshotPublisher(new StubSnapshot());
        var warnings = new List<string>();
        publisher.PublicationWarning += (_, args) => warnings.Add(args.Message);

        var result = await publisher.PublishAsync(TestContext.Current.CancellationToken);

        result.Succeeded.Should().BeTrue();
        result.WarningMessage.Should().BeNull();
        warnings.Should().BeEmpty();
    }

    [Fact]
    public async Task Refresh_failure_becomes_a_nonfatal_truthful_warning()
    {
        var publisher = new AudioLocationSnapshotPublisher(
            new StubSnapshot(new IOException("snapshot unavailable")));
        var warnings = new List<string>();
        publisher.PublicationWarning += (_, args) => warnings.Add(args.Message);

        var result = await publisher.PublishAsync(TestContext.Current.CancellationToken);

        result.Succeeded.Should().BeFalse();
        result.WarningMessage.Should().Contain("file-location display could not be refreshed")
            .And.Contain("snapshot unavailable");
        warnings.Should().ContainSingle().Which.Should().Be(result.WarningMessage);
    }

    [Fact]
    public async Task Cancellation_after_commit_is_reported_as_a_refresh_warning_not_an_operation_failure()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var publisher = new AudioLocationSnapshotPublisher(new StubSnapshot());

        var result = await publisher.PublishAsync(cancellation.Token);

        result.Succeeded.Should().BeFalse();
        result.WarningMessage.Should().Contain("file-location display could not be refreshed");
    }

    [Fact]
    public async Task Throwing_warning_subscriber_does_not_escape_or_block_other_subscribers()
    {
        var publisher = new AudioLocationSnapshotPublisher(
            new StubSnapshot(new IOException("snapshot unavailable")));
        var warnings = new List<string>();
        publisher.PublicationWarning += (_, _) => throw new InvalidOperationException("observer failed");
        publisher.PublicationWarning += (_, args) => warnings.Add(args.Message);

        var result = await publisher.PublishAsync(TestContext.Current.CancellationToken);

        result.Succeeded.Should().BeFalse();
        result.WarningMessage.Should().Contain("snapshot unavailable");
        warnings.Should().ContainSingle().Which.Should().Be(result.WarningMessage);
    }

    // Supplies successful reads and controllable read failures without changing the published state.
    private sealed class SnapshotReadRepository : IAudioFileLocationRepository
    {
        public IOException? Failure { get; set; }

        public Task<AudioLocationSnapshotState> LoadSnapshotAsync(CancellationToken cancellationToken = default) =>
            Failure is null
                ? Task.FromResult(AudioLocationSnapshotState.Empty with { LoadedAtUtc = DateTime.UtcNow })
                : Task.FromException<AudioLocationSnapshotState>(Failure);

        public Task ReconcileScanAsync(AudioLocationScanRequest request, AudioLocationScanResult result,
            string observedRootPath, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<AudioLocationForgetResult> ForgetLocationsAsync(IReadOnlyCollection<AudioLocationForgetTarget> targets,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    // Produces a configured refresh outcome independently of database access or repository writes.
    private sealed class StubSnapshot(Exception? exception = null) : IAudioLocationSnapshot
    {
        public AudioLocationSnapshotState Current { get; } = AudioLocationSnapshotState.Empty;
        public event EventHandler<AudioLocationSnapshotPublishedEventArgs>? Published { add { } remove { } }

        public Task RefreshAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return exception is null
                ? Task.CompletedTask
                : Task.FromException(exception);
        }
    }
}
