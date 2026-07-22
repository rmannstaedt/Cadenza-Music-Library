using FluentAssertions;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary.Tests;

public sealed class AudioFolderTransformationPreviewViewModelTests
{
    [Fact]
    public void Perform_rename_is_available_when_the_preview_contains_a_ready_entry()
    {
        var ready = CreateEntry("ready");
        var blocked = CreateEntry("blocked", "Target exists.");
        var viewModel = new AudioFolderTransformationPreviewViewModel(
            CreatePlan(ready, blocked),
            _ => Task.FromResult<AudioFolderTransformationExecutionResult?>(null));

        var readyEntry = viewModel.Entries.Single(entry => entry.EntryId == "ready");
        readyEntry.IsReady.Should().BeTrue();
        readyEntry.Status.Should().Be("Ready");
        var blockedEntry = viewModel.Entries.Single(entry => entry.EntryId == "blocked");
        blockedEntry.IsReady.Should().BeFalse();
        blockedEntry.Status.Should().Be("Blocked");
        blockedEntry.RejectionReasons.Should().Be("Target exists.");
        blockedEntry.SafetyResultHeading.Should().Be("Blocked because");
        blockedEntry.SafetyResultDetail.Should().Be("Target exists.");
        viewModel.PerformRenameCommand.CanExecute(null).Should().BeTrue();

        var blockedOnly = new AudioFolderTransformationPreviewViewModel(
            CreatePlan(blocked),
            _ => Task.FromResult<AudioFolderTransformationExecutionResult?>(null));
        blockedOnly.PerformRenameCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public void Affected_files_show_every_folder_by_default_and_filter_with_folder_selection()
    {
        var first = CreateEntryWithFiles("first", "01 First.flac", "cover.jpg");
        var second = CreateEntryWithFiles("second", "01 Second.flac");
        var viewModel = new AudioFolderTransformationPreviewViewModel(CreatePlan(first, second));

        viewModel.SelectedEntry.Should().BeNull();
        viewModel.AffectedFilesHeading.Should().Be("Affected physical files — all folders (3)");
        viewModel.AffectedFileGroups.Should().HaveCount(2);
        viewModel.AffectedFileGroups.SelectMany(group => group.FilePaths)
            .Should().Equal("01 First.flac", "cover.jpg", "01 Second.flac");
        viewModel.AffectedFileGroups.First().FolderLabel
            .Should().Contain("Disc ID 0106").And.Contain(@"C:\Audio\0106 first");

        viewModel.SelectedEntry = viewModel.Entries.Single(entry => entry.EntryId == "second");

        viewModel.SelectedEntry.SafetyResultHeading.Should().Be("Ready to rename");
        viewModel.SelectedEntry.SafetyResultDetail.Should().Be("All planning checks passed.");
        viewModel.SelectedEntry.Warnings.Should().Be("none");
        viewModel.SelectedEntry.ExecutionStatus.Should().Be("Not yet performed");
        viewModel.AffectedFilesHeading.Should().Be("Affected physical files — Disc ID 0106 (1)");
        viewModel.AffectedFileGroups.Should().ContainSingle()
            .Which.FilePaths.Should().Equal("01 Second.flac");

        viewModel.SelectedEntry = null;
        viewModel.AffectedFileGroups.Should().HaveCount(2);
    }

    [Fact]
    public async Task Execution_receives_every_ready_id_and_enables_reverse_preview()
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
                    [
                        new AudioFolderTransformationExecutionEntryResult(
                            "first",
                            AudioFolderOperationEntryState.Completed,
                            "Completed and verified."),
                        new AudioFolderTransformationExecutionEntryResult(
                            "second",
                            AudioFolderOperationEntryState.Completed,
                            "Completed and verified.")
                    ],
                    "completed"));
            },
            id => Task.FromResult(reversePlan.ReverseOfOperationId == id
                ? throw new InvalidOperationException()
                : new AudioFolderTransformationPreviewViewModel(reversePlan)));
        viewModel.PerformRenameCommand.Execute(null);
        await WaitUntilAsync(() => viewModel.Summary == "completed");

        approvedIds.Should().Equal("first", "second");
        viewModel.Entries.Single(entry => entry.EntryId == "second").ExecutionStatus
            .Should().Contain("Completed and verified");
        viewModel.PerformRenameCommand.CanExecute(null).Should().BeFalse();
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
        viewModel.PerformRenameCommand.Execute(null);
        await WaitUntilAsync(() => viewModel.Summary.Contains("Restart Music Library", StringComparison.Ordinal));

        viewModel.Summary.Should().Contain("Database outcome is uncertain");
        viewModel.PerformRenameCommand.CanExecute(null).Should().BeFalse();
    }

    private static AudioFolderTransformationPlan CreatePlan(
        params AudioFolderTransformationPlanEntry[] entries) =>
        new(Guid.NewGuid(), DateTime.UtcNow, AudioFolderTransformationTarget.TrailingHash, entries);

    private static AudioFolderTransformationPlanEntry CreateEntry(
        string entryId,
        params string[] rejectionReasons) =>
        CreateEntry(entryId, ["01 Track.flac"], rejectionReasons);

    private static AudioFolderTransformationPlanEntry CreateEntryWithFiles(
        string entryId,
        params string[] physicalFilePaths) =>
        CreateEntry(entryId, physicalFilePaths, []);

    private static AudioFolderTransformationPlanEntry CreateEntry(
        string entryId,
        IReadOnlyCollection<string> physicalFilePaths,
        IReadOnlyCollection<string> rejectionReasons) =>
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
            physicalFilePaths,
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
