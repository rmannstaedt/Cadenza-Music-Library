using FluentAssertions;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Application.Services;

namespace MusicLibrary.Tests;

public sealed class AudioLocationSnapshotPublisherTests
{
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
        result.WarningMessage.Should().Contain("catalog change was saved")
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
        result.WarningMessage.Should().Contain("catalog change was saved");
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

    private sealed class StubSnapshot(Exception? exception = null) : IAudioLocationSnapshot
    {
        public AudioLocationSnapshotState Current { get; } = AudioLocationSnapshotState.Empty;

        public Task RefreshAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return exception is null
                ? Task.CompletedTask
                : Task.FromException(exception);
        }
    }
}
