using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows.Controls;
using FluentAssertions;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Presentation.Services;
using Cadenza.Presentation.ViewModels;

namespace Cadenza.Tests;

// Exercises application-wide selection, unsaved editor decisions, and configured row activation.
public sealed class EditorSelectionChangeRuleTests
{
    [Fact]
    public async Task Search_does_not_prompt_for_unsaved_editor_changes()
    {
        var fixture = await CreateFixtureAsync();
        await fixture.OpenEditorForFirstRowAsync();
        fixture.ViewModel.Editor.SelectedTrack!.Title = "Unsaved";

        fixture.ViewModel.Browser.SearchText = "beethoven";
        await WaitUntilAsync(() => fixture.ViewModel.Browser.LibraryRows.Any(row => row.DiscTitle.Contains("Beethoven")));

        fixture.Prompt.RequestCount.Should().Be(0);
        fixture.ViewModel.Editor.SelectedDisc!.Title.Should().Be("Bela Bartok");
        fixture.ViewModel.Editor.SelectedTrack!.Title.Should().Be("Unsaved");
    }

    [Fact]
    public async Task Selection_editor_command_opens_full_editor_for_single_track_row()
    {
        var fixture = await CreateFixtureAsync();

        fixture.ViewModel.OpenSelectionEditorCommand.CanExecute(null).Should().BeFalse();

        fixture.ViewModel.SelectRows(new[]
        {
            Row(10, 100, "Bela Bartok", "Concerto for Orchestra", trackId: 1000)
        });

        fixture.ViewModel.OpenSelectionEditorCommand.CanExecute(null).Should().BeTrue();

        fixture.ViewModel.OpenSelectionEditorCommand.Execute(null);
        await WaitUntilAsync(() => fixture.ViewModel.Editor.IsEditorOpen);

        fixture.ViewModel.Editor.ModeTitle.Should().Be("Edit Music");
        fixture.ViewModel.Editor.IsTrackTitleVisible.Should().BeTrue();
        fixture.ViewModel.Editor.IsOpusVisible.Should().BeTrue();
        fixture.ViewModel.OpenSelectionEditorCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task Configured_catalog_double_click_opens_the_selected_row_in_the_editor()
    {
        var fixture = await CreateFixtureAsync();
        fixture.ViewModel.InteractionSettings.SelectOpenInEditorCommand.Execute(null);
        fixture.ViewModel.SelectRows(new[]
        {
            Row(10, 100, "Bela Bartok", "Concerto for Orchestra", trackId: 1000)
        });

        fixture.ViewModel.CatalogRowDoubleClickCommand.CanExecute(null).Should().BeTrue();

        fixture.ViewModel.CatalogRowDoubleClickCommand.Execute(null);
        await WaitUntilAsync(() => fixture.ViewModel.Editor.IsEditorOpen);

        fixture.ViewModel.Editor.SelectedDisc!.Title.Should().Be("Bela Bartok");
        fixture.ViewModel.Editor.SelectedTrack!.Title.Should().Be("Concerto for Orchestra");
    }

    [Theory]
    [InlineData(EditorSelectionChangeChoice.Cancel)]
    [InlineData(EditorSelectionChangeChoice.Discard)]
    public async Task Folder_tree_editor_change_honors_the_unsaved_changes_prompt(EditorSelectionChangeChoice choice)
    {
        var now = DateTime.UtcNow;
        var root = new AudioStorageRoot("NeoclassicalMusic", "Music", @"C:\Test\NEOCLASSICAL",
            AudioStorageRootRole.Curated, 0);
        var folder = new AudioDiscLocationObservation(root.Key, "0200 Beethoven", 200, null,
            AudioFolderNamingFormat.Leading, AudioLocationStatus.Known, 20, now, now);
        var file = new AudioFileLocationObservation(folder, "07 - Symphony No. 5.flac", 7,
            AudioLocationStatus.Known, now, now);
        var track = new AudioCatalogTrack(20, 200, "Beethoven Symphonies", 2000, 1,
            "Symphony No. 5", "Neoclassical");
        var snapshot = new EditorFolderTreeSnapshot(new AudioLocationSnapshotState(now, [root], [track], [folder], [file]));
        var fixture = await CreateFixtureAsync(choice, new AudioLocationPresentationService(snapshot, new UnusedScanService()));
        await fixture.OpenEditorForFirstRowAsync();
        fixture.ViewModel.Browser.SelectedView = fixture.ViewModel.Browser.ViewOptions.Single(view =>
            view.GenreFilter == "Neoclassical" && view.Name == "folder tree");
        var workspace = fixture.ViewModel.FolderTree!;
        await workspace.EnsurePreparedAsync();
        var pane = workspace.DockedPanes.Single();
        await WaitUntilAsync(() => pane.Rows.Count == 1);

        fixture.ViewModel.Editor.SelectedTrack!.Title = "Unsaved work";
        pane.SetSelectedRows([pane.Rows.Single()]);
        pane.EditCatalogEntryCommand.CanExecute(null).Should().BeTrue();
        pane.EditCatalogEntryCommand.Execute(null);
        await WaitUntilAsync(() => pane.EditCatalogEntryCommand.CanExecute(null));

        fixture.Prompt.RequestCount.Should().Be(1);
        var cancelled = choice == EditorSelectionChangeChoice.Cancel;
        fixture.ViewModel.Editor.SelectedTrack!.Title.Should().Be(cancelled ? "Unsaved work" : "Symphony No. 5");
        fixture.ViewModel.Editor.HasUnsavedChanges.Should().Be(cancelled);
    }

    [Fact]
    public async Task Folder_tree_catalog_only_error_opens_the_exact_track_without_a_filepath()
    {
        var track = new AudioCatalogTrack(20, 200, "Beethoven Symphonies", 2000, 1, "Symphony No. 5", "Neoclassical");
        var issue = new CatalogRepairIssue("Enter a composer or performer.", 200, 1, "Neoclassical",
            DiscId: track.DiscId, TrackId: track.TrackId);
        var state = new AudioLocationSnapshotState(DateTime.UtcNow, [], [track], [], []) { RepairIssues = [issue] };
        var fixture = await CreateFixtureAsync(audioLocations: new AudioLocationPresentationService(
            new EditorFolderTreeSnapshot(state), new UnusedScanService()));
        fixture.ViewModel.Browser.SelectedView = fixture.ViewModel.Browser.ViewOptions.Single(view =>
            view.GenreFilter == "Neoclassical" && view.Name == "folder tree");
        var workspace = fixture.ViewModel.FolderTree!;
        await workspace.EnsurePreparedAsync();
        var pane = workspace.DockedPanes.Single(item => item.IsErrors);
        workspace.SelectedPane = pane;
        var row = pane.Rows.Should().ContainSingle().Which;
        pane.SetSelectedRows([row]);
        pane.SelectedRepairReason.Should().Be(issue.Reason);
        pane.EditCatalogEntryCommand.CanExecute(null).Should().BeTrue();
        pane.RevealInFileManagerCommand.CanExecute(null).Should().BeFalse();
        pane.RefreshSelectedCommand.CanExecute(null).Should().BeFalse();

        pane.EditCatalogEntryCommand.Execute(null);
        await WaitUntilAsync(() => fixture.ViewModel.Editor.IsEditorOpen);
        fixture.ViewModel.Editor.SelectedTrack!.Id.Should().Be(track.TrackId);
    }

    [Fact]
    public async Task Selection_editor_command_opens_selection_editor_for_multiple_track_rows()
    {
        var fixture = await CreateFixtureAsync();

        fixture.ViewModel.SelectRows(new[] { fixture.FirstRow, fixture.SecondRow });

        fixture.ViewModel.OpenSelectionEditorCommand.Execute(null);
        await WaitUntilAsync(() => fixture.ViewModel.Editor.IsEditorOpen);

        fixture.ViewModel.Editor.ModeTitle.Should().Be("Edit Selection");
        fixture.ViewModel.Editor.IsTrackTitleVisible.Should().BeFalse();
        fixture.ViewModel.Editor.IsOpusVisible.Should().BeFalse();
        fixture.ViewModel.OpenSelectionEditorCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task Editor_reload_uses_requested_row_when_selected_items_snapshot_is_stale()
    {
        var fixture = await CreateFixtureAsync();

        fixture.ViewModel.SelectRows(new[] { fixture.FirstRow });
        await fixture.ViewModel.OpenEditorForSelectedRowsAsync();
        await WaitUntilAsync(() => fixture.ViewModel.Editor.SelectedDisc?.Title == "Bela Bartok");

        fixture.ViewModel.Browser.SelectedRow = fixture.SecondRow;

        await WaitUntilAsync(() => fixture.ViewModel.Editor.SelectedDisc?.Title == "Beethoven Symphonies");
        fixture.Prompt.RequestCount.Should().Be(0);
    }

    [Fact]
    public async Task Selection_editor_refreshes_when_selected_rows_change_without_unsaved_changes()
    {
        var fixture = await CreateFixtureAsync();

        fixture.ViewModel.SelectRows(new[] { fixture.FirstRow, fixture.SecondRow });
        await fixture.ViewModel.OpenEditorForSelectedRowsAsync();
        await WaitUntilAsync(() => fixture.ViewModel.Editor.ModeTitle == "Edit Selection");
        fixture.ViewModel.Editor.ModeTitle.Should().Be("Edit Selection");

        await fixture.ViewModel.SelectRowsAndRefreshSelectionEditorAsync(new[] { fixture.SecondRow });

        fixture.ViewModel.Editor.SelectedDisc!.Title.Should().Be("Beethoven Symphonies");
        fixture.ViewModel.Editor.ModeTitle.Should().Be("Edit Music");
        fixture.ViewModel.Editor.IsTrackTitleVisible.Should().BeTrue();
        fixture.Prompt.RequestCount.Should().Be(0);
    }

    [Fact]
    public async Task Rapid_single_row_changes_keep_the_latest_editor_and_selection_identity()
    {
        var fixture = await CreateFixtureAsync();
        await fixture.OpenEditorForFirstRowAsync();
        var thirdRow = Row(30, 300, "Latest Disc", "Latest Track", trackId: 3000);
        fixture.EditingService.Discs[30] = CreateDisc(
            id: 30,
            discIndex: 300,
            trackId: 3000,
            discTitle: "Latest Disc",
            trackTitle: "Latest Track");
        var firstSecondDiscLoadStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirstSecondDiscLoad = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstSecondDiscLoadCompleted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var blockSecondDiscLoad = true;
        fixture.EditingService.BeforeLoadDiscAsync = async discId =>
        {
            if (discId != fixture.SecondRow.DiscId || !blockSecondDiscLoad)
            {
                return;
            }

            blockSecondDiscLoad = false;
            firstSecondDiscLoadStarted.TrySetResult();
            await releaseFirstSecondDiscLoad.Task.WaitAsync(TestContext.Current.CancellationToken);
            firstSecondDiscLoadCompleted.TrySetResult();
        };

        fixture.ViewModel.Browser.SelectedRow = fixture.SecondRow;
        await firstSecondDiscLoadStarted.Task.WaitAsync(
            TimeSpan.FromSeconds(2),
            TestContext.Current.CancellationToken);

        fixture.ViewModel.Browser.SelectedRow = thirdRow;
        await WaitUntilAsync(() => fixture.ViewModel.Editor.SelectedDisc?.Id == thirdRow.DiscId);

        releaseFirstSecondDiscLoad.TrySetResult();
        await firstSecondDiscLoadCompleted.Task.WaitAsync(
            TimeSpan.FromSeconds(2),
            TestContext.Current.CancellationToken);

        fixture.ViewModel.Browser.SelectedRow = fixture.SecondRow;
        await WaitUntilAsync(() => fixture.ViewModel.Editor.SelectedDisc?.Id == fixture.SecondRow.DiscId);

        fixture.ViewModel.Editor.SelectedTrack!.Id.Should().Be(fixture.SecondRow.TrackId);
    }

    [Fact]
    public async Task Search_navigation_that_changes_disc_prompts_for_unsaved_editor_changes_after_resolving_result_row()
    {
        var fixture = await CreateFixtureAsync(EditorSelectionChangeChoice.Cancel);
        await fixture.OpenEditorForFirstRowAsync();
        fixture.ViewModel.Editor.SelectedTrack!.Title = "Unsaved";

        fixture.ViewModel.Browser.SearchText = "beethoven";
        await WaitUntilAsync(() => fixture.ViewModel.Browser.LibraryRows.Any(row => row.DiscTitle.Contains("Beethoven")));
        fixture.Prompt.RequestCount.Should().Be(0);

        fixture.ViewModel.Browser.SelectedRow = fixture.SecondRow;
        await WaitUntilAsync(() => fixture.ViewModel.Browser.SelectedRow?.DiscId == fixture.FirstRow.DiscId);

        fixture.Prompt.RequestCount.Should().Be(1);
        fixture.ViewModel.Editor.SelectedDisc!.Title.Should().Be("Bela Bartok");
        fixture.ViewModel.Editor.SelectedTrack!.Title.Should().Be("Unsaved");
    }

    [Fact]
    public async Task Selection_change_discard_loads_new_selected_disc()
    {
        var fixture = await CreateFixtureAsync(EditorSelectionChangeChoice.Discard);
        await fixture.OpenEditorForFirstRowAsync();
        fixture.ViewModel.Editor.SelectedTrack!.Title = "Unsaved";

        fixture.ViewModel.Browser.SelectedRow = fixture.SecondRow;
        await WaitUntilAsync(() => fixture.ViewModel.Editor.SelectedDisc?.Title == "Beethoven Symphonies");

        fixture.Prompt.RequestCount.Should().Be(1);
        fixture.EditingService.UpdatedTracks.Should().BeEmpty();
        fixture.ViewModel.Browser.SelectedRow!.DiscId.Should().Be(fixture.SecondRow.DiscId);
    }

    [Fact]
    public async Task Selection_change_cancel_restores_previous_selection_and_editor_contents()
    {
        var fixture = await CreateFixtureAsync(EditorSelectionChangeChoice.Cancel);
        await fixture.OpenEditorForFirstRowAsync();
        fixture.ViewModel.Editor.SelectedTrack!.Title = "Unsaved";

        fixture.ViewModel.Browser.SelectedRow = fixture.SecondRow;
        await WaitUntilAsync(() => fixture.ViewModel.Browser.SelectedRow?.DiscId == fixture.FirstRow.DiscId);

        fixture.Prompt.RequestCount.Should().Be(1);
        fixture.ViewModel.Editor.SelectedDisc!.Title.Should().Be("Bela Bartok");
        fixture.ViewModel.Editor.SelectedTrack!.Title.Should().Be("Unsaved");
    }

    [Fact]
    public async Task Selection_change_save_failure_restores_previous_selection_and_keeps_current_editor()
    {
        var fixture = await CreateFixtureAsync(EditorSelectionChangeChoice.Save);
        await fixture.OpenEditorForFirstRowAsync();
        fixture.EditingService.ThrowOnSave = new CadenzaValidationException(new[] { "Track 1 title is required." });
        fixture.ViewModel.Editor.SelectedTrack!.Title = "";

        fixture.ViewModel.Browser.SelectedRow = fixture.SecondRow;
        await WaitUntilAsync(() => fixture.ViewModel.Browser.SelectedRow?.DiscId == fixture.FirstRow.DiscId);

        fixture.Prompt.RequestCount.Should().Be(1);
        fixture.ViewModel.Editor.SelectedDisc!.Title.Should().Be("Bela Bartok");
        fixture.ViewModel.Editor.SelectedTrack!.Title.Should().Be("");
    }

    [Fact]
    public async Task Selection_change_save_success_persists_changes_and_loads_new_selected_disc()
    {
        var fixture = await CreateFixtureAsync(EditorSelectionChangeChoice.Save);
        await fixture.OpenEditorForFirstRowAsync();
        fixture.ViewModel.Editor.SelectedTrack!.Title = "Saved Change";

        fixture.ViewModel.Browser.SelectedRow = fixture.SecondRow;
        await WaitUntilAsync(() => fixture.ViewModel.Editor.SelectedDisc?.Title == "Beethoven Symphonies");

        fixture.Prompt.RequestCount.Should().Be(1);
        fixture.EditingService.UpdatedTracks.Should().ContainSingle()
            .Which.Title.Should().Be("Saved Change");
        fixture.ViewModel.Browser.SelectedRow!.DiscId.Should().Be(fixture.SecondRow.DiscId);
    }

    [Fact]
    public async Task Selection_change_save_success_reloads_browser_rows_before_loading_new_selection()
    {
        var fixture = await CreateFixtureAsync(EditorSelectionChangeChoice.Save);
        await fixture.OpenEditorForFirstRowAsync();
        fixture.EditingService.AfterUpdateTrack = track =>
        {
            fixture.QueryService.Rows[0] = Row(
                fixture.FirstRow.DiscId,
                fixture.FirstRow.DiscIndex,
                fixture.FirstRow.DiscTitle,
                track.Title,
                fixture.FirstRow.TrackId);
        };
        fixture.ViewModel.Editor.SelectedTrack!.Title = "Saved Change";

        fixture.ViewModel.Browser.SelectedRow = fixture.SecondRow;
        await WaitUntilAsync(() => fixture.ViewModel.Editor.SelectedDisc?.Title == "Beethoven Symphonies");

        fixture.ViewModel.Browser.LibraryRows
            .Single(row => row.TrackId == fixture.FirstRow.TrackId)
            .Title.Should().Be("Saved Change");
        fixture.ViewModel.Browser.SelectedRow!.DiscId.Should().Be(fixture.SecondRow.DiscId);
    }

    [Fact]
    public async Task External_editor_close_cancel_keeps_editor_open_with_unsaved_changes()
    {
        var fixture = await CreateFixtureAsync(EditorSelectionChangeChoice.Cancel);
        await fixture.OpenEditorForFirstRowAsync();
        fixture.ViewModel.Editor.SelectedTrack!.Title = "Unsaved";

        var canClose = await fixture.ViewModel.ConfirmEditorExternalCloseAsync();

        canClose.Should().BeFalse();
        fixture.Prompt.RequestCount.Should().Be(1);
        fixture.ViewModel.Editor.IsEditorOpen.Should().BeTrue();
        fixture.ViewModel.Editor.SelectedTrack!.Title.Should().Be("Unsaved");
    }

    [Fact]
    public async Task External_editor_close_discard_allows_close_without_saving()
    {
        var fixture = await CreateFixtureAsync(EditorSelectionChangeChoice.Discard);
        await fixture.OpenEditorForFirstRowAsync();
        fixture.ViewModel.Editor.SelectedTrack!.Title = "Unsaved";

        var canClose = await fixture.ViewModel.ConfirmEditorExternalCloseAsync();

        canClose.Should().BeTrue();
        fixture.Prompt.RequestCount.Should().Be(1);
        fixture.EditingService.UpdatedTracks.Should().BeEmpty();
    }

    [Fact]
    public async Task External_editor_close_save_persists_changes_before_allowing_close()
    {
        var fixture = await CreateFixtureAsync(EditorSelectionChangeChoice.Save);
        await fixture.OpenEditorForFirstRowAsync();
        fixture.ViewModel.Editor.SelectedTrack!.Title = "Saved Change";

        var canClose = await fixture.ViewModel.ConfirmEditorExternalCloseAsync();

        canClose.Should().BeTrue();
        fixture.Prompt.RequestCount.Should().Be(1);
        fixture.EditingService.UpdatedTracks.Should().ContainSingle()
            .Which.Title.Should().Be("Saved Change");
    }

    [Fact]
    public async Task Editor_window_close_save_reloads_browser_rows_before_allowing_close()
    {
        var fixture = await CreateFixtureAsync(EditorSelectionChangeChoice.Save);
        await fixture.OpenEditorForFirstRowAsync();
        fixture.EditingService.AfterUpdateTrack = track =>
        {
            fixture.QueryService.Rows[0] = Row(
                fixture.FirstRow.DiscId,
                fixture.FirstRow.DiscIndex,
                fixture.FirstRow.DiscTitle,
                track.Title,
                fixture.FirstRow.TrackId);
        };
        fixture.ViewModel.Editor.SelectedTrack!.Title = "Saved Change";

        var canClose = await fixture.ViewModel.ConfirmEditorWindowCloseAsync();
        await WaitUntilAsync(() => fixture.ViewModel.Browser.SelectedRow?.Title == "Saved Change");

        canClose.Should().BeTrue();
        fixture.ViewModel.Browser.LibraryRows
            .Single(row => row.TrackId == fixture.FirstRow.TrackId)
            .Title.Should().Be("Saved Change");
        fixture.ViewModel.Browser.SelectedRow!.Title.Should().Be("Saved Change");
        fixture.ViewModel.Editor.IsEditorOpen.Should().BeTrue();
    }

    [Fact]
    public async Task Ok_from_new_track_saves_selects_saved_row_and_does_not_reopen_editor()
    {
        const int newTrackId = 3000;
        var fixture = await CreateFixtureAsync();
        fixture.ViewModel.Browser.SelectedRow = fixture.FirstRow;
        await WaitUntilAsync(() => fixture.ViewModel.Editor.StartNewTrackCommand.CanExecute(null));

        fixture.ViewModel.Editor.StartNewTrackCommand.Execute(null);
        await WaitUntilAsync(() => fixture.ViewModel.Editor.ModeTitle == "New Music");

        fixture.ViewModel.Editor.SelectedTrack!.Title = "Brand New Track";
        fixture.EditingService.NextAddedTrackId = newTrackId;
        fixture.EditingService.AfterAddTrack = track =>
        {
            fixture.QueryService.Rows.Add(Row(
                fixture.FirstRow.DiscId,
                fixture.FirstRow.DiscIndex,
                fixture.FirstRow.DiscTitle,
                track.Title,
                track.Id));
        };

        var releaseUnexpectedReload = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.EditingService.BeforeLoadDiscAsync = _ => releaseUnexpectedReload.Task;

        fixture.ViewModel.Editor.SaveCommand.Execute(null);

        await WaitUntilAsync(() => fixture.EditingService.AddedTracks.Count == 1);
        await WaitUntilAsync(() => fixture.ViewModel.Browser.SelectedRow?.TrackId == newTrackId);
        await WaitUntilAsync(() => !fixture.ViewModel.Editor.IsEditorOpen);

        var unexpectedReloadStarted = fixture.EditingService.DelayedLoadRequestCount > 0;
        releaseUnexpectedReload.TrySetResult();

        if (unexpectedReloadStarted)
        {
            await WaitUntilAsync(() => fixture.ViewModel.Editor.IsEditorOpen);
        }

        fixture.ViewModel.Editor.IsEditorOpen.Should().BeFalse();
        fixture.EditingService.DelayedLoadRequestCount.Should().Be(0);
    }

    [Fact]
    public async Task Retrying_an_unconfirmed_insert_submits_the_same_payload_and_selects_the_saved_track()
    {
        var fixture = await CreateFixtureAsync();
        var editor = fixture.ViewModel.Editor;
        fixture.ViewModel.Browser.SelectedRow = fixture.FirstRow;
        editor.StartNewTrackCommand.Execute(null);
        await WaitUntilAsync(() => editor.IsEditorOpen);
        var draft = editor.SelectedTrack!;
        draft.Title = "Submitted title";
        fixture.EditingService.LoseNextInsertAcknowledgement = true;
        fixture.EditingService.AfterAddTrack = track =>
            fixture.QueryService.Rows.Add(Row(10, 100, "Bela Bartok", track.Title, track.Id));

        (await editor.SaveCurrentAndReloadBrowserSelectionAsync()).Should().BeFalse();

        editor.SelectedTrack.Should().BeSameAs(draft);
        editor.HasUnsavedChanges.Should().BeTrue();
        editor.CanEditFields.Should().BeFalse();
        editor.EditorStatusText.Should().Contain("Save unconfirmed");
        fixture.ViewModel.Browser.SelectedRow!.TrackId.Should().Be(fixture.FirstRow.TrackId);
        draft.Title = "Changed outside the disabled editor fields";

        (await editor.SaveCurrentAndReloadBrowserSelectionAsync()).Should().BeTrue();

        var saved = fixture.EditingService.AddedTracks.Should().ContainSingle().Which;
        saved.Title.Should().Be("Submitted title");
        saved.InsertPortableId.Should().NotBeNull();
        fixture.EditingService.InsertAttempts.Select(track => track.InsertPortableId)
            .Should().Equal(saved.InsertPortableId, saved.InsertPortableId);
        fixture.EditingService.InsertAttempts.Select(track => track.Title)
            .Should().Equal("Submitted title", "Submitted title");
        fixture.ViewModel.Browser.SelectedRow!.TrackId.Should().Be(saved.Id);
        editor.CanEditFields.Should().BeTrue();
    }

    [Fact]
    public async Task Discarding_an_unconfirmed_insert_gives_the_reopened_draft_its_own_identity()
    {
        var fixture = await CreateFixtureAsync(EditorSelectionChangeChoice.Discard);
        var editor = fixture.ViewModel.Editor;
        fixture.ViewModel.Browser.SelectedRow = fixture.FirstRow;
        editor.StartNewTrackCommand.Execute(null);
        await WaitUntilAsync(() => editor.IsEditorOpen);
        fixture.EditingService.LoseNextInsertAcknowledgement = true;

        (await editor.SaveCurrentWithoutBrowserReloadAsync()).Should().BeFalse();
        (await fixture.ViewModel.ConfirmEditorExternalCloseAsync()).Should().BeTrue();
        editor.CloseEditor();
        editor.StartNewTrackCommand.Execute(null);
        await WaitUntilAsync(() => editor.IsEditorOpen);
        fixture.EditingService.NextAddedTrackId++;
        editor.CanEditFields.Should().BeTrue();

        (await editor.SaveCurrentWithoutBrowserReloadAsync()).Should().BeTrue();

        fixture.Prompt.RequestCount.Should().Be(1);
        fixture.EditingService.AddedTracks.Should().HaveCount(2);
        fixture.EditingService.InsertAttempts.Select(track => track.InsertPortableId).Should().OnlyHaveUniqueItems();
        fixture.EditingService.Discs[fixture.FirstRow.DiscId].Tracks.Should().HaveCount(3);
    }

    [Fact]
    public async Task Ctrl_n_keeps_successive_tracks_in_new_track_mode_during_saved_row_refresh()
    {
        const int firstNewTrackId = 3000;
        const int secondNewTrackId = 3001;
        var fixture = await CreateFixtureAsync();
        fixture.ViewModel.Browser.SelectedRow = fixture.FirstRow;
        await WaitUntilAsync(() => fixture.ViewModel.Editor.StartNewTrackCommand.CanExecute(null));

        fixture.ViewModel.Editor.StartNewTrackCommand.Execute(null);
        await WaitUntilAsync(() => fixture.ViewModel.Editor.ModeTitle == "New Music");

        fixture.ViewModel.Editor.SelectedTrack!.Title = "Symphony no. 2";
        fixture.EditingService.NextAddedTrackId = firstNewTrackId;
        fixture.EditingService.AfterAddTrack = track =>
        {
            fixture.QueryService.Rows.Add(Row(
                fixture.FirstRow.DiscId,
                fixture.FirstRow.DiscIndex,
                fixture.FirstRow.DiscTitle,
                track.Title,
                track.Id));
        };

        var firstLoadStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondLoadStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirstLoad = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var loadRequestCount = 0;
        fixture.EditingService.BeforeLoadDiscAsync = async _ =>
        {
            if (Interlocked.Increment(ref loadRequestCount) == 1)
            {
                firstLoadStarted.TrySetResult();
                await releaseFirstLoad.Task.WaitAsync(TestContext.Current.CancellationToken);
                return;
            }

            secondLoadStarted.TrySetResult();
        };

        fixture.ViewModel.Editor.NewMusicCommand.Execute(null);
        await firstLoadStarted.Task.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);

        await Task.Yield();
        secondLoadStarted.Task.IsCompleted.Should().BeFalse(
            "selecting the row saved by Ctrl+N must not reopen that row in the editor");
        releaseFirstLoad.TrySetResult();

        await WaitUntilAsync(() => fixture.ViewModel.Editor.ModeTitle == "New Music"
            && fixture.ViewModel.Editor.SelectedTrack?.Id == 0);
        await WaitUntilAsync(() => fixture.ViewModel.Editor.NewMusicCommand.CanExecute(null));

        fixture.EditingService.AddedTracks.Should().ContainSingle()
            .Which.Title.Should().Be("Symphony no. 2");
        fixture.EditingService.UpdatedTracks.Should().BeEmpty();

        fixture.ViewModel.Editor.SelectedTrack!.Title = "Symphony no. 3";
        fixture.EditingService.NextAddedTrackId = secondNewTrackId;
        fixture.ViewModel.Editor.NewMusicCommand.Execute(null);

        await WaitUntilAsync(() => fixture.EditingService.AddedTracks.Count == 2);
        fixture.EditingService.AddedTracks.Select(track => track.Title)
            .Should().Equal("Symphony no. 2", "Symphony no. 3");
        fixture.EditingService.AddedTracks.Select(track => track.InsertPortableId)
            .Should().OnlyHaveUniqueItems();
        fixture.EditingService.UpdatedTracks.Should().BeEmpty();
    }

    [Fact]
    public async Task Go_to_disc_prompts_closes_editor_switches_to_music_index_and_selects_first_disc_track()
    {
        var firstDiscFirstTrack = Row(10, 100, "Bela Bartok", "A First Track", trackId: 1000);
        var firstDiscSecondTrack = Row(10, 100, "Bela Bartok", "Z Second Track", trackId: 1001);
        var secondDiscRow = Row(20, 200, "Beethoven Symphonies", "Symphony No. 5", trackId: 2000);
        var queryService = new FakeQueryService(new[] { firstDiscSecondTrack, secondDiscRow, firstDiscFirstTrack });
        var editingService = new FakeEditingService();
        editingService.Discs[10] = CreateDisc(10, 100, 1001, "Bela Bartok", "Z Second Track");
        editingService.Discs[20] = CreateDisc(20, 200, 2000, "Beethoven Symphonies", "Symphony No. 5");
        var prompt = new FakePrompt(EditorSelectionChangeChoice.Discard);
        var viewModel = new MainWindowViewModel(
            queryService,
            editingService,
            new FakeUserSettingsStore(),
            prompt);
        await viewModel.InitializeAsync();
        viewModel.Browser.SelectedView = viewModel.Browser.ViewOptions.Single(option =>
            option.CategoryName == "Music: Baroque"
            && option.Name == "composer");
        await viewModel.Browser.LoadRowsAsync();
        viewModel.Browser.SearchText = "does-not-match";
        await viewModel.Browser.LoadRowsAsync();
        viewModel.Browser.SelectedRow = firstDiscSecondTrack;
        viewModel.Editor.EditSelectionCommand.Execute(null);
        await WaitUntilAsync(() => viewModel.Editor.IsEditorOpen);
        viewModel.Editor.SelectedTrack!.Title = "Unsaved";
        var alignedRows = new List<LibraryViewRow>();
        var eventOrder = new List<string>();
        viewModel.Browser.SelectedRowAlignedToTopRequested += (_, row) => alignedRows.Add(row);
        viewModel.Browser.SelectedRowAlignedToTopRequested += (_, _) => eventOrder.Add("aligned");
        viewModel.Editor.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(DiscEditorWorkspaceViewModel.IsEditorOpen)
                && !viewModel.Editor.IsEditorOpen)
            {
                eventOrder.Add("editor-closed");
            }
        };

        await viewModel.GoToCurrentEditorDiscAsync();

        prompt.RequestCount.Should().Be(1);
        viewModel.Editor.IsEditorOpen.Should().BeFalse();
        viewModel.Browser.SearchText.Should().BeEmpty();
        viewModel.Browser.SelectedView.Should().Match<LibraryViewOption>(view =>
            view.CategoryName == "Music"
            && view.Name == "index"
            && view.GenreFilter == null);
        viewModel.Browser.SelectedRow.Should().NotBeNull();
        viewModel.Browser.SelectedRow!.TrackId.Should().Be(firstDiscFirstTrack.TrackId);
        alignedRows.Should().ContainSingle()
            .Which.TrackId.Should().Be(firstDiscFirstTrack.TrackId);
        eventOrder.Should().Equal("aligned", "editor-closed");
    }

    [Fact]
    public async Task External_editor_close_save_failure_keeps_editor_open()
    {
        var fixture = await CreateFixtureAsync(EditorSelectionChangeChoice.Save);
        await fixture.OpenEditorForFirstRowAsync();
        fixture.EditingService.ThrowOnSave = new CadenzaValidationException(new[] { "Track 1 title is required." });
        fixture.ViewModel.Editor.SelectedTrack!.Title = "";

        var canClose = await fixture.ViewModel.ConfirmEditorExternalCloseAsync();

        canClose.Should().BeFalse();
        fixture.Prompt.RequestCount.Should().Be(1);
        fixture.ViewModel.Editor.IsEditorOpen.Should().BeTrue();
        fixture.ViewModel.Editor.SelectedTrack!.Title.Should().Be("");
    }

    private static async Task<Fixture> CreateFixtureAsync(
        EditorSelectionChangeChoice promptChoice = EditorSelectionChangeChoice.Cancel,
        AudioLocationPresentationService? audioLocations = null)
    {
        var firstRow = Row(10, 100, "Bela Bartok", "Concerto for Orchestra", trackId: 1000);
        var secondRow = Row(20, 200, "Beethoven Symphonies", "Symphony No. 5", trackId: 2000);
        var queryService = new FakeQueryService(new[] { firstRow, secondRow });
        var editingService = new FakeEditingService();
        editingService.Discs[10] = CreateDisc(10, 100, 1000, "Bela Bartok", "Concerto for Orchestra");
        editingService.Discs[20] = CreateDisc(20, 200, 2000, "Beethoven Symphonies", "Symphony No. 5");
        var prompt = new FakePrompt(promptChoice);
        var viewModel = new MainWindowViewModel(
            queryService,
            editingService,
            new FakeUserSettingsStore(),
            prompt,
            audioLocations: audioLocations);

        await viewModel.InitializeAsync();

        return new Fixture(viewModel, editingService, queryService, prompt, firstRow, secondRow);
    }

    // Supplies the catalog-linked file row without a scan or live catalog.
    private sealed class EditorFolderTreeSnapshot(AudioLocationSnapshotState state) : IAudioLocationSnapshot
    {
        public AudioLocationSnapshotState Current { get; } = state;
        public event EventHandler<AudioLocationSnapshotPublishedEventArgs>? Published { add { } remove { } }
        public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    // Opening the editor must use the shared filepath observations without scanning.
    private sealed class UnusedScanService : IAudioLocationScanService
    {
        public Task<AudioLocationScanResult> ScanAsync(
            AudioLocationScanRequest request,
            CancellationToken cancellationToken = default,
            IProgress<AudioLocationScanProgress>? progress = null,
            AudioLocationSnapshotRefreshMode snapshotRefreshMode = AudioLocationSnapshotRefreshMode.AfterScan,
            bool waitForAvailability = false) => throw new NotSupportedException();
    }

    // Combines the shell, two saved rows, and controllable edit and prompt services for transition tests.
    private sealed record Fixture(
        MainWindowViewModel ViewModel,
        FakeEditingService EditingService,
        FakeQueryService QueryService,
        FakePrompt Prompt,
        LibraryViewRow FirstRow,
        LibraryViewRow SecondRow)
    {
        // Opens the first track through the shell so the test begins from a real accepted editor selection.
        public async Task OpenEditorForFirstRowAsync()
        {
            ViewModel.Browser.SelectedRow = FirstRow;
            ViewModel.Editor.EditSelectionCommand.Execute(null);
            await WaitUntilAsync(() => ViewModel.Editor.SelectedDisc is not null);
        }
    }

    private static LibraryViewRow Row(
        int discId,
        int discIndex,
        string discTitle,
        string trackTitle,
        int? trackId = null)
    {
        return new LibraryViewRow(
            discId,
            trackId ?? discId * 10,
            discIndex,
            discTitle,
            "Category",
            null,
            trackTitle,
            null,
            null,
            null,
            null,
            "baroque");
    }

    private static DiscEditorModel CreateDisc(
        int id,
        int discIndex,
        int trackId,
        string discTitle,
        string trackTitle)
    {
        var disc = new DiscEditorModel
        {
            Id = id,
            DiscIndex = discIndex,
            Title = discTitle,
            Label = "Label"
        };
        disc.Tracks.Add(new TrackEditorModel
        {
            Id = trackId,
            DiscId = id,
            Genre = "Baroque",
            Title = trackTitle,
            Composer = "Composer"
        });
        return disc;
    }

    private static Task WaitUntilAsync(Func<bool> condition) =>
        TestWait.UntilAsync(condition, timeout: TimeSpan.FromSeconds(2));

    // Supplies the requested save, discard, or cancel choice and counts actual prompt requests.
    private sealed class FakePrompt : IEditorSelectionChangePrompt
    {
        private readonly EditorSelectionChangeChoice choice;

        public FakePrompt(EditorSelectionChangeChoice choice)
        {
            this.choice = choice;
        }

        public int RequestCount { get; private set; }

        public Task<EditorSelectionChangeChoice> ConfirmSelectionChangeAsync()
        {
            RequestCount++;
            return Task.FromResult(choice);
        }
    }

    // Serves the fixture's catalog rows so editor transitions can follow browse selections.
    private sealed class FakeQueryService : ICadenzaQueryService
    {
        public FakeQueryService(IEnumerable<LibraryViewRow> rows)
        {
            Rows = rows.ToList();
        }

        public List<LibraryViewRow> Rows { get; }

        public Task<IReadOnlyCollection<DiscSummary>> SearchDiscsAsync(
            string? searchText,
            LibraryViewMode viewMode,
            string? genreFilter,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyCollection<DiscSummary>>(Array.Empty<DiscSummary>());
        }

        public Task<IReadOnlyCollection<LibraryViewRow>> SearchRowsAsync(
            string? searchText,
            LibraryViewMode viewMode,
            string viewName,
            string? genreFilter,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<IReadOnlyCollection<LibraryViewRow>>(FilterRows(searchText).ToArray());
        }

        public async IAsyncEnumerable<LibraryViewRow> StreamRowsAsync(
            string? searchText,
            LibraryViewMode viewMode,
            string viewName,
            string? genreFilter,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            foreach (var row in FilterRows(searchText))
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return row;
                await Task.Yield();
            }
        }

        public Task PreloadCatalogAsync(CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public void InvalidateCatalog()
        {
        }

        private IEnumerable<LibraryViewRow> FilterRows(string? searchText)
        {
            return string.IsNullOrWhiteSpace(searchText)
                ? Rows
                : Rows.Where(row => row.DiscTitle.Contains(searchText, StringComparison.OrdinalIgnoreCase)
                    || row.Title.Contains(searchText, StringComparison.OrdinalIgnoreCase));
        }
    }

    // Captures draft saves and supplies the catalog state observed after a selection transition.
    private sealed class FakeEditingService : ICadenzaEditingService
    {
        public Dictionary<int, DiscEditorModel> Discs { get; } = new();

        public List<TrackEditorModel> UpdatedTracks { get; } = new();

        public List<TrackEditorModel> AddedTracks { get; } = new();

        public List<TrackEditorModel> InsertAttempts { get; } = new();

        public bool LoseNextInsertAcknowledgement { get; set; }

        public Exception? ThrowOnSave { get; set; }

        public int NextAddedTrackId { get; set; } = 3000;

        public Action<TrackEditorModel>? AfterUpdateTrack { get; set; }

        public Action<TrackEditorModel>? AfterAddTrack { get; set; }

        public Func<int, Task>? BeforeLoadDiscAsync { get; set; }

        public int DelayedLoadRequestCount { get; private set; }

        public Task<DiscEditorModel?> GetDiscForEditingAsync(
            int discId,
            CancellationToken cancellationToken = default)
        {
            if (BeforeLoadDiscAsync is not null)
            {
                DelayedLoadRequestCount++;
                return GetDiscForEditingAfterDelayAsync(discId);
            }

            return Task.FromResult(Discs.TryGetValue(discId, out var disc) ? Clone(disc) : null);
        }

        public Task<EditorLookupModel> GetEditorLookupsAsync(
            string? genre,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new EditorLookupModel(
                Array.Empty<string>(),
                Array.Empty<string>(),
                Array.Empty<string>(),
                Array.Empty<string>(),
                Array.Empty<string>()));
        }

        public Task SaveDiscAsync(DiscEditorModel disc, CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task<SavedTrackIdentity> CreateDiscWithTrackAsync(
            DiscEditorModel disc,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new SavedTrackIdentity(disc.Id, disc.Tracks.First().Id));
        }

        public Task<SavedTrackIdentity> AddTrackAsync(
            int discId,
            TrackEditorModel track,
            CancellationToken cancellationToken = default)
        {
            InsertAttempts.Add(CloneTrack(track, track.Id, discId));
            if (AddedTracks.SingleOrDefault(saved => saved.InsertPortableId == track.InsertPortableId) is { } committed)
            {
                return Task.FromResult(new SavedTrackIdentity(discId, committed.Id));
            }

            var savedTrack = CloneTrack(track, NextAddedTrackId, discId);
            Discs[discId].Tracks.Add(CloneTrack(savedTrack, savedTrack.Id, savedTrack.DiscId));
            AddedTracks.Add(savedTrack);
            AfterAddTrack?.Invoke(savedTrack);
            if (LoseNextInsertAcknowledgement)
            {
                LoseNextInsertAcknowledgement = false;
                throw new CadenzaEditorInsertUnconfirmedException(new InvalidOperationException("Lookup unavailable"));
            }

            return Task.FromResult(new SavedTrackIdentity(discId, savedTrack.Id));
        }

        public Task<SavedTrackIdentity> UpdateDiscAndAddTrackAsync(
            DiscEditorModel disc,
            TrackEditorModel track,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new SavedTrackIdentity(disc.Id, track.Id));
        }

        public Task<SavedTrackIdentity> UpdateTrackAsync(
            int discId,
            TrackEditorModel track,
            CancellationToken cancellationToken = default)
        {
            if (ThrowOnSave is not null)
            {
                throw ThrowOnSave;
            }

            UpdatedTracks.Add(track);
            AfterUpdateTrack?.Invoke(track);
            return Task.FromResult(new SavedTrackIdentity(discId, track.Id));
        }

        public Task<SavedTrackIdentity> UpdateDiscAndTrackAsync(
            DiscEditorModel disc,
            TrackEditorModel track,
            CancellationToken cancellationToken = default)
        {
            if (ThrowOnSave is not null)
            {
                throw ThrowOnSave;
            }

            UpdatedTracks.Add(track);
            AfterUpdateTrack?.Invoke(track);
            return Task.FromResult(new SavedTrackIdentity(disc.Id, track.Id));
        }

        public Task<TrackSelectionEditResult> UpdateTrackSelectionAsync(
            TrackSelectionEditModel edit,
            CancellationToken cancellationToken = default)
        {
            if (ThrowOnSave is not null)
            {
                throw ThrowOnSave;
            }

            var firstTrackId = edit.TrackIds.FirstOrDefault();
            return Task.FromResult(new TrackSelectionEditResult(
                edit.TrackIds.Count,
                firstTrackId == 0 ? null : Discs.Values.First().Id,
                firstTrackId == 0 ? null : firstTrackId));
        }

        public Task<DeletePlanModel> PreviewDeleteTracksAsync(
            IReadOnlyCollection<int> trackIds,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new DeletePlanModel(Array.Empty<DeleteTrackModel>(), Array.Empty<DeleteDiscModel>()));
        }

        public Task<DeletePlanModel> PreviewDeleteDiscAsync(
            int discId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new DeletePlanModel(Array.Empty<DeleteTrackModel>(), Array.Empty<DeleteDiscModel>()));
        }

        public Task<DeleteResultModel> DeleteTracksAsync(
            IReadOnlyCollection<int> trackIds,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new DeleteResultModel(0, 0));
        }

        public Task<DeleteResultModel> DeleteDiscAsync(
            int discId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new DeleteResultModel(0, 0));
        }

        private static DiscEditorModel Clone(DiscEditorModel source)
        {
            var result = new DiscEditorModel
            {
                Id = source.Id,
                DiscIndex = source.DiscIndex,
                Title = source.Title,
                Label = source.Label,
                Quality = source.Quality,
                FiledUnder = source.FiledUnder,
                NotesMarkdown = source.NotesMarkdown
            };

            foreach (var track in source.Tracks)
            {
                result.Tracks.Add(new TrackEditorModel
                {
                    Id = track.Id,
                    DiscId = track.DiscId,
                    Genre = track.Genre,
                    Composer = track.Composer,
                    Opus = track.Opus,
                    Title = track.Title,
                    Conductor = track.Conductor,
                    Orchestra = track.Orchestra,
                    PerformedBy = track.PerformedBy,
                    NotesMarkdown = track.NotesMarkdown
                });
            }

            return result;
        }

        private async Task<DiscEditorModel?> GetDiscForEditingAfterDelayAsync(int discId)
        {
            await BeforeLoadDiscAsync!(discId);
            return Discs.TryGetValue(discId, out var disc) ? Clone(disc) : null;
        }

        private static TrackEditorModel CloneTrack(TrackEditorModel source, int trackId, int discId)
        {
            return new TrackEditorModel
            {
                Id = trackId,
                DiscId = discId,
                InsertPortableId = source.InsertPortableId,
                Genre = source.Genre,
                Composer = source.Composer,
                Opus = source.Opus,
                Title = source.Title,
                Conductor = source.Conductor,
                Orchestra = source.Orchestra,
                PerformedBy = source.PerformedBy,
                NotesMarkdown = source.NotesMarkdown
            };
        }
    }

    // Stores only the test's workspace preferences for validating selection and action settings.
    private sealed class FakeUserSettingsStore : IUserSettingsStore
    {
        private Dictionary<string, Dictionary<string, DataGridLength>> columnWidths = new();

        public StoredUiState? State { get; private set; }

        public Dictionary<string, Dictionary<string, DataGridLength>> LoadColumnWidths()
        {
            return columnWidths;
        }

        public void SaveColumnWidths(Dictionary<string, Dictionary<string, DataGridLength>> columnWidths)
        {
            this.columnWidths = columnWidths;
        }

        public StoredUiState? LoadUiState()
        {
            return State;
        }

        public void SaveUiState(StoredUiState state)
        {
            State = state;
        }
    }
}
