using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using System.Data.Common;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;
using Cadenza.Infrastructure.Filesystem;
using Cadenza.Infrastructure.Persistence;
using Cadenza.Presentation.Services;
using Cadenza.Presentation.ViewModels;

namespace Cadenza.Tests;

// Exercises owner-managed folder placement with the real scanner and disposable SQL state.
public sealed class AudioFolderMoveWorkflowTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Committed_genre_batches_recover_the_same_updates_and_blocked_discs(bool verificationUnavailable)
    {
        var token = TestContext.Current.CancellationToken;
        var fault = new GenreCommitFault();
        await using var fixture = await WorkflowFixture.CreateAsync(token, commitFault: fault);
        await fixture.SeedHistoricalCreditlessTrackAsync(token);
        var editing = fixture.CreateEditingService();
        var source = (await editing.GetDiscForEditingAsync(fixture.OriginalDiscId, token))!.Tracks.Single();
        var ordinaryDiscId = await fixture.AddDiscAsync(124, token);
        var oldFolder = fixture.CreateFolder(fixture.Baroque, "0123 Album", "01 - Creditless.flac");
        var ordinaryFolder = fixture.CreateFolder(fixture.Baroque, "0124 Album", "01 - Ordinary.flac");
        await fixture.ScanAsync(fixture.Baroque, token);
        Directory.Move(oldFolder, Path.Combine(fixture.Classical.RootPath, Path.GetFileName(oldFolder)));
        Directory.Move(ordinaryFolder, Path.Combine(fixture.Classical.RootPath, Path.GetFileName(ordinaryFolder)));
        var scans = await fixture.ScanAllAsync(scanSourceFirst: true, token);
        var batchId = Guid.NewGuid();
        fault.FailNextCommit(() => fixture.ContextsUnavailable = verificationUnavailable);

        var outcome = await fixture.ApplyClassicalBatchAsync(batchId, scans, token);
        fixture.ContextsUnavailable = false;
        if (verificationUnavailable)
        {
            outcome.WarningMessage.Should().Contain("could not confirm");
        }
        else
        {
            outcome.UpdatedDiscIds.Should().Equal(ordinaryDiscId);
            outcome.RepairDiscIds.Should().Equal(fixture.OriginalDiscId);
        }

        var committedTimestamp = await fixture.ReadTrackTimestampAsync(ordinaryDiscId, token);
        var confirmed = await fixture.ApplyClassicalBatchAsync(batchId, scans, token);
        confirmed.UpdatedDiscIds.Should().Equal(ordinaryDiscId);
        confirmed.RepairDiscIds.Should().Equal(fixture.OriginalDiscId);
        (await fixture.ReadTrackTimestampAsync(ordinaryDiscId, token)).Should().Be(committedTimestamp);
        await fixture.Snapshot.RefreshAsync(token);
        fixture.Snapshot.Current.CatalogTracks.Single(track => track.DiscId == fixture.OriginalDiscId)
            .Genre.Should().Be(EnumDisplay.FromTrackGenre(TrackGenre.SoundsOther));
        fixture.Snapshot.Current.CatalogTracks.Single(track => track.DiscId == ordinaryDiscId)
            .Genre.Should().Be(nameof(TrackGenre.Classical));
        var pending = fixture.Snapshot.Current.GenreMoves.Should().ContainSingle().Which;
        pending.DestinationGenre.Should().Be(TrackGenre.Classical);
        pending.DestinationStillBound.Should().BeTrue();
        fixture.Snapshot.Current.RepairIssues.Should().ContainSingle(issue => issue.IsGenreMove)
            .Which.TrackId.Should().Be(source.Id);

        var destinationRows = await fixture.LoadCatalogRowsAsync("Classical", token);
        destinationRows.Should().ContainSingle(row => row.DiscId == fixture.OriginalDiscId)
            .Which.Subcategory.Should().BeNull();
        (await fixture.LoadCatalogRowsAsync("SoundsOther", token)).Should().ContainSingle()
            .Which.DiscId.Should().Be(fixture.OriginalDiscId);
        (await fixture.LoadCatalogRowsAsync(null, token)).Should().ContainSingle(row => row.DiscId == fixture.OriginalDiscId);
        var conductors = await fixture.CreateQueryService().SearchRowsAsync(
            "Classical", LibraryViewMode.ByConductor, "conductor", "Classical", token);
        conductors.Should().ContainSingle().Which.Category.Should().Be("Known conductor");
        var composers = await fixture.CreateQueryService().SearchRowsAsync(
            null, LibraryViewMode.ByComposer, "composer", "Classical", token);
        composers.Should().NotContain(row => row.DiscId == fixture.OriginalDiscId);

        var workspace = fixture.CreateWorkspace("Classical");
        await workspace.SetDataScopeAsync(LibraryDataScope.Prime);
        await workspace.EnsurePreparedAsync();
        workspace.DockedPanes.Select(pane => pane.Header).Should().Equal("FILES", "ERRORS");
        var files = workspace.DockedPanes.Single(pane => pane.Header == "FILES");
        files.Rows.Should().ContainSingle(row => row.DiscId == fixture.OriginalDiscId)
            .Which.Status.Should().Be("Needs repair");
        var errors = workspace.DockedPanes.Single(pane => pane.IsErrors);
        var error = errors.Rows.Should().ContainSingle().Which;
        error.Status.Should().Contain("requires a composer or performer");
        error.Location.Should().BeNull();
        errors.SetSelectedRows([error]);
        errors.RevealInFileManagerCommand.CanExecute(null).Should().BeFalse();
        errors.ForgetSelectedLocationsCommand.CanExecute(null).Should().BeFalse();
        workspace.SelectedPane = errors;

        var storageBase = Path.GetDirectoryName(fixture.Classical.RootPath)!;
        var offline = storageBase + "-offline";
        Directory.Move(storageBase, offline);
        (await fixture.ScanAsync(fixture.Classical, token)).RootEnumerationSucceeded.Should().BeFalse();
        fixture.Snapshot.Current.GenreMoves.Should().ContainSingle().Which.Should().BeEquivalentTo(pending);
        Directory.Move(offline, storageBase);

        source.Composer = "Repaired composer";
        await editing.UpdateTrackAsync(fixture.OriginalDiscId, source, token);
        var repaired = await fixture.ApplyClassicalBatchAsync(Guid.NewGuid(),
            await fixture.ScanAllAsync(scanSourceFirst: true, token), token);
        repaired.UpdatedDiscIds.Should().Equal(fixture.OriginalDiscId);
        repaired.RepairDiscIds.Should().BeEmpty();
        await fixture.Snapshot.RefreshAsync(token);
        fixture.Snapshot.Current.GenreMoves.Should().BeEmpty();
        fixture.Snapshot.Current.RepairIssues.Should().NotContain(issue => issue.IsGenreMove);
        await TestWait.UntilAsync(() => !workspace.DockedPanes.Contains(errors), cancellationToken: token);
        workspace.SelectedPane.Should().BeSameAs(files);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Refreshing_the_source_folder_tree_finds_the_destination_and_updates_the_genre(
        bool split, bool alreadyMissing)
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await WorkflowFixture.CreateAsync(token, useNewTier: true);
        var first = fixture.CreateFolder(fixture.Baroque, split ? "0123a Album" : "0123 Album", "01 - Work.flac");
        var second = split ? fixture.CreateFolder(fixture.Baroque, "0123b Album", "02 - Work.flac") : null;
        var unrelatedId = await fixture.AddDiscAsync(124, token);
        fixture.CreateFolder(fixture.Classical, "0124 Unrelated", "01 - Other work.flac");
        await fixture.ScanAsync(fixture.Baroque, token);
        var locations = fixture.CreateLocationService();
        var ordinaryRefresh = await locations.RefreshAsync(
            [], [fixture.Baroque.Key], AudioLocationScanScope.Root, cancellationToken: token);
        ordinaryRefresh.Results.Should().ContainSingle(result => result.RootKey == fixture.Baroque.Key);

        foreach (var oldFolder in new[] { first, second }.OfType<string>())
        {
            var target = Path.Combine(fixture.Classical.RootPath, Path.GetFileName(oldFolder));
            Directory.Move(oldFolder, target);
            var file = Directory.GetFiles(target).Single();
            File.Move(file, Path.Combine(target, Path.GetFileName(file).Replace("Work", "Renamed work")));
        }

        if (alreadyMissing)
        {
            await fixture.ScanAsync(fixture.Baroque, token);
            fixture.Snapshot.Current.DiscLocations.Should().ContainSingle()
                .Which.Status.Should().Be(AudioLocationStatus.Missing);
        }

        var source = fixture.CreateWorkspace("Baroque", locations);
        var destination = fixture.CreateWorkspace("Classical", locations);
        await source.SetDataScopeAsync(LibraryDataScope.New);
        await destination.SetDataScopeAsync(LibraryDataScope.New);
        await source.EnsurePreparedAsync();
        await destination.EnsurePreparedAsync();
        var sourceFiles = source.DockedPanes.Single(pane => pane.Header == "FILES");
        var destinationFiles = destination.DockedPanes.Single(pane => pane.Header == "FILES");
        destinationFiles.Rows.Should().BeEmpty();
        var version = locations.ChangeVersion;
        var genreNotifications = 0;
        locations.CatalogGenresChanged += (_, _) => genreNotifications++;

        sourceFiles.RefreshCurrentTabCommand.CanExecute(null).Should().BeTrue();
        sourceFiles.RefreshCurrentTabCommand.Execute(null);
        await TestWait.UntilAsync(() => !sourceFiles.IsRefreshing, cancellationToken: token);

        sourceFiles.Rows.Should().BeEmpty();
        locations.ChangeVersion.Should().Be(version + 1);
        genreNotifications.Should().Be(1);
        await TestWait.UntilAsync(() => destinationFiles.Rows.Count == (split ? 2 : 1), cancellationToken: token);
        destinationFiles.Rows.Should().OnlyContain(row => row.DiscId == fixture.OriginalDiscId);
        locations.Current.DiscLocations.Should().OnlyContain(folder =>
            folder.RootKey == fixture.Classical.Key && folder.Status == AudioLocationStatus.Known);
        locations.Current.DiscLocations.Should().NotContain(folder => folder.CatalogDiscId == unrelatedId);
        (await fixture.LoadCatalogRowsAsync("Classical", token)).Should().ContainSingle()
            .Which.DiscId.Should().Be(fixture.OriginalDiscId);
        (await fixture.LoadCatalogRowsAsync("Baroque", token)).Should().ContainSingle()
            .Which.DiscId.Should().Be(unrelatedId);
    }

    [Theory]
    [InlineData("duplicate")]
    [InlineData("unavailable")]
    [InlineData("incomplete split")]
    public async Task Scoped_move_check_publishes_new_paths_while_retaining_an_unverified_genre(string scenario)
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await WorkflowFixture.CreateAsync(token);
        var otherRoot = await fixture.EnableModernAsync(available: scenario != "unavailable", token);
        var split = scenario == "incomplete split";
        var oldFolder = fixture.CreateFolder(fixture.Baroque, split ? "0123a Album" : "0123 Album", "01 - Work.flac");
        if (split)
        {
            fixture.CreateFolder(fixture.Baroque, "0123b Album", "02 - Work.flac");
        }

        await fixture.ScanAsync(fixture.Baroque, token);
        Directory.Move(oldFolder, Path.Combine(fixture.Classical.RootPath, Path.GetFileName(oldFolder)));
        if (scenario == "duplicate")
        {
            fixture.CreateFolder(otherRoot, "0123 Another disc", "01 - Another work.flac");
        }

        var locations = fixture.CreateLocationService();
        var result = await locations.RefreshAsync([], [fixture.Baroque.Key], AudioLocationScanScope.Root,
            cancellationToken: token);

        result.RootsScanned.Should().Be(3);
        result.Results.Single(scan => scan.RootKey == otherRoot.Key)
            .RootEnumerationSucceeded.Should().Be(scenario != "unavailable");
        result.UpdatedGenreDiscCount.Should().Be(0);
        locations.Current.CatalogTracks.Single().Genre.Should().Be(nameof(TrackGenre.Baroque));
        locations.Current.DiscLocations.Should().Contain(folder => folder.RootKey == fixture.Classical.Key
            && folder.CatalogDiscId == fixture.OriginalDiscId && folder.Status == AudioLocationStatus.Known);
    }

    [Fact]
    public async Task A_cancelled_move_check_publishes_the_source_scan_and_can_be_retried()
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await WorkflowFixture.CreateAsync(token);
        var oldFolder = fixture.CreateFolder(fixture.Baroque, "0123 Album", "01 - Work.flac");
        await fixture.ScanAsync(fixture.Baroque, token);
        Directory.Move(oldFolder, Path.Combine(fixture.Classical.RootPath, Path.GetFileName(oldFolder)));
        var locations = fixture.CreateLocationService();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);

        var cancelled = await locations.RefreshAsync([], [fixture.Baroque.Key], AudioLocationScanScope.Root,
            new CancelScanAtPath(fixture.Classical.RootPath, stop), stop.Token);

        cancelled.Interruption.Should().Contain("cancelled");
        locations.Current.DiscLocations.Should().ContainSingle().Which.Status.Should().Be(AudioLocationStatus.Missing);
        locations.Current.CatalogTracks.Single().Genre.Should().Be(nameof(TrackGenre.Baroque));

        var retried = await locations.RefreshAsync([], [fixture.Baroque.Key], AudioLocationScanScope.Root,
            cancellationToken: token);

        retried.UpdatedGenreDiscCount.Should().Be(1);
        locations.Current.DiscLocations.Should().ContainSingle().Which.RootKey.Should().Be(fixture.Classical.Key);
        locations.Current.CatalogTracks.Single().Genre.Should().Be(nameof(TrackGenre.Classical));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Complete_move_changes_all_catalog_tracks_after_both_genres_are_verified(
        bool split, bool scanSourceFirst)
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await WorkflowFixture.CreateAsync(token);
        await fixture.AddSecondTrackAsync(TrackGenre.Baroque, token);
        var first = fixture.CreateFolder(fixture.Baroque, split ? "0123a Album" : "0123 Album", "01 - Work.flac");
        var second = split ? fixture.CreateFolder(fixture.Baroque, "0123b Album", "02 - Work.flac") : null;
        await fixture.ScanAsync(fixture.Baroque, token);
        var before = fixture.Snapshot.Current.CatalogTracks.ToArray();

        foreach (var source in new[] { first, second }.OfType<string>())
        {
            var target = Path.Combine(fixture.Classical.RootPath, Path.GetFileName(source));
            Directory.Move(source, target);
            var file = Directory.GetFiles(target).Single();
            File.Move(file, Path.Combine(target, Path.GetFileName(file).Replace("Work", "Renamed work")));
        }

        var results = await fixture.ScanAllAsync(scanSourceFirst, token);
        (await fixture.SynchronizeGenresAsync(results, token)).Should().Be(1);
        fixture.Snapshot.Current.CatalogTracks.Should().BeEquivalentTo(before.Select(track => track with
        {
            Genre = nameof(TrackGenre.Classical),
            GenreKey = TrackGenre.Classical
        }));
        (await fixture.SynchronizeGenresAsync(results, token)).Should().Be(0);
        (await fixture.LoadCatalogRowsAsync("Baroque", token)).Should().BeEmpty();
        (await fixture.LoadCatalogRowsAsync("Classical", token)).Should().Contain(row => row.DiscIndex == 123);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Moving_one_split_part_does_not_change_the_genre(bool otherPartDisappears, bool sameFileName)
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await WorkflowFixture.CreateAsync(token);
        var first = fixture.CreateFolder(fixture.Baroque, "0123a Album", "01 - Work.flac");
        var second = fixture.CreateFolder(fixture.Baroque, "0123b Album",
            sameFileName ? "01 - Work.flac" : "02 - Work.flac");
        await fixture.ScanAsync(fixture.Baroque, token);

        Directory.Move(first, Path.Combine(fixture.Classical.RootPath, Path.GetFileName(first)));
        if (otherPartDisappears)
        {
            Directory.Move(second, Path.Combine(Path.GetDirectoryName(fixture.Baroque.RootPath)!, "Removed part"));
        }

        var results = await fixture.ScanAllAsync(scanSourceFirst: true, token);
        (await fixture.SynchronizeGenresAsync(results, token)).Should().Be(0);
        fixture.Snapshot.Current.CatalogTracks.Single().Genre.Should().Be(nameof(TrackGenre.Baroque));
        if (otherPartDisappears)
        {
            var workspace = fixture.CreateWorkspace("Baroque");
            await workspace.SetDataScopeAsync(LibraryDataScope.Prime);
            await workspace.EnsurePreparedAsync();
            workspace.DockedPanes.Single(pane => pane.IsMissing).Rows.Should()
                .Contain(row => row.Location!.DiscLocation.SegmentSuffix == 'b');
        }
    }

    [Theory]
    [InlineData("partial")]
    [InlineData("unavailable")]
    [InlineData("superseded")]
    [InlineData("ambiguous")]
    [InlineData("duplicate")]
    [InlineData("mixed")]
    public async Task Incomplete_or_conflicting_evidence_keeps_the_catalog_genre(string reason)
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await WorkflowFixture.CreateAsync(token);
        var source = fixture.CreateFolder(fixture.Baroque, "0123 Album", "01 Work.flac");
        await fixture.ScanAsync(fixture.Baroque, token);
        Directory.Move(source, Path.Combine(fixture.Classical.RootPath, Path.GetFileName(source)));
        switch (reason)
        {
            case "unavailable":
                fixture.MakeBaroqueUnavailable();
                break;
            case "ambiguous":
                fixture.CreateFolder(fixture.Baroque, "0123 Album #0456", "01 Work.flac");
                break;
            case "duplicate":
                fixture.CreateFolder(fixture.Baroque, "0123 Other album", "01 Other work.flac");
                break;
            case "mixed":
                await fixture.AddSecondTrackAsync(TrackGenre.Modern, token);
                break;
        }

        var results = reason == "partial"
            ? [await fixture.ScanAsync(fixture.Classical, token)]
            : await fixture.ScanAllAsync(scanSourceFirst: true, token);
        if (reason == "superseded")
        {
            await fixture.ScanAsync(fixture.Baroque, token);
        }

        (await fixture.SynchronizeGenresAsync(results, token)).Should().Be(0);
        fixture.Snapshot.Current.CatalogTracks.Should().Contain(track => track.Genre == nameof(TrackGenre.Baroque));
    }

    [Fact]
    public async Task Refreshing_one_disc_across_all_roots_aligns_only_the_selected_genre()
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await WorkflowFixture.CreateAsync(token);
        await fixture.AddDiscAsync(124, token);
        fixture.CreateFolder(fixture.Classical, "0123 Album", "01 - Work.flac");
        fixture.CreateFolder(fixture.Classical, "0124 Other", "01 - Other work.flac");
        await fixture.ScanAsync(fixture.Classical, token);

        var service = fixture.CreateLocationService();
        var published = 0;
        service.CatalogGenresChanged += (_, _) => published++;
        var outcome = await service.RefreshAsync(
            [new AudioCatalogDiscIdentity(fixture.OriginalDiscId, 123)],
            rootKeys: null, AudioLocationScanScope.Selected, cancellationToken: token);

        outcome.UpdatedGenreDiscCount.Should().Be(1);
        published.Should().Be(1);
        service.Current.CatalogTracks.Single(track => track.DiscIndex == 123).Genre.Should().Be(nameof(TrackGenre.Classical));
        service.Current.CatalogTracks.Single(track => track.DiscIndex == 124).Genre.Should().Be(nameof(TrackGenre.Baroque));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Saving_an_older_editor_preserves_a_genre_the_user_did_not_edit(bool saveDiscFields)
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await WorkflowFixture.CreateAsync(token);
        var editor = fixture.CreateEditingService();
        var disc = (await editor.GetDiscForEditingAsync(fixture.OriginalDiscId, token))!;
        var track = disc.Tracks.Single();
        fixture.CreateFolder(fixture.Classical, "0123 Album", "01 - Work.flac");
        var results = await fixture.ScanAllAsync(scanSourceFirst: true, token);
        (await fixture.SynchronizeGenresAsync(results, token)).Should().Be(1);

        track.Title = "Corrected title";
        track.ApplyGenre = false;
        if (saveDiscFields)
        {
            disc.Label = "Corrected label";
            await editor.UpdateDiscAndTrackAsync(disc, track, token);
        }
        else
        {
            await editor.UpdateTrackAsync(disc.Id, track, token);
        }

        var stored = (await editor.GetDiscForEditingAsync(disc.Id, token))!;
        stored.Tracks.Should().ContainSingle(item => item.Title == "Corrected title" && item.Genre == "Classical");
        if (saveDiscFields)
        {
            stored.Label.Should().Be("Corrected label");
        }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task Intact_move_between_genres_preserves_catalog_identity_and_last_known_evidence(
        bool scanSourceFirst,
        bool sourceUnavailable)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = await WorkflowFixture.CreateAsync(cancellationToken);
        var source = fixture.CreateFolder(fixture.Baroque, "0123 Album", "01 Work.flac");
        var destination = Path.Combine(fixture.Classical.RootPath, "0123 Album");
        await fixture.ScanAsync(fixture.Baroque, cancellationToken);
        var before = fixture.Snapshot.Current.CatalogTracks.ToArray();

        Directory.Move(source, destination);
        if (sourceUnavailable)
        {
            fixture.MakeBaroqueUnavailable();
        }

        var firstRoot = scanSourceFirst ? fixture.Baroque : fixture.Classical;
        var secondRoot = scanSourceFirst ? fixture.Classical : fixture.Baroque;
        await fixture.ScanAsync(firstRoot, cancellationToken);
        fixture.Snapshot.Current.DiscLocations.Should().HaveCount(scanSourceFirst ? 1 : 2);
        if (scanSourceFirst)
        {
            fixture.Snapshot.Current.DiscLocations.Single().Status.Should().Be(AudioLocationStatus.Missing);
        }

        var secondScan = await fixture.ScanAsync(secondRoot, cancellationToken);
        secondScan.RootEnumerationSucceeded.Should().Be(!sourceUnavailable);
        var after = fixture.Snapshot.Current;
        after.DiscLocations.Where(folder => folder.RootKey == fixture.Classical.Key)
            .Should().ContainSingle(folder => folder.CatalogDiscId == fixture.OriginalDiscId
                && folder.ObservedDiscIndex == 123 && folder.Status == AudioLocationStatus.Known);
        after.DiscLocations.Count(folder => folder.RootKey == fixture.Baroque.Key)
            .Should().Be(sourceUnavailable ? 1 : 0);
        after.CatalogTracks.Should().BeEquivalentTo(before);
        after.CatalogTracks.Should().ContainSingle(track => track.Genre == nameof(TrackGenre.Baroque));
    }

    [Fact]
    public async Task Renaming_the_storage_base_lists_known_files_in_missing_until_the_base_returns()
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await WorkflowFixture.CreateAsync(token);
        fixture.CreateFolder(fixture.Baroque, "0123 Album", "01 Work.flac");
        await fixture.ScanAsync(fixture.Baroque, token);
        var workspace = fixture.CreateWorkspace("Baroque");
        await workspace.SetDataScopeAsync(LibraryDataScope.Prime);
        await workspace.EnsurePreparedAsync();
        var files = workspace.DockedPanes.Should().ContainSingle().Which;
        files.Rows.Should().ContainSingle(row => row.FilePath == "01 Work.flac" && row.Status == "known");

        var offlinePath = fixture.MakeBaroqueUnavailable();
        files.RefreshCurrentTabCommand.CanExecute(null).Should().BeTrue();
        files.RefreshCurrentTabCommand.Execute(null);
        await TestWait.UntilAsync(() => !files.IsRefreshing, cancellationToken: token);
        fixture.Snapshot.Current.Roots.Single(root => root.Key == fixture.Baroque.Key).IsUnavailable.Should().BeTrue();

        files.Rows.Should().ContainSingle().Which.LocationStatus.Should().Be(AudioLocationStatus.UnavailableRoot);
        var missing = workspace.DockedPanes.Single(pane => pane.IsMissing);
        workspace.SelectedPane = missing;
        missing.Rows.Should().ContainSingle(row => row.FilePath == "01 Work.flac" && row.Status == "missing (root unavailable)");
        fixture.Snapshot.Current.AudioFileLocations.Should().ContainSingle().Which.Status.Should().Be(AudioLocationStatus.Known);

        Directory.Move(offlinePath, Path.GetDirectoryName(fixture.Baroque.RootPath)!);
        missing.RefreshCurrentTabCommand.CanExecute(null).Should().BeTrue();
        missing.RefreshCurrentTabCommand.Execute(null);
        await TestWait.UntilAsync(() => !missing.IsRefreshing, cancellationToken: token);
        workspace.DockedPanes.Should().ContainSingle().Which.Should().BeSameAs(files);
        workspace.SelectedPane.Should().BeSameAs(files);
        files.Rows.Should().ContainSingle(row => row.FilePath == "01 Work.flac" && row.Status == "known");
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public async Task Moving_and_renaming_a_complete_disc_matches_numbers_across_split_parts(
        bool splitSource,
        bool splitDestination,
        bool scanSourceFirst)
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await WorkflowFixture.CreateAsync(token);
        var sourceFolders = Enumerable.Range(1, 3).Select(track => fixture.CreateFolder(
            fixture.Baroque,
            splitSource ? (track <= 2 ? "0123a Album" : "0123b Album") : "0123 Album",
            $"{track:00} - Original track.flac")).ToArray();
        await fixture.ScanAsync(fixture.Baroque, token);

        for (var index = 0; index < sourceFolders.Length; index++)
        {
            var track = index + 1;
            var useBaroque = splitDestination && track == 1;
            var root = useBaroque ? fixture.Baroque : fixture.Classical;
            var folderName = splitDestination
                ? (useBaroque ? "Moved part #0123b" : "Moved part #0123a")
                : "Moved album #0123";
            var destination = Directory.CreateDirectory(Path.Combine(root.RootPath, folderName));
            File.Move(Path.Combine(sourceFolders[index], $"{track:00} - Original track.flac"),
                Path.Combine(destination.FullName, $"{track:000} - Renamed track.flac"));
        }

        foreach (var folder in sourceFolders.Distinct())
        {
            Directory.Delete(folder);
        }

        await fixture.ScanAsync(scanSourceFirst ? fixture.Baroque : fixture.Classical, token);
        fixture.Snapshot.Current.DiscLocations.Count(location => location.RelativeFolderPath.StartsWith("0123"))
            .Should().Be(splitSource ? 2 : 1);
        await fixture.ScanAsync(scanSourceFirst ? fixture.Classical : fixture.Baroque, token);

        var snapshot = fixture.Snapshot.Current;
        snapshot.DiscLocations.Should().HaveCount(splitDestination ? 2 : 1).And.OnlyContain(location =>
            location.CatalogDiscId == fixture.OriginalDiscId && location.ObservedDiscIndex == 123
            && location.Status == AudioLocationStatus.Known && location.RelativeFolderPath.StartsWith("Moved"));
        snapshot.AudioFileLocations.Should().HaveCount(3).And.OnlyContain(location =>
            location.Status == AudioLocationStatus.Known && location.RelativeFilePath.EndsWith("Renamed track.flac"));
        snapshot.AudioFileLocations.Select(location => location.PhysicalTrackIndex).Should().BeEquivalentTo([1, 2, 3]);
        snapshot.CatalogTracks.Should().ContainSingle().Which.DiscId.Should().Be(fixture.OriginalDiscId);
    }

    [Fact]
    public async Task Classical_folder_tree_names_and_refreshes_a_physical_folder_for_a_baroque_catalog_disc()
    {
        var token = TestContext.Current.CancellationToken;
        await using var fixture = await WorkflowFixture.CreateAsync(token);
        var folder = fixture.CreateFolder(fixture.Classical, "0123 Album", "01 Work.flac");
        await fixture.ScanAsync(fixture.Classical, token);
        var workspace = fixture.CreateWorkspace("Classical");
        await workspace.EnsurePreparedAsync();
        var pane = workspace.SelectedPane!;
        var physicalRow = pane.Rows.Should().ContainSingle().Subject;
        physicalRow.DiscId.Should().Be(fixture.OriginalDiscId);
        physicalRow.DiscTitle.Should().Be("Catalog album 123");
        physicalRow.DiscLocation!.RootKey.Should().Be(fixture.Classical.Key);

        File.Move(Path.Combine(folder, "01 Work.flac"), Path.Combine(folder, "01 Updated work.flac"));
        pane.SetSelectedRows([physicalRow]);
        var refresh = pane.RefreshSelectedCommand;
        refresh.CanExecute(null).Should().BeTrue();
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        pane.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(FolderTreePaneViewModel.IsRefreshing) && !pane.IsRefreshing)
            {
                completed.TrySetResult();
            }
        };
        refresh.Execute(null);
        await completed.Task.WaitAsync(TimeSpan.FromSeconds(30), token);

        pane.Rows.Should().ContainSingle(row => row.FilePath == "01 Updated work.flac" && row.DiscId == fixture.OriginalDiscId);
        fixture.Snapshot.Current.AudioFileLocations.Should().ContainSingle(location =>
            location.RelativeFilePath == "01 Updated work.flac" && location.Status == AudioLocationStatus.Known);
        (await fixture.LoadCatalogRowsAsync("Baroque", token)).Should().BeEmpty();
        (await fixture.LoadCatalogRowsAsync("Classical", token)).Should().ContainSingle()
            .Which.DiscId.Should().Be(fixture.OriginalDiscId);
    }

    [Fact]
    public async Task Split_folders_share_the_disc_and_a_copied_folder_uses_a_new_disc_only_after_renaming()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var fixture = await WorkflowFixture.CreateAsync(cancellationToken);
        fixture.CreateFolder(fixture.Classical, "0123a Album", "01 Work.flac");
        var secondPart = fixture.CreateFolder(fixture.Classical, "0123b Album", "02 Work.flac");
        await fixture.ScanAsync(fixture.Classical, cancellationToken);
        fixture.Snapshot.Current.DiscLocations.Select(folder => folder.SegmentSuffix)
            .Should().BeEquivalentTo(new char?[] { 'a', 'b' });
        fixture.Snapshot.Current.DiscLocations.Should().OnlyContain(folder =>
            folder.CatalogDiscId == fixture.OriginalDiscId);

        var copy = Path.Combine(fixture.Baroque.RootPath, "0123b Album");
        Directory.CreateDirectory(copy);
        File.Copy(Path.Combine(secondPart, "02 Work.flac"), Path.Combine(copy, "02 Work.flac"));
        await fixture.ScanAsync(fixture.Baroque, cancellationToken);
        fixture.Snapshot.Current.DiscLocations.Should().HaveCount(3)
            .And.OnlyContain(folder => folder.CatalogDiscId == fixture.OriginalDiscId);

        var newDiscId = await fixture.AddDiscAsync(124, cancellationToken);
        Directory.Move(copy, Path.Combine(fixture.Baroque.RootPath, "0124 Independent Copy"));
        await fixture.ScanAsync(fixture.Baroque, cancellationToken);

        var after = fixture.Snapshot.Current;
        after.DiscLocations.Where(folder => folder.CatalogDiscId == fixture.OriginalDiscId)
            .Should().HaveCount(2).And.OnlyContain(folder => folder.RootKey == fixture.Classical.Key);
        after.DiscLocations.Should().ContainSingle(folder =>
            folder.CatalogDiscId == newDiscId && folder.ObservedDiscIndex == 124
            && folder.RootKey == fixture.Baroque.Key);
        after.CatalogTracks.Should().HaveCount(2);
        after.CatalogTracks.Should().ContainSingle(track =>
            track.DiscId == fixture.OriginalDiscId && track.Genre == nameof(TrackGenre.Baroque));
    }

    // Cancels the moment an additional root starts so the initial scan has already committed.
    private sealed class CancelScanAtPath(string path, CancellationTokenSource cancellation) : IProgress<AudioLocationScanProgress>
    {
        public void Report(AudioLocationScanProgress value)
        {
            if (string.Equals(value.CurrentPath, path, StringComparison.OrdinalIgnoreCase))
            {
                cancellation.Cancel();
            }
        }
    }

    // Keeps every affected Windows path and SQL row inside a test-owned fixture.
    private sealed class WorkflowFixture : IAsyncDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("CadenzaFolderWorkflow-");
        private readonly FixtureContextFactory factory;
        private readonly AudioLocationScanService scanner;
        private readonly AudioDiscGenreSynchronizer genreSynchronizer;

        private WorkflowFixture(bool useNewTier, GenreCommitFault? commitFault)
        {
            var catalogName = $"Cadenza_FolderWorkflow_{Guid.NewGuid():N}";
            var options = new DbContextOptionsBuilder<CadenzaDbContext>()
                .UseSqlServer($@"Server=(localdb)\MSSQLLocalDB;Database={catalogName};Trusted_Connection=True;Encrypt=False");
            if (commitFault is not null)
            {
                options.AddInterceptors(commitFault);
            }
            factory = new FixtureContextFactory(options.Options);
            Baroque = useNewTier
                ? CreateRootBinding("BaroqueCdRip", "IncomingStorage", "BAROQUE", AudioStorageRootRole.Staging)
                : CreateRootBinding("BaroqueMusic", "BaroqueStorage", "BAROQUE");
            Classical = useNewTier
                ? CreateRootBinding("ClassicalCdRip", "IncomingStorage", "CLASSICAL", AudioStorageRootRole.Staging)
                : CreateRootBinding("ClassicalMusic", "ClassicalStorage", "CLASSICAL");
            var locations = new AudioFileLocationRepository(factory);
            Snapshot = new AudioLocationSnapshot(locations);
            scanner = new AudioLocationScanService(
                new WindowsAudioFilesystemReader(new AudioFolderNameParser(), new AudioTrackFileNameParser()),
                locations, Snapshot, TestAudioLocationOperationAdmission.Instance);
            genreSynchronizer = new AudioDiscGenreSynchronizer(
                new AudioDiscGenreRepository(factory), TestAudioLocationOperationAdmission.Instance);
        }

        public AudioLocationSnapshot Snapshot { get; }
        public AudioStorageRoot Baroque { get; }
        public AudioStorageRoot Classical { get; }
        public int OriginalDiscId { get; private set; }

        public bool ContextsUnavailable
        {
            set => factory.ContextsUnavailable = value;
        }

        public static async Task<WorkflowFixture> CreateAsync(
            CancellationToken cancellationToken, bool useNewTier = false, GenreCommitFault? commitFault = null)
        {
            var fixture = new WorkflowFixture(useNewTier, commitFault);
            try
            {
                await using var context = fixture.factory.CreateDbContext();
                await context.Database.EnsureCreatedAsync(cancellationToken);
                await new AudioStorageRootSynchronizer(fixture.factory)
                    .SynchronizeAsync([fixture.Baroque, fixture.Classical], cancellationToken);
                fixture.OriginalDiscId = await fixture.AddDiscAsync(123, cancellationToken);
                await fixture.Snapshot.RefreshAsync(cancellationToken);
                return fixture;
            }
            catch
            {
                await fixture.DisposeAsync();
                throw;
            }
        }

        public string CreateFolder(AudioStorageRoot root, string name, string filename)
        {
            var folder = Path.Combine(root.RootPath, name);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, filename), filename);
            return folder;
        }

        public Task<AudioLocationScanResult> ScanAsync(AudioStorageRoot root, CancellationToken cancellationToken) =>
            scanner.ScanAsync(new AudioLocationScanRequest(root.Key, AudioLocationScanScope.Root, []), cancellationToken);

        public async Task<AudioLocationScanResult[]> ScanAllAsync(bool scanSourceFirst, CancellationToken token)
        {
            var first = await ScanAsync(scanSourceFirst ? Baroque : Classical, token);
            var second = await ScanAsync(scanSourceFirst ? Classical : Baroque, token);
            return [first, second];
        }

        public async Task<int> SynchronizeGenresAsync(AudioLocationScanResult[] results, CancellationToken token)
        {
            var changed = await genreSynchronizer.SynchronizeAsync(results, selectedDiscs: null, token);
            await Snapshot.RefreshAsync(token);
            return changed.UpdatedDiscCount;
        }

        public Task<AudioDiscGenreApplyResult> ApplyClassicalBatchAsync(
            Guid batchId, AudioLocationScanResult[] scans, CancellationToken token) =>
            new AudioDiscGenreRepository(factory).ApplyVerifiedGenresAsync(batchId,
                scans.Select(scan => new AudioGenreScanCoverage(scan.RootKey, scan.ScannedRootPath!, scan.CompletedAtUtc)).ToArray(),
                [new(123, TrackGenre.Classical, OriginalDiscId), new(124, TrackGenre.Classical, null)], token);

        public async Task<DateTime> ReadTrackTimestampAsync(int discId, CancellationToken token)
        {
            await using var context = factory.CreateDbContext();
            return await context.Tracks.Where(track => track.DiscId == discId)
                .Select(track => track.LastModified).SingleAsync(token);
        }

        public async Task AddSecondTrackAsync(TrackGenre genre, CancellationToken token)
        {
            await using var context = factory.CreateDbContext();
            context.Tracks.Add(new Track
            {
                DiscId = OriginalDiscId, Genre = genre, TrackIndex = 2, Composer = "Composer", Title = "Second work"
            });
            await context.SaveChangesAsync(token);
        }

        public FolderTreeWorkspaceViewModel CreateWorkspace(string genre, AudioLocationPresentationService? locations = null) =>
            new(locations ?? CreateLocationService(), new JsonUserSettingsStore(directory.FullName), genreFilter: genre);

        public AudioLocationPresentationService CreateLocationService() =>
            new(Snapshot, scanner, genreSynchronizer: genreSynchronizer);

        public CadenzaEditingService CreateEditingService() =>
            new(new DiscRepository(factory), TestAudioLocationOperationAdmission.Instance);

        public async Task<AudioStorageRoot> EnableModernAsync(bool available, CancellationToken token)
        {
            var path = Path.Combine(directory.FullName, "ModernStorage", "MODERN");
            if (available)
            {
                Directory.CreateDirectory(path);
            }

            var modern = new AudioStorageRoot("ModernMusic", "Modern", path, AudioStorageRootRole.Curated, 0);
            await new AudioStorageRootSynchronizer(factory).SynchronizeAsync([Baroque, Classical, modern], token);
            await Snapshot.RefreshAsync(token);
            return modern;
        }

        public CadenzaQueryService CreateQueryService() =>
            new(new DiscRepository(factory), new EfCoreLibraryViewRowSource(factory), () => Snapshot.Current);

        public Task<IReadOnlyCollection<LibraryViewRow>> LoadCatalogRowsAsync(string? genre, CancellationToken cancellationToken) =>
            CreateQueryService().SearchRowsAsync(null, LibraryViewMode.AllDiscs, "index", genre, cancellationToken);

        public string MakeBaroqueUnavailable()
        {
            var offlinePath = Path.Combine(directory.FullName, "Offline storage");
            Directory.Move(Path.GetDirectoryName(Baroque.RootPath)!, offlinePath);
            return offlinePath;
        }

        // Recreates data written before Sounds & Other used the standard credit rule.
        public async Task SeedHistoricalCreditlessTrackAsync(CancellationToken cancellationToken)
        {
            await using var context = factory.CreateDbContext();
            var track = await context.Tracks.SingleAsync(row => row.DiscId == OriginalDiscId, cancellationToken);
            track.Genre = TrackGenre.SoundsOther;
            track.Composer = string.Empty;
            track.Conductor = "Known conductor";
            await context.SaveChangesAsync(cancellationToken);
        }

        public async Task<int> AddDiscAsync(int index, CancellationToken cancellationToken)
        {
            await using var context = factory.CreateDbContext();
            var disc = new Disc
            {
                DiscIndex = index,
                Title = $"Catalog album {index}"
            };
            disc.Tracks.Add(new Track { Genre = TrackGenre.Baroque, TrackIndex = 1, Composer = "Composer", Title = "Work" });
            context.Discs.Add(disc);
            await context.SaveChangesAsync(cancellationToken);
            return disc.Id;
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                await using var context = factory.CreateDbContext();
                await context.Database.EnsureDeletedAsync();
            }
            finally
            {
                directory.Delete(recursive: true);
            }
        }

        private AudioStorageRoot CreateRootBinding(
            string key,
            string parent,
            string genre,
            AudioStorageRootRole role = AudioStorageRootRole.Curated)
        {
            var root = Path.Combine(directory.FullName, parent, genre);
            Directory.CreateDirectory(root);
            return new AudioStorageRoot(key, genre, root, role, 0);
        }
    }

    // Creates new contexts for the fixture catalog without sharing tracking state.
    private sealed class FixtureContextFactory(DbContextOptions<CadenzaDbContext> options)
        : IDbContextFactory<CadenzaDbContext>
    {
        public bool ContextsUnavailable { get; set; }

        public CadenzaDbContext CreateDbContext() => ContextsUnavailable
            ? throw new InvalidOperationException("Test disabled receipt reads.")
            : new(options);
    }

    // Simulates an acknowledgement failure after a genre transaction commits so its receipt can be verified.
    private sealed class GenreCommitFault : DbTransactionInterceptor
    {
        private Action? onCommit;

        public void FailNextCommit(Action action) => onCommit = action;

        // Injects the requested failure after the real database commit has completed.
        public override Task TransactionCommittedAsync(
            DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Exchange(ref onCommit, null) is { } action)
            {
                action();
                throw new InvalidOperationException("Test lost the SQL genre acknowledgement.");
            }

            return Task.CompletedTask;
        }
    }
}
