using FluentAssertions;
using Cadenza.Application.Filesystem;
using Cadenza.Presentation.ViewModels;

namespace Cadenza.Tests;

// Checks preview selection, impacted-file grouping, and execution and reverse command availability.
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
        var token = TestContext.Current.CancellationToken;
        var fixture = new UiTestAudioFolderTransformationExecutionService();
        var first = CreateEntry("first") with
        {
            SourceComponentLength = 10, TargetComponentLength = 11,
            LongestSourcePathLength = 42, LongestTargetPathLength = 43
        };
        var plan = CreatePlan(first, CreateEntry("second"), CreateEntry("blocked", "Target exists."));
        IReadOnlyCollection<string>? approvedIds = null;
        AudioFolderTransformationExecutionResult? completed = null;
        var viewModel = new AudioFolderTransformationPreviewViewModel(
            plan,
            async ids =>
            {
                approvedIds = ids.ToArray();
                completed = await fixture.ExecuteAsync(plan, ids, token);
                return completed;
            },
            async id =>
            {
                var reverse = await fixture.CreateReversePlanAsync(id, token);
                return new AudioFolderTransformationPreviewViewModel(reverse, async ids =>
                    await fixture.ExecuteAsync(reverse, ids, token));
            });
        viewModel.PerformRenameCommand.Execute(null);
        await WaitUntilAsync(() => viewModel.Summary == "UI test operation completed: 2 folders");

        approvedIds.Should().Equal("first", "second");
        viewModel.Entries.Single(entry => entry.EntryId == "second").ExecutionStatus
            .Should().Contain("Completed and verified");
        viewModel.PerformRenameCommand.CanExecute(null).Should().BeFalse();
        viewModel.PreviewReverseCommand.CanExecute(null).Should().BeTrue();

        AudioFolderTransformationPreviewViewModel? requested = null;
        viewModel.ReversePreviewRequested += (_, eventArgs) => requested = eventArgs.Preview;
        viewModel.PreviewReverseCommand.Execute(null);
        await WaitUntilAsync(() => requested is not null);

        var reversePlan = requested!.Plan;
        reversePlan.ReverseOfOperationId.Should().Be(completed!.OperationId);
        reversePlan.Target.Should().Be(AudioFolderTransformationTarget.Leading);
        reversePlan.Entries.Select(entry => entry.EntryId).Should().BeEquivalentTo("first", "second");
        var reversed = reversePlan.Entries.Single(entry => entry.EntryId == first.EntryId);
        reversed.SourceRelativePath.Should().Be(first.TargetRelativePath);
        reversed.TargetRelativePath.Should().Be(first.SourceRelativePath);
        reversed.SourcePath.Should().Be(first.TargetPath);
        reversed.TargetPath.Should().Be(first.SourcePath);
        reversed.Identity!.Format.Should().Be(AudioFolderNamingFormat.TrailingHash);
        reversed.CatalogDiscId.Should().Be(first.CatalogDiscId);
        reversed.InventoryFingerprint.Should().Be(first.InventoryFingerprint);
        reversed.PhysicalFilePaths.Should().Equal(first.PhysicalFilePaths);
        reversed.SourceComponentLength.Should().Be(first.TargetComponentLength);
        reversed.TargetComponentLength.Should().Be(first.SourceComponentLength);
        reversed.LongestSourcePathLength.Should().Be(first.LongestTargetPathLength);
        reversed.LongestTargetPathLength.Should().Be(first.LongestSourcePathLength);

        requested.PerformRenameCommand.CanExecute(null).Should().BeTrue();
        requested.PerformRenameCommand.Execute(null);
        await WaitUntilAsync(() => requested.Summary == "UI test operation completed: 2 folders");
    }

    [Fact]
    public async Task Fixture_reversal_requires_a_known_operation_and_only_includes_completed_approvals()
    {
        var token = TestContext.Current.CancellationToken;
        var fixture = new UiTestAudioFolderTransformationExecutionService();
        var plan = CreatePlan(CreateEntry("approved"), CreateEntry("unapproved"), CreateEntry("blocked", "Target exists."));

        await FluentActions.Awaiting(() => fixture.ExecuteAsync(plan, ["blocked"], token))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("*rejected*");
        var completed = await fixture.ExecuteAsync(plan, ["APPROVED"], token);
        var reverse = await fixture.CreateReversePlanAsync(completed.OperationId, token);
        reverse.Entries.Should().ContainSingle().Which.EntryId.Should().Be("approved");

        await FluentActions.Awaiting(() => fixture.CreateReversePlanAsync(Guid.Empty, token))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("*was not found*");
        await FluentActions.Awaiting(() => fixture.CreateReversePlanAsync(completed.OperationId, new CancellationToken(true)))
            .Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task Execution_exception_is_shown_and_blocks_unsafe_immediate_retry()
    {
        var viewModel = new AudioFolderTransformationPreviewViewModel(
            CreatePlan(CreateEntry("first")),
            _ => throw new IOException("Database outcome is uncertain."));
        viewModel.PerformRenameCommand.Execute(null);
        await WaitUntilAsync(() => viewModel.Summary.Contains("Restart Cadenza", StringComparison.Ordinal));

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

    private static Task WaitUntilAsync(Func<bool> condition) =>
        TestWait.UntilAsync(condition, timeout: TimeSpan.FromSeconds(2));
}
