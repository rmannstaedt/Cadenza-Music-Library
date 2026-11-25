using FluentAssertions;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;

namespace Cadenza.Tests;

// Checks that an explicit location reset persists before publication and reports a read-back failure separately.
public sealed class AudioLocationMaintenanceServiceTests
{
    [Fact]
    public async Task Forget_persists_first_then_publishes_the_updated_snapshot()
    {
        var calls = new List<string>();
        var forgotten = new AudioLocationForgetResult(1, 3);
        var repository = new StubRepository(calls, forgotten);
        var publisher = new StubPublisher(calls, AudioLocationPublicationResult.Success);
        var service = new AudioLocationMaintenanceService(
            repository, publisher, TestAudioLocationOperationAdmission.Instance);
        var targets = new[]
        {
            new AudioLocationForgetTarget("Music", "Composer\\Disc #0100", 100)
        };

        var result = await service.ForgetAsync(targets, TestContext.Current.CancellationToken);

        calls.Should().Equal("repository", "publisher");
        repository.Targets.Should().BeEquivalentTo(targets);
        result.Should().Be(new AudioLocationForgetOperationResult(forgotten, true, null));
    }

    [Fact]
    public async Task Publication_failure_remains_a_warning_after_the_database_delete()
    {
        var calls = new List<string>();
        var warning = "The observation was saved, but the display could not be refreshed.";
        var forgotten = new AudioLocationForgetResult(0, 1);
        var service = new AudioLocationMaintenanceService(
            new StubRepository(calls, forgotten),
            new StubPublisher(calls, AudioLocationPublicationResult.Warning(warning)),
            TestAudioLocationOperationAdmission.Instance);

        var result = await service.ForgetAsync(
            [new AudioLocationForgetTarget("Music", "Composer\\Disc #0100", 100, "01.flac")],
            TestContext.Current.CancellationToken);

        calls.Should().Equal("repository", "publisher");
        result.Forgotten.Should().Be(forgotten);
        result.SnapshotPublished.Should().BeFalse();
        result.WarningMessage.Should().Be(warning);
    }

    // Records which targets the maintenance service clears and when that call completes.
    private sealed class StubRepository(
        List<string> calls,
        AudioLocationForgetResult result) : IAudioFileLocationRepository
    {
        public IReadOnlyCollection<AudioLocationForgetTarget> Targets { get; private set; } = [];

        public Task<AudioLocationSnapshotState> LoadSnapshotAsync(
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task ReconcileScanAsync(
            AudioLocationScanRequest request,
            AudioLocationScanResult result,
            string observedRootPath,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<AudioLocationForgetResult> ForgetLocationsAsync(
            IReadOnlyCollection<AudioLocationForgetTarget> targets,
            CancellationToken cancellationToken = default)
        {
            calls.Add("repository");
            Targets = targets.ToArray();
            return Task.FromResult(result);
        }
    }

    // Records the publication order and provides a selected success or warning outcome.
    private sealed class StubPublisher(
        List<string> calls,
        AudioLocationPublicationResult result) : IAudioLocationSnapshotPublisher
    {
        public event EventHandler<AudioLocationPublicationWarningEventArgs>? PublicationWarning
        {
            add { }
            remove { }
        }

        public Task<AudioLocationPublicationResult> PublishAsync(
            CancellationToken cancellationToken = default)
        {
            calls.Add("publisher");
            return Task.FromResult(result);
        }
    }
}
