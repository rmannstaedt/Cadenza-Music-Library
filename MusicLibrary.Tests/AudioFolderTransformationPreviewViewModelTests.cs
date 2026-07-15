using FluentAssertions;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary.Tests;

public sealed class AudioFolderTransformationPreviewViewModelTests
{
    [Fact]
    public void Accepted_entries_start_unchecked_and_rejected_entries_cannot_be_approved()
    {
        var accepted = CreateEntry("accepted");
        var rejected = CreateEntry("rejected", "Target exists.");
        var viewModel = new AudioFolderTransformationPreviewViewModel(
            CreatePlan(accepted, rejected),
            _ => Task.FromResult<AudioFolderTransformationExecutionResult?>(null));

        viewModel.Entries.Should().OnlyContain(entry => !entry.IsApproved);
        viewModel.ApplyCommand.CanExecute(null).Should().BeFalse();

        var acceptedViewModel = viewModel.Entries.Single(entry => entry.EntryId == "accepted");
        acceptedViewModel.IsApproved = true;
        acceptedViewModel.IsApproved.Should().BeTrue();
        viewModel.ApplyCommand.CanExecute(null).Should().BeTrue();

        var rejectedViewModel = viewModel.Entries.Single(entry => entry.EntryId == "rejected");
        rejectedViewModel.IsApproved = true;
        rejectedViewModel.IsApproved.Should().BeFalse();
        rejectedViewModel.CanApprove.Should().BeFalse();
    }

    [Fact]
    public async Task Execution_receives_only_checked_ids_locks_approval_and_enables_reverse_preview()
    {
        IReadOnlyCollection<string>? approvedIds = null;
        var operationId = Guid.NewGuid();
        var reversePlan = CreatePlan(CreateEntry("reverse"));
        var viewModel = new AudioFolderTransformationPreviewViewModel(
            CreatePlan(CreateEntry("first"), CreateEntry("second")),
            ids =>
            {
                approvedIds = ids.ToArray();
                return Task.FromResult<AudioFolderTransformationExecutionResult?>(new(
                    operationId,
                    AudioFolderOperationState.Completed,
                    [new AudioFolderTransformationExecutionEntryResult(
                        "second",
                        AudioFolderOperationEntryState.Completed,
                        "Completed and verified.")],
                    "completed"));
            },
            id => Task.FromResult(reversePlan.ReverseOfOperationId == id
                ? throw new InvalidOperationException()
                : new AudioFolderTransformationPreviewViewModel(reversePlan)));
        viewModel.Entries.Single(entry => entry.EntryId == "second").IsApproved = true;

        viewModel.ApplyCommand.Execute(null);
        await WaitUntilAsync(() => viewModel.Summary == "completed");

        approvedIds.Should().Equal("second");
        viewModel.Entries.Should().OnlyContain(entry => !entry.CanApprove);
        viewModel.Entries.Single(entry => entry.EntryId == "second").ExecutionStatus
            .Should().Contain("Completed and verified");
        viewModel.ApplyCommand.CanExecute(null).Should().BeFalse();
        viewModel.PreviewReverseCommand.CanExecute(null).Should().BeTrue();

        AudioFolderTransformationPreviewViewModel? requested = null;
        viewModel.ReversePreviewRequested += (_, eventArgs) => requested = eventArgs.Preview;
        viewModel.PreviewReverseCommand.Execute(null);
        await WaitUntilAsync(() => requested is not null);
        requested!.Plan.Should().BeSameAs(reversePlan);
    }

    [Fact]
    public async Task Execution_exception_is_shown_and_blocks_unsafe_immediate_retry()
    {
        var viewModel = new AudioFolderTransformationPreviewViewModel(
            CreatePlan(CreateEntry("first")),
            _ => throw new IOException("Database outcome is uncertain."));
        var entry = viewModel.Entries.Single();
        entry.IsApproved = true;

        viewModel.ApplyCommand.Execute(null);
        await WaitUntilAsync(() => viewModel.Summary.Contains("Restart Music Library", StringComparison.Ordinal));

        viewModel.Summary.Should().Contain("Database outcome is uncertain");
        entry.CanApprove.Should().BeFalse();
        viewModel.ApplyCommand.CanExecute(null).Should().BeFalse();
    }

    private static AudioFolderTransformationPlan CreatePlan(
        params AudioFolderTransformationPlanEntry[] entries) =>
        new(Guid.NewGuid(), DateTime.UtcNow, AudioFolderTransformationTarget.TrailingHash, entries);

    private static AudioFolderTransformationPlanEntry CreateEntry(
        string entryId,
        params string[] rejectionReasons) =>
        new(
            entryId,
            "TestRoot",
            AudioStorageRootRole.Curated,
            $"0106 {entryId}",
            $"{entryId} #0106",
            $@"C:\Audio\0106 {entryId}",
            $@"C:\Audio\{entryId} #0106",
            new AudioFolderIdentity(106, entryId, null, AudioFolderNamingFormat.Leading),
            10,
            106,
            ["01 Track.flac"],
            "fingerprint",
            13,
            13,
            40,
            40,
            [],
            rejectionReasons);

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        while (!condition())
        {
            await Task.Delay(10, cancellation.Token);
        }
    }
}
