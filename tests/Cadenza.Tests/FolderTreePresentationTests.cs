using FluentAssertions;
using System.ComponentModel;
using System.Windows.Controls;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Options;
using Cadenza.Application.Services;
using Cadenza.Presentation.Services;
using Cadenza.Presentation.ViewModels;

namespace Cadenza.Tests;

// Checks pane projection, refresh, detachment, recovery, and repair routing with an in-memory filepath snapshot.
public sealed class FolderTreePresentationTests
{
    [Fact]
    public async Task Error_tabs_route_catalog_and_path_issues_to_the_correct_genre_and_tier()
    {
        var fixture = CreateFixture(includeMultipleOccurrence: true);
        var track = fixture.Snapshot.Current.CatalogTracks.First();
        var missingCredits = new CatalogRepairIssue("Enter a composer or performer.", track.DiscIndex,
            track.TrackIndex, "Neoclassical", DiscId: track.DiscId, TrackId: track.TrackId);
        var unknownGenre = missingCredits with { Reason = "Choose a genre.", Genre = string.Empty };
        var unsafePath = new CatalogRepairIssue("The backup file path is unsafe.", RootKey: "NeoclassicalMusic",
            RelativePath: @"..\outside.flac");
        fixture.Snapshot.Current = fixture.Snapshot.Current with { RepairIssues = [missingCredits, unknownGenre, unsafePath] };

        var neoclassical = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);
        await neoclassical.SetDataScopeAsync(LibraryDataScope.Prime);
        await neoclassical.EnsurePreparedAsync();
        neoclassical.DockedPanes.Select(pane => pane.Header).Should().Equal("FILES", "ERRORS");
        var errors = neoclassical.DockedPanes.Single(pane => pane.IsErrors);
        errors.Rows.Select(row => row.RepairIssue).Should().BeEquivalentTo(new[] { missingCredits, unsafePath });
        errors.Rows.Should().OnlyContain(row => row.Location == null && row.DiscLocation == null);
        await neoclassical.SetDataScopeAsync(LibraryDataScope.New);
        neoclassical.DockedPanes.Select(pane => pane.Header).Should().Equal("FILES", "ERRORS");
        errors.Rows.Select(row => row.RepairIssue).Should().Equal(missingCredits);

        var allMusic = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings, includeAllGenres: true);
        await allMusic.EnsurePreparedAsync();
        allMusic.DockedPanes.Single(pane => pane.IsErrors).Rows
            .Select(row => row.RepairIssue).Should().BeEquivalentTo(new[] { missingCredits, unsafePath, unknownGenre });
    }

    [Fact]
    public async Task A_detached_pane_observes_a_new_snapshot_version_without_reapplying_unchanged_rows()
    {
        var fixture = CreateFixture(includeMultipleOccurrence: true);
        var initial = fixture.Snapshot.Current;
        fixture.Snapshot.Current = initial with
        {
            DiscLocations = initial.DiscLocations.Where(disc => disc.RootKey == "NeoclassicalCdRip").ToArray(),
            AudioFileLocations = initial.AudioFileLocations
                .Where(file => file.DiscLocation.RootKey == "NeoclassicalCdRip").ToArray()
        };
        var workspace = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);
        await workspace.EnsurePreparedAsync();
        await workspace.SetDataScopeAsync(LibraryDataScope.New);
        var pane = workspace.DockedPanes.Single(candidate => candidate.Key == "NeoclassicalCdRip");
        workspace.Detach(pane);
        workspace.SetIsActive(false);
        var oldRow = pane.Rows.First(row => row.Location is not null);

        await fixture.Snapshot.RefreshAsync(TestContext.Current.CancellationToken);
        await workspace.ReloadRowsAsync();
        pane.Rows.Any(row => ReferenceEquals(row, oldRow)).Should().BeTrue();

        var previous = fixture.Snapshot.Current;
        fixture.Snapshot.Current = previous with
        {
            AudioFileLocations = previous.AudioFileLocations.Select(file => file == oldRow.Location
                ? file with { RelativeFilePath = "Renamed and committed.flac" }
                : file).ToArray()
        };
        await fixture.Snapshot.RefreshAsync(TestContext.Current.CancellationToken);

        await WaitUntilAsync(() => pane.Rows.Any(row =>
            row.Location?.RelativeFilePath == "Renamed and committed.flac"));
        pane.IsDetached.Should().BeTrue();
    }

    [Fact]
    public async Task Pending_folder_recovery_disables_location_mutations_but_preserves_rows_and_can_be_retried()
    {
        var operationId = Guid.NewGuid();
        var recovery = new FakeTransformationExecutionService
        {
            RecoveryIssues =
            [
                new AudioFolderRecoveryIssue(operationId, @"C:\Audio\0005 Album", @"C:\Audio\Album #0005",
                    "Restore access to the original root.")
            ]
        };
        var fixture = CreateFixture(transformationService: recovery);
        var workspace = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);
        await workspace.ReloadRowsAsync();

        var pane = workspace.SelectedPane!;
        pane.Rows.Should().NotBeEmpty();
        pane.RecoveryMessage.Should().Contain(operationId.ToString()).And.Contain(@"C:\Audio\0005 Album");
        pane.RefreshCurrentTabCommand.CanExecute(null).Should().BeFalse();
        pane.RetryRecoveryCommand.CanExecute(null).Should().BeTrue();

        var recoveryCleared = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        pane.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(FolderTreePaneViewModel.RequiresRecovery) && !pane.RequiresRecovery)
            {
                recoveryCleared.TrySetResult();
            }
        };
        pane.RetryRecoveryCommand.Execute(null);
        await recoveryCleared.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        recovery.RecoveryCalls.Should().Be(1);
        pane.RequiresRecovery.Should().BeFalse();
        pane.RetryRecoveryCommand.CanExecute(null).Should().BeFalse();
        pane.RefreshCurrentTabCommand.CanExecute(null).Should().BeTrue();
        pane.Rows.Should().NotBeEmpty();
    }

    [Fact]
    public void General_music_folder_tree_is_stable_and_immediately_follows_index()
    {
        var views = LibraryViewCatalog.BuildViewOptions()
            .Where(view => view.CategoryName == "Music")
            .ToArray();

        views.Select(view => view.Name).Take(3)
            .Should().Equal("index", "folder tree", "conductor");
        LibraryViewCatalog.IsFolderTreeView(views[1]).Should().BeTrue();
    }

    [Fact]
    public void Neoclassical_folder_tree_is_stable_and_immediately_follows_index()
    {
        var views = LibraryViewCatalog.BuildViewOptions()
            .Where(view => view.CategoryName == "Music: Neoclassical")
            .Select(view => view.Name)
            .ToArray();

        views.Take(3).Should().Equal("index", "folder tree", "composer");
    }

    [Fact]
    public void Every_catalog_genre_has_an_explicit_three_root_storage_scope()
    {
        AudioGenreStorageCatalog.Scopes.Should().HaveCount(18);
        AudioGenreStorageCatalog.Scopes.Select(scope => scope.GenreFilter)
            .Should().OnlyHaveUniqueItems();
        AudioGenreStorageCatalog.Scopes.SelectMany(scope => scope.Roots)
            .Should().HaveCount(54)
            .And.OnlyHaveUniqueItems(root => root.Key);
        CreateConfiguredRoots().Should()
            .HaveCount(54)
            .And.OnlyHaveUniqueItems(root => root.RootPath);
        AudioGenreStorageCatalog.GetByGenreFilter("MusicalPlays").FolderName
            .Should().Be("MUSICAL & PLAYS");
        AudioGenreStorageCatalog.GetByGenreFilter("ClassicCompilations").FolderName
            .Should().Be("CLASSICAL COMPILATIONS");
        string[] expectedPaneOrder = ["MUSIC", "LESS GOOD", "INCOMING"];
        AudioGenreStorageCatalog.Scopes.Should().OnlyContain(scope =>
            scope.Roots.OrderBy(root => root.PaneOrder).Select(root => root.DisplayName)
                .SequenceEqual(expectedPaneOrder));
    }

    [Fact]
    public async Task Workspace_filters_physical_locations_by_genre()
    {
        var fixture = CreateFixture();
        var modernScope = AudioGenreStorageCatalog.GetByGenreFilter("Modern");
        var configuredRoots = CreateConfiguredRoots().ToDictionary(root => root.Key);
        fixture.Snapshot.Current = fixture.Snapshot.Current with
        {
            Roots = fixture.Snapshot.Current.Roots.Concat(modernScope.Roots.Select(root =>
                configuredRoots[root.Key])).ToArray(),
            CatalogTracks = fixture.Snapshot.Current.CatalogTracks.Concat(
            [
                new AudioCatalogTrack(40, 400, "Modern known", 1004, 1, "Modern track", "Modern", PerformedBy: "Artist"),
                new AudioCatalogTrack(50, 500, "Modern unknown", 1005, 1, "Other track", "Modern", PerformedBy: "Other")
            ]).ToArray()
        };
        var modernDisc = new AudioDiscLocationObservation(
            "ModernMusic", @"Artist\Modern known #0400", 400, null,
            AudioFolderNamingFormat.TrailingHash, AudioLocationStatus.Known, 40,
            DateTime.UtcNow, DateTime.UtcNow);
        fixture.Snapshot.Current = fixture.Snapshot.Current with
        {
            DiscLocations = fixture.Snapshot.Current.DiscLocations.Append(modernDisc).ToArray(),
            AudioFileLocations = fixture.Snapshot.Current.AudioFileLocations.Append(
                new AudioFileLocationObservation(
                    modernDisc,
                    "01 - Modern.flac",
                    1,
                    AudioLocationStatus.Known,
                    DateTime.UtcNow,
                    DateTime.UtcNow)).ToArray()
        };

        var workspace = new FolderTreeWorkspaceViewModel(
            fixture.Service,
            fixture.Settings,
            genreFilter: "Modern");
        await workspace.SetDataScopeAsync(LibraryDataScope.Prime);
        await workspace.EnsurePreparedAsync();

        workspace.AllPanes.Count(pane => pane.Kind == FolderTreePaneKind.Files).Should().Be(4);
        workspace.SelectedPane.Should().BeSameAs(
            workspace.AllPanes.Single(pane => pane.Key == "ModernMusic"));
        workspace.DockedPanes.Should().ContainSingle()
            .Which.Header.Should().Be("FILES");
        workspace.AllPanes.Single(pane => pane.Key == "ModernMusic").ScopeText
            .Should().Be(@"Root: C:\Music    Category: MODERN");
        workspace.AllPanes.SelectMany(pane => pane.Rows)
            .Should().NotContain(row => row.DiscId == 10 || row.DiscId == 20);
        workspace.AllPanes.Single(pane => pane.Key == "ModernMusic").Rows
            .Should().ContainSingle(row => row.DiscId == 40);
        await workspace.SetDataScopeAsync(LibraryDataScope.New);
        workspace.AllPanes.Single(pane => pane.IsUnknown).Rows
            .Should().BeEmpty();
    }

    [Fact]
    public async Task All_music_workspace_aggregates_each_storage_role_and_preserves_concrete_root_identity()
    {
        var fixture = CreateFixture();
        var roots = CreateConfiguredRoots().ToArray();
        var modernDisc = new AudioDiscLocationObservation(
            "ModernMusic", @"Artist\Modern #0400", 400, null,
            AudioFolderNamingFormat.TrailingHash, AudioLocationStatus.Known, 40,
            DateTime.UtcNow, DateTime.UtcNow);
        fixture.Snapshot.Current = fixture.Snapshot.Current with
        {
            Roots = roots,
            CatalogTracks = fixture.Snapshot.Current.CatalogTracks.Append(
                new AudioCatalogTrack(
                    40, 400, "Modern disc", 1004, 1, "Modern track", "Modern", PerformedBy: "Artist"))
                .ToArray(),
            DiscLocations = fixture.Snapshot.Current.DiscLocations.Append(modernDisc).ToArray(),
            AudioFileLocations = fixture.Snapshot.Current.AudioFileLocations.Append(
                new AudioFileLocationObservation(
                    modernDisc,
                    "01 - Modern.flac",
                    1,
                    AudioLocationStatus.Known,
                    DateTime.UtcNow,
                    DateTime.UtcNow))
                .ToArray()
        };
        var planning = new FakeTransformationPlanningService();
        var workspace = new FolderTreeWorkspaceViewModel(
            fixture.Service,
            fixture.Settings,
            transformationPlanningService: planning,
            includeAllGenres: true);

        await workspace.EnsurePreparedAsync();

        workspace.AllPanes.Count(pane => pane.Kind == FolderTreePaneKind.Files).Should().Be(4);
        workspace.AllPanes.Where(pane => !pane.IsUnknown && pane.Kind == FolderTreePaneKind.Files && pane.Key != "AllMusicAllLocations")
            .Should().OnlyContain(pane => pane.RootKeys.Count == 18 && pane.RootKey == null);
        workspace.SelectedPane.Should().BeSameAs(
            workspace.AllPanes.Single(pane => pane.Key == $"{workspace.GenreFilter}AllLocations"));
        workspace.SelectedPane!.Rows.Should().Contain(row =>
            row.DiscId == 10
            && row.FolderCategory == @"MUSIC\NEOCLASSICAL\Composer\First #0100");
        var musicPane = workspace.AllPanes.Single(pane => pane.Key == $"{workspace.GenreFilter}AllLocations");
        musicPane.ScopeText.Should().Be("Category: ALL MUSIC    All known audio locations");
        musicPane.Rows.Should().Contain(row =>
            row.DiscId == 10
            && row.FolderCategory == @"MUSIC\NEOCLASSICAL\Composer\First #0100");
        var modernRow = musicPane.Rows.Should().ContainSingle(row => row.DiscId == 40).Subject;
        modernRow.FolderCategory.Should().Be(@"MUSIC\MODERN\Artist\Modern #0400");
        await workspace.SetDataScopeAsync(LibraryDataScope.New);
        workspace.AllPanes.Single(pane => pane.IsUnknown).Rows
            .Should().BeEmpty();

        musicPane.SetSelectedRows([modernRow]);
        musicPane.ConvertToLeadingCommand.Execute(null);
        await WaitUntilAsync(() => planning.Selections.Count == 1);
        planning.Selections.Should().ContainSingle().Which.Should().Be(
            new AudioFolderTransformationSelection("ModernMusic", @"Artist\Modern #0400"));

        await workspace.SetDataScopeAsync(LibraryDataScope.New);
        workspace.SelectedPane = workspace.AllPanes.Single(pane => pane.Key == "AllMusicCdRip");
        fixture.Settings.State!.FolderTreeSelectedTabKeys![FolderTreeWorkspaceViewModel.AllMusicWorkspaceKey]
            .Should().Be("AllMusicCdRip");
    }

    [Fact]
    public async Task Scoped_workspace_shows_files_in_every_scope_and_hides_empty_unknown()
    {
        var fixture = CreateFixture(includeMultipleOccurrence: true);
        var workspace = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);
        await workspace.SetDataScopeAsync(LibraryDataScope.Prime);

        await workspace.EnsurePreparedAsync();

        workspace.AllPanes.Count(pane => pane.Kind == FolderTreePaneKind.Files).Should().Be(4);
        workspace.DockedPanes.Select(pane => pane.Header).Should().Equal("FILES");
        workspace.AllPanes.Single(pane => pane.Key == "NeoclassicalMusic").Rows
            .Should().ContainSingle(row => row.DiscId == 10);
        workspace.AllPanes.Single(pane => pane.Key == "NeoclassicalCdRip").Rows
            .Should().BeEmpty();
        workspace.AllPanes.Single(pane => pane.IsUnknown).Rows
            .Should().NotContain(row => row.DiscId == 20);

        await workspace.SetDataScopeAsync(LibraryDataScope.New);

        workspace.DockedPanes.Select(pane => pane.Header).Should().Equal("FILES");
        workspace.AllPanes.Single(pane => pane.Key == "NeoclassicalCdRip").Rows
            .Should().ContainSingle(row => row.DiscId == 10);
        workspace.AllPanes.Single(pane => pane.IsUnknown).Rows
            .Should().BeEmpty();

        await workspace.SetDataScopeAsync(LibraryDataScope.All);

        workspace.DockedPanes.Select(pane => pane.Header).Should().Equal("FILES");
        workspace.SelectedPane!.Rows
            .Should().Contain(row => row.DiscId == 10 && row.Root == "MUSIC")
            .And.Contain(row => row.DiscId == 10 && row.Root == "INCOMING");
    }

    [Fact]
    public async Task Scoped_manual_refresh_uses_only_catalog_discs_in_the_selected_data_set()
    {
        var fixture = CreateFixture();
        var workspace = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);
        await workspace.SetDataScopeAsync(LibraryDataScope.Prime);
        await workspace.EnsurePreparedAsync();
        var pane = workspace.AllPanes.Single(candidate => candidate.Key == "NeoclassicalMusic");

        pane.RefreshCurrentTabCommand.Execute(null);
        await WaitUntilAsync(() => !pane.IsRefreshing);

        fixture.ScanService.Requests.Should().ContainSingle();
        fixture.ScanService.Requests.Single().SelectedDiscs
            .Select(disc => disc.DiscId)
            .Should().BeEquivalentTo([10]);
    }

    [Fact]
    public async Task Stale_evidence_stays_in_the_snapshot_without_appearing_in_the_folder_tree_tabs()
    {
        var fixture = CreateFixture();
        var orphan = fixture.Snapshot.Current.DiscLocations.Single() with
        {
            RootKey = "NeoclassicalCdRip",
            RelativeFolderPath = "0999 Orphan",
            ObservedDiscIndex = 999,
            CatalogDiscId = null,
            Status = AudioLocationStatus.Stale
        };
        fixture.Snapshot.Current = fixture.Snapshot.Current with
        {
            DiscLocations = [orphan],
            AudioFileLocations = [new(orphan, "01 - Orphan.flac", 1, AudioLocationStatus.Stale, null, null)]
        };
        var workspace = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);
        await workspace.SetDataScopeAsync(LibraryDataScope.New);
        await workspace.EnsurePreparedAsync();

        workspace.DockedPanes.Select(pane => pane.Header).Should().Equal("FILES");
        workspace.DockedPanes.SelectMany(pane => pane.Rows).Should().BeEmpty();
        fixture.Snapshot.Current.DiscLocations.Should().ContainSingle().Which.Should().Be(orphan);
    }

    [Fact]
    public async Task Workspace_prepares_in_background_without_scanning_and_preserves_pane_on_detach()
    {
        var fixture = CreateFixture();
        var workspace = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);

        workspace.AllPanes.Should().BeEmpty();
        fixture.Snapshot.RefreshCount.Should().Be(0);

        await workspace.EnsurePreparedAsync();

        workspace.AllPanes.Count(pane => pane.Kind == FolderTreePaneKind.Files).Should().Be(4);
        workspace.SelectedPane.Should().BeSameAs(
            workspace.AllPanes.Single(pane => pane.Key == $"{workspace.GenreFilter}AllLocations"));
        workspace.AllPanes.Single(pane => pane.Key == "NeoclassicalMusic").ScopeText
            .Should().Be(@"Root: F:\MUSIC    Category: NEOCLASSICAL");
        workspace.AllPanes.Single(pane => pane.IsUnknown).ScopeText
            .Should().Be("Audio without a matching catalog disc in ALL");
        workspace.AllPanes.Single(pane => pane.Key == $"{workspace.GenreFilter}AllLocations").Rows
            .Should().ContainSingle(row => row.DiscId == 10 && row.Status == "known")
            .Which.Should().Match<FolderTreeRowViewModel>(row =>
                row.Category == "100: First disc"
                && row.FolderCategory == @"MUSIC\Composer\First #0100"
                && row.PhysicalTrackIndex == 1
                && row.FilePath == "01 - First.flac");
        await workspace.SetDataScopeAsync(LibraryDataScope.New);
        workspace.AllPanes.Single(pane => pane.IsUnknown).Rows
            .Should().BeEmpty();
        fixture.Snapshot.RefreshCount.Should().Be(1);
        fixture.ScanService.ScanCount.Should().Be(0);

        var incomingPane = workspace.AllPanes.Single(pane => pane.Key == "NeoclassicalCdRip");
        incomingPane.SearchText = "First";
        incomingPane.VerticalOffset = 73;
        workspace.SelectedPane = incomingPane;
        workspace.Detach(incomingPane);

        workspace.DockedPanes.Should().NotContain(incomingPane);
        incomingPane.IsDetached.Should().BeTrue();
        workspace.SelectedPane.Should().NotBeSameAs(incomingPane);
        incomingPane.SearchText.Should().Be("First");
        incomingPane.VerticalOffset.Should().Be(73);
        fixture.ScanService.ScanCount.Should().Be(0);

        workspace.Reattach(incomingPane);
        workspace.DockedPanes.Select(pane => pane.Header)
            .Should().Equal("FILES");
        workspace.SelectedPane.Should().BeSameAs(incomingPane);
    }

    [Fact]
    public async Task Startup_scan_warning_uses_last_known_rows_and_temporarily_disables_manual_refresh()
    {
        var fixture = CreateFixture();
        var startupScan = new MutableStartupScanService(
            AudioLocationStartupScanState.Running(54));
        var locations = new AudioLocationPresentationService(
            fixture.Snapshot,
            fixture.ScanService,
            startupScanService: startupScan);
        var workspace = new FolderTreeWorkspaceViewModel(locations, fixture.Settings);

        await workspace.EnsurePreparedAsync();

        var pane = workspace.SelectedPane!;
        pane.Rows.Should().ContainSingle();
        pane.StatusText.Should().Be(
            "Startup scan in progress — 0 of 54 roots scanned; showing last-known SQL rows");
        pane.RefreshCurrentTabCommand.CanExecute(null).Should().BeFalse();

        var projectedRow = pane.Rows.Single();
        var projectedVersion = locations.ChangeVersion;
        startupScan.Publish(new AudioLocationStartupScanState(
            AudioLocationStartupScanPhase.Running,
            27,
            54,
            "Next",
            [],
            [],
            null));

        pane.Rows.Should().ContainSingle().Which.Should().BeSameAs(projectedRow);
        pane.StatusText.Should().Be(
            "Startup scan in progress — 27 of 54 roots scanned; showing last-known SQL rows");
        locations.ChangeVersion.Should().Be(projectedVersion);

        await fixture.Snapshot.RefreshAsync(TestContext.Current.CancellationToken);
        startupScan.Publish(new AudioLocationStartupScanState(
            AudioLocationStartupScanPhase.Completed,
            54,
            54,
            null,
            [],
            [],
            null));
        await WaitUntilAsync(() => pane.RefreshCurrentTabCommand.CanExecute(null));

        pane.StatusText.Should().Be("1 audio file from the last successful scan");
        locations.ChangeVersion.Should().Be(projectedVersion + 1);
    }

    [Fact]
    public async Task Startup_scan_progress_is_separate_from_one_terminal_location_change()
    {
        var fixture = CreateFixture();
        var startupScan = new MutableStartupScanService(
            AudioLocationStartupScanState.Running(54));
        var locations = new AudioLocationPresentationService(
            fixture.Snapshot,
            fixture.ScanService,
            startupScanService: startupScan);
        var startupStateChangeCount = 0;
        var locationChangeCount = 0;
        locations.StartupScanStateChanged += (_, _) => startupStateChangeCount++;
        locations.LocationsChanged += (_, _) => locationChangeCount++;

        for (var completedRootCount = 1; completedRootCount <= 54; completedRootCount++)
        {
            startupScan.Publish(new AudioLocationStartupScanState(
                AudioLocationStartupScanPhase.Running,
                completedRootCount,
                54,
                completedRootCount < 54 ? $"Root {completedRootCount + 1}" : null,
                [],
                [],
                null));
        }

        startupStateChangeCount.Should().Be(54);
        locationChangeCount.Should().Be(0);
        locations.ChangeVersion.Should().Be(0);

        await fixture.Snapshot.RefreshAsync(TestContext.Current.CancellationToken);
        startupScan.Publish(new AudioLocationStartupScanState(
            AudioLocationStartupScanPhase.Completed,
            54,
            54,
            null,
            [],
            [],
            null));

        startupStateChangeCount.Should().Be(55);
        locationChangeCount.Should().Be(1);
        locations.ChangeVersion.Should().Be(1);
    }

    [Fact]
    public async Task Location_change_dispatch_does_not_depend_on_synchronization_context_object_identity()
    {
        var fixture = CreateFixture();
        var startupScan = new MutableStartupScanService(
            AudioLocationStartupScanState.Running(54));
        var context = new NonPreservingSynchronizationContext(maximumPosts: 8);
        var previousContext = SynchronizationContext.Current;
        AudioLocationPresentationService locations;
        FolderTreeWorkspaceViewModel workspace;

        try
        {
            SynchronizationContext.SetSynchronizationContext(context);
            locations = new AudioLocationPresentationService(
                fixture.Snapshot,
                fixture.ScanService,
                startupScanService: startupScan);
            workspace = new FolderTreeWorkspaceViewModel(locations, fixture.Settings);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previousContext);
        }

        await fixture.Snapshot.RefreshAsync(TestContext.Current.CancellationToken);
        startupScan.Publish(new AudioLocationStartupScanState(
            AudioLocationStartupScanPhase.Completed,
            54,
            54,
            null,
            [],
            [],
            null));

        context.PostCount.Should().Be(2);
        workspace.IsPrepared.Should().BeFalse();
    }

    [Fact]
    public void Startup_scan_progress_does_not_fan_out_dispatcher_posts_to_unopened_workspaces()
    {
        var fixture = CreateFixture();
        var startupScan = new MutableStartupScanService(
            AudioLocationStartupScanState.Running(54));
        var context = new NonPreservingSynchronizationContext(maximumPosts: 60);
        var previousContext = SynchronizationContext.Current;
        AudioLocationPresentationService locations;
        FolderTreeWorkspaceViewModel[] workspaces;

        try
        {
            SynchronizationContext.SetSynchronizationContext(context);
            locations = new AudioLocationPresentationService(
                fixture.Snapshot,
                fixture.ScanService,
                startupScanService: startupScan);
            workspaces = Enumerable.Range(0, 20)
                .Select(_ => new FolderTreeWorkspaceViewModel(locations, fixture.Settings))
                .ToArray();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previousContext);
        }

        for (var completedRootCount = 1; completedRootCount <= 54; completedRootCount++)
        {
            startupScan.Publish(new AudioLocationStartupScanState(
                AudioLocationStartupScanPhase.Running,
                completedRootCount,
                54,
                completedRootCount < 54 ? $"Root {completedRootCount + 1}" : null,
                [],
                [],
                null));
        }

        context.PostCount.Should().Be(54);
        workspaces.Should().OnlyContain(workspace => !workspace.IsPrepared);
    }

    [Fact]
    public async Task File_selection_waits_for_matching_visual_completion_and_ignores_superseded_results()
    {
        var fixture = CreateFixture();
        var workspace = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);
        await workspace.EnsurePreparedAsync();
        var pane = workspace.SelectedPane!;
        var row = pane.Rows.Single();

        var firstRequest = workspace.SelectFileAsync(
            row.Location!.DiscLocation.RootKey,
            row.DiscId!.Value,
            row.Location!.DiscLocation.RelativeFolderPath,
            row.Location.RelativeFilePath);
        pane.TryGetPendingSelection(out var firstPending, out var firstRequestId).Should().BeTrue();
        firstPending.Should().BeSameAs(row);
        firstRequest.IsCompleted.Should().BeFalse(
            "the workspace must not report success before WPF confirms final placement");

        var secondRequest = pane.RequestSelectionAsync(row);
        (await firstRequest).Should().BeFalse("a newer visual request supersedes the earlier one");
        pane.TryGetPendingSelection(out var secondPending, out var secondRequestId).Should().BeTrue();
        secondPending.Should().BeSameAs(row);
        secondRequestId.Should().BeGreaterThan(firstRequestId);

        pane.CompletePendingSelection(firstRequestId, success: true);
        secondRequest.IsCompleted.Should().BeFalse("a stale callback cannot complete the newer request");

        pane.CompletePendingSelection(secondRequestId, success: true);
        (await secondRequest).Should().BeTrue();
        pane.TryGetPendingSelection(out _, out _).Should().BeFalse();
    }

    [Fact]
    public async Task File_selection_can_complete_synchronously_from_the_selection_request_handler()
    {
        var fixture = CreateFixture();
        var workspace = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);
        await workspace.EnsurePreparedAsync();
        var pane = workspace.SelectedPane!;
        var row = pane.Rows.Single();
        pane.SelectionRequested += (_, _) =>
        {
            pane.TryGetPendingSelection(out _, out var requestId).Should().BeTrue();
            pane.CompletePendingSelection(requestId, success: true);
        };

        var result = await pane.RequestSelectionAsync(row);

        result.Should().BeTrue();
        pane.TryGetPendingSelection(out _, out _).Should().BeFalse();
    }

    [Fact]
    public async Task Detach_command_requests_the_owning_workspace_pane()
    {
        var fixture = CreateFixture();
        var workspace = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);
        FolderTreePaneViewModel? requestedPane = null;
        workspace.DetachRequested += (_, pane) => requestedPane = pane;
        await workspace.SetDataScopeAsync(LibraryDataScope.New);
        await workspace.EnsurePreparedAsync();
        var incomingPane = workspace.AllPanes.Single(pane => pane.Key == "NeoclassicalCdRip");

        incomingPane.DetachCommand.Execute(null);
        await WaitUntilAsync(() => requestedPane is not null);

        requestedPane.Should().BeSameAs(incomingPane);
    }

    [Fact]
    public async Task Workspace_migrates_the_former_cd_rip_default_once_and_then_preserves_explicit_selection()
    {
        var fixture = CreateFixture();
        fixture.Settings.SaveUiState(new StoredUiState
        {
            FolderTreeSelectedTabKey = "NeoclassicalCdRip",
            FolderTreeSelectedTabKeys = new Dictionary<string, string>
            {
                ["Neoclassical"] = "NeoclassicalCdRip",
                ["Modern"] = "ModernMusicLessGood"
            }
        });

        var workspace = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);
        await workspace.SetDataScopeAsync(LibraryDataScope.New);
        await workspace.EnsurePreparedAsync();

        workspace.SelectedPane.Should().BeSameAs(
            workspace.AllPanes.Single(pane => pane.Key == "NeoclassicalCdRip"));
        fixture.Settings.State!.FolderTreeSelectedTabKeys!["Modern"]
            .Should().Be("ModernMusicLessGood");

        workspace.SelectedPane = workspace.AllPanes.Single(pane => pane.Key == "NeoclassicalCdRip");
        var reopened = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);
        await reopened.SetDataScopeAsync(LibraryDataScope.New);
        await reopened.EnsurePreparedAsync();

        reopened.SelectedPane.Should().BeSameAs(
            reopened.AllPanes.Single(pane => pane.Key == "NeoclassicalCdRip"));
    }

    [Fact]
    public void Display_resolution_lists_every_known_disc_folder_without_treating_multiple_occurrences_as_a_conflict()
    {
        var fixture = CreateFixture(includeMultipleOccurrence: true);

        var display = fixture.Service.ResolveDiscLocations([10]);

        display.DiscFilePaths.Split(Environment.NewLine).Should().Equal(
            @"F:\MUSIC\NEOCLASSICAL\Composer\First #0100",
            @"F:\CD-RIP\NEOCLASSICAL\0100 First");
        display.Status.Should().Be("known");
        fixture.ScanService.ScanCount.Should().Be(0);
    }

    [Fact]
    public async Task Explicit_refresh_command_scans_only_when_invoked()
    {
        var fixture = CreateFixture();
        var workspace = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);
        await workspace.EnsurePreparedAsync();
        var pane = workspace.AllPanes.Single(candidate => candidate.Key == "NeoclassicalMusic");

        fixture.ScanService.ScanCount.Should().Be(0);
        pane.RefreshCurrentTabCommand.Execute(null);
        await WaitUntilAsync(() => !pane.IsRefreshing);

        fixture.ScanService.ScanCount.Should().Be(1);
        var request = fixture.ScanService.Requests.Should().ContainSingle(request =>
                request.RootKey == "NeoclassicalMusic"
                && request.Scope == AudioLocationScanScope.Root)
            .Which;
        request.SelectedDiscs.Select(disc => disc.DiscId)
            .Should().BeEquivalentTo([10, 20]);
    }

    [Fact]
    public async Task Unavailable_root_lists_last_known_files_in_missing_and_preserves_them_for_recovery()
    {
        var fixture = CreateFixture(includeMultipleOccurrence: true);
        var initial = fixture.Snapshot.Current;
        fixture.Snapshot.Current = initial with
        {
            Roots = initial.Roots.Select(root => root.Key == "NeoclassicalMusic"
                ? root with { LastFailedScanUtc = DateTime.UtcNow }
                : root).ToArray()
        };
        var workspace = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);
        await workspace.SetDataScopeAsync(LibraryDataScope.Prime);
        await workspace.EnsurePreparedAsync();

        workspace.DockedPanes.Select(pane => pane.Header).Should().Equal("FILES", "MISSING");
        AudioStorageMessages.BuildPersistentErrors(null, fixture.Snapshot.Current).Should()
            .Contain("PRIME audio folder unavailable");
        workspace.SelectedPane!.Rows.Should().ContainSingle()
            .Which.LocationStatus.Should().Be(AudioLocationStatus.UnavailableRoot);
        var missing = workspace.DockedPanes.Single(pane => pane.IsMissing);
        var unavailableFile = missing.Rows.Should().ContainSingle().Which;
        unavailableFile.FilePath.Should().Be("01 - First.flac");
        unavailableFile.Status.Should().Be("missing (root unavailable)");
        unavailableFile.Location!.Status.Should().Be(AudioLocationStatus.Known);
        missing.SetSelectedRows([unavailableFile]);
        missing.ForgetSelectedLocationsCommand.CanExecute(null).Should().BeFalse();
        fixture.Snapshot.Current.AudioFileLocations.Should().HaveCount(2)
            .And.OnlyContain(row => row.Status == AudioLocationStatus.Known);
        CatalogDiscAudioTargetResolver.ResolvePlayable(fixture.Snapshot.Current, 10, LibraryDataScope.Prime)
            .Should().BeNull();

        await workspace.SetDataScopeAsync(LibraryDataScope.All);
        workspace.SelectedPane!.Rows.Should().HaveCount(2)
            .And.Contain(row => row.Root == "INCOMING" && row.Status == "known");
        missing = workspace.DockedPanes.Single(pane => pane.IsMissing);
        missing.Rows.Should().ContainSingle().Which.Root.Should().Be("MUSIC");
        workspace.SelectedPane = missing;

        fixture.Snapshot.Current = initial;
        await workspace.ReloadRowsAsync();
        AudioStorageMessages.BuildPersistentErrors(null, fixture.Snapshot.Current).Should().BeNull();
        workspace.DockedPanes.Select(pane => pane.Header).Should().Equal("FILES");
        workspace.SelectedPane!.Kind.Should().Be(FolderTreePaneKind.Files);
        workspace.SelectedPane!.Rows.Should().HaveCount(2)
            .And.OnlyContain(row => row.Status == "known");
    }

    [Fact]
    public async Task Empty_unavailable_source_stays_quiet_in_files_and_startup_status_but_scan_errors_show()
    {
        var fixture = CreateFixture();
        var initial = fixture.Snapshot.Current;
        var root = initial.Roots.Single(candidate => candidate.Key == "NeoclassicalMusic") with { LastFailedScanUtc = DateTime.UtcNow };
        fixture.Snapshot.Current = initial with
        {
            Roots = initial.Roots.Select(candidate => candidate.Key == root.Key ? root : candidate).ToArray(),
            AudioFileLocations = []
        };
        fixture.Snapshot.Current.DiscLocations.Should().Contain(folder => folder.RootKey == root.Key);
        var missing = new AudioLocationScanIssue(AudioLocationScanIssue.MissingRootCode, root.RootPath,
            AudioLocationStatus.UnavailableRoot, "The configured audio storage root is unavailable.");
        var startupScan = new MutableStartupScanService(new AudioLocationStartupScanState(
            AudioLocationStartupScanPhase.CompletedWithIssues, 1, 1, null,
            [new AudioLocationStartupRootSummary(root.Key, false, 0, 0, [missing])], [], null));
        var locations = new AudioLocationPresentationService(fixture.Snapshot, fixture.ScanService, startupScanService: startupScan);
        var workspace = new FolderTreeWorkspaceViewModel(locations, fixture.Settings);
        await workspace.SetDataScopeAsync(LibraryDataScope.Prime);
        await workspace.EnsurePreparedAsync();

        var files = workspace.SelectedPane!;
        files.Rows.Should().BeEmpty();
        files.StatusText.Should().Be("0 audio files from the last successful scan");
        workspace.DockedPanes.Select(pane => pane.Header).Should().Equal("FILES");

        files.SetLastScanIssues(root.Key, [new AudioLocationScanIssue("root-enumeration-failed", root.RootPath,
            AudioLocationStatus.UnavailableRoot, "Access denied.")]);
        await workspace.ReloadRowsAsync();
        files.Rows.Should().ContainSingle().Which.FilePath.Should().Be("Access denied.");
    }

    [Fact]
    public void Files_refresh_publishes_unknown_for_the_tier_and_resolving_it_closes_a_detached_tab() =>
        WpfTestThread.RunWithDispatcher(async () =>
    {
        var fixture = CreateFixture();
        using var first = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);
        using var second = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings, genreFilter: "Baroque");
        await first.SetDataScopeAsync(LibraryDataScope.New);
        await second.SetDataScopeAsync(LibraryDataScope.New);
        await first.EnsurePreparedAsync();
        await second.EnsurePreparedAsync();

        first.DockedPanes.Should().NotContain(pane => pane.IsUnknown);
        second.DockedPanes.Should().NotContain(pane => pane.IsUnknown);
        var files = first.DockedPanes.Single(pane => pane.Kind == FolderTreePaneKind.Files);
        var discovered = new UnmatchedAudioLocation("NeoclassicalCdRip", @"A new recording\01 - Work.flac", null, false, DateTime.UtcNow);
        fixture.ScanService.OnScanAsync = (_, _) =>
        {
            fixture.Snapshot.Current = fixture.Snapshot.Current with { UnmatchedLocations = [discovered] };
            return Task.CompletedTask;
        };
        files.RefreshCurrentTabCommand.Execute(null);
        await WaitUntilAsync(() => !files.IsRefreshing && first.DockedPanes.Any(pane => pane.IsUnknown)
            && second.DockedPanes.Any(pane => pane.IsUnknown));

        var unknown = first.DockedPanes.Single(pane => pane.IsUnknown);
        first.SelectedPane = unknown;
        second.SelectedPane = second.DockedPanes.Single(pane => pane.IsUnknown);
        unknown.Rows.Should().ContainSingle().Which.Should().Match<FolderTreeRowViewModel>(row =>
            row.DiscId == null && row.Location == null && row.Status == "unmatched"
            && row.UnmatchedTarget!.Path == @"F:\CD-RIP\NEOCLASSICAL\A new recording\01 - Work.flac");
        second.SelectedPane!.Rows.Should().BeEquivalentTo(unknown.Rows);
        fixture.ScanService.Requests.Should().ContainSingle(request => request.RootKey == "NeoclassicalCdRip");
        unknown.StatusText.Should().Be("1 unmatched location from the last successful scan");

        first.Detach(unknown);
        unknown.IsDetached.Should().BeTrue();
        fixture.ScanService.OnScanAsync = (_, _) =>
        {
            fixture.Snapshot.Current = fixture.Snapshot.Current with { UnmatchedLocations = [] };
            return Task.CompletedTask;
        };
        unknown.RefreshCurrentTabCommand.Execute(null);
        await WaitUntilAsync(() => !unknown.IsRefreshing && !unknown.IsDetached
            && second.DockedPanes.All(pane => !pane.IsUnknown));
        unknown.Rows.Should().BeEmpty();
        first.SelectedPane.Should().BeSameAs(files);
        second.SelectedPane.Should().BeSameAs(second.DockedPanes.SingleOrDefault());
    });

    [Fact]
    public async Task Genreless_sources_keep_known_discs_in_the_saved_genre_and_offer_exact_unmatched_paths()
    {
        var now = DateTime.UtcNow;
        const string path = @"F:\CD-RIP\-incoming-";
        var source = new AudioStorageRoot("new-source", "NEW", path, AudioStorageRootRole.Staging, 2);
        var loose = new UnmatchedAudioLocation(source.Key, "Loose.flac", null, false, now);
        var empty = new UnmatchedAudioLocation(source.Key, "0210 Empty", 210, true, now);
        var fixture = CreateFixture(unmatched: [loose, empty,
            new UnmatchedAudioLocation("NeoclassicalMusic", "Prime loose.flac", null, false, now)]);
        var catalogFolder = fixture.Snapshot.Current.DiscLocations.Single() with { RootKey = source.Key };
        fixture.Snapshot.Current = fixture.Snapshot.Current with
        {
            Roots = fixture.Snapshot.Current.Roots.Append(source).ToArray(),
            DiscLocations = [catalogFolder],
            AudioFileLocations = [new(catalogFolder, "01 - First.flac", 1, AudioLocationStatus.Known, now, now)]
        };
        var external = new RecordingExternalActions();
        using var neo = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings,
            pathRevealService: external, externalAudioPlayerService: external);
        using var baroque = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings, genreFilter: "Baroque");
        await neo.SetDataScopeAsync(LibraryDataScope.New);
        await baroque.SetDataScopeAsync(LibraryDataScope.New);
        await neo.EnsurePreparedAsync();
        await baroque.EnsurePreparedAsync();

        neo.SelectedPane!.Rows.Should().ContainSingle(row => row.DiscId == 10);
        baroque.SelectedPane!.Rows.Should().BeEmpty();
        var unknown = neo.DockedPanes.Single(pane => pane.IsUnknown);
        unknown.Rows.Should().BeEquivalentTo(baroque.DockedPanes.Single(pane => pane.IsUnknown).Rows);
        unknown.SetSelectedRows([unknown.Rows.Single(row => row.FilePath == "Loose.flac")]);
        unknown.EditCatalogEntryCommand.CanExecute(null).Should().BeFalse();
        unknown.PlayInMusicPlayerCommand.Execute(null);
        await WaitUntilAsync(() => external.LastPlayed is not null);
        external.LastPlayed.Should().Be(Path.Combine(path, loose.RelativePath));

        unknown.SetSelectedRows([unknown.Rows.Single(row => row.DiscIndex == 210)]);
        unknown.PlayInMusicPlayerCommand.CanExecute(null).Should().BeFalse();
        unknown.RevealInFileManagerCommand.Execute(null);
        await WaitUntilAsync(() => external.LastRevealed is not null);
        external.LastRevealed.Should().Be(new PathRevealTarget(Path.Combine(path, empty.RelativePath), PathRevealTargetKind.Folder));

        await neo.SetDataScopeAsync(LibraryDataScope.Prime);
        unknown.Rows.Should().ContainSingle().Which.FilePath.Should().Be("Prime loose.flac");
        neo.SelectedPane = unknown;
        await neo.SetDataScopeAsync(LibraryDataScope.All);
        unknown.Rows.Should().HaveCount(3);
        await neo.SetDataScopeAsync(LibraryDataScope.SecondSort);
        neo.DockedPanes.Should().NotContain(pane => pane.IsUnknown);
        await neo.SetDataScopeAsync(LibraryDataScope.Prime);
        neo.SelectedPane.Should().BeSameAs(unknown);
    }

    [Fact]
    public async Task Cancelling_an_unknown_refresh_still_applies_a_location_update_received_while_busy()
    {
        var scanBlock = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fixture = CreateFixture(includeMultipleOccurrence: true,
            unmatched: [new UnmatchedAudioLocation("NeoclassicalCdRip", "Loose.flac", null, false, DateTime.UtcNow)]);
        fixture.ScanService.OnScanAsync = (_, token) => scanBlock.Task.WaitAsync(token);
        var workspace = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);
        await workspace.SetDataScopeAsync(LibraryDataScope.New);
        await workspace.EnsurePreparedAsync();
        var files = workspace.DockedPanes.Single(pane => pane.Kind == FolderTreePaneKind.Files);
        var unknown = workspace.DockedPanes.Single(pane => pane.IsUnknown);
        files.Rows.Should().ContainSingle(row => row.Status == "known");

        unknown.RefreshCurrentTabCommand.Execute(null);
        await WaitUntilAsync(() => fixture.ScanService.ScanCount == 1);
        fixture.Snapshot.Current = fixture.Snapshot.Current with
        {
            Roots = fixture.Snapshot.Current.Roots.Select(root => root.Role == AudioStorageRootRole.Staging
                ? root with { LastFailedScanUtc = DateTime.UtcNow }
                : root).ToArray()
        };
        await fixture.Snapshot.RefreshAsync(TestContext.Current.CancellationToken);

        unknown.CancelRefreshCommand.Execute(null);
        await WaitUntilAsync(() => files.Rows.Any(row => row.Status == "unavailable root"));
        files.Rows.Should().ContainSingle();
        unknown.Rows.Should().ContainSingle().Which.Status.Should().Be("source unavailable");
    }

    private static IReadOnlyCollection<AudioStorageRoot> CreateConfiguredRoots() =>
        AudioGenreStorageCatalog.CreateConfiguredRoots(new AudioStorageOptions
        {
            CuratedBasePath = @"C:\Music",
            SecondaryBasePath = @"C:\Music - Less Good",
            StagingBasePath = @"C:\CD-RIP"
        });

    [Fact]
    public async Task A_missing_tab_appears_for_the_physical_tier_and_genre_and_returns_to_files_when_empty()
    {
        var fixture = CreateFixture(includeMultipleOccurrence: true);
        var initial = fixture.Snapshot.Current;
        var workspace = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);
        await workspace.SetDataScopeAsync(LibraryDataScope.Prime);
        await workspace.EnsurePreparedAsync();
        var files = workspace.DockedPanes.Should().ContainSingle().Subject;

        fixture.Snapshot.Current = fixture.Snapshot.Current with
        {
            AudioFileLocations = initial.AudioFileLocations.Select(location =>
                location.DiscLocation.RootKey == "NeoclassicalMusic"
                    ? location with { Status = AudioLocationStatus.Missing }
                    : location).ToArray()
        };
        await fixture.Snapshot.RefreshAsync(TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => workspace.DockedPanes.Any(pane => pane.IsMissing));

        workspace.DockedPanes.Select(pane => pane.Header).Should().Equal("FILES", "MISSING");
        workspace.SelectedPane.Should().BeSameAs(files);
        files.Rows.Should().NotContain(row => row.Location != null);
        var missing = workspace.DockedPanes.Single(pane => pane.IsMissing);
        missing.Rows.Should().ContainSingle().Which.Status.Should().Be("missing");
        workspace.SelectedPane = missing;

        await workspace.SetDataScopeAsync(LibraryDataScope.New);
        workspace.DockedPanes.Select(pane => pane.Header).Should().Equal("FILES");
        await workspace.SetDataScopeAsync(LibraryDataScope.SecondSort);
        workspace.DockedPanes.Select(pane => pane.Header).Should().Equal("FILES");
        await workspace.SetDataScopeAsync(LibraryDataScope.All);
        workspace.DockedPanes.Single(pane => pane.IsMissing).Rows
            .Should().ContainSingle().Which.FolderCategory.Should().StartWith("MUSIC");

        await workspace.SetDataScopeAsync(LibraryDataScope.Prime);
        workspace.SelectedPane = missing;
        fixture.Snapshot.Current = initial with { Version = fixture.Snapshot.Current.Version };
        await fixture.Snapshot.RefreshAsync(TestContext.Current.CancellationToken);
        await WaitUntilAsync(() => workspace.DockedPanes.Count == 1 && ReferenceEquals(workspace.SelectedPane, files));
        workspace.SelectedPane.Should().BeSameAs(files);
        files.Rows.Should().ContainSingle().Which.Status.Should().Be("known");
    }

    [Fact]
    public async Task Missing_file_moves_to_missing_while_its_active_folder_stays_in_files()
    {
        var fixture = CreateFixture();
        var knownDisc = fixture.Snapshot.Current.DiscLocations.Single();
        var staleDisc = knownDisc with
        {
            Status = AudioLocationStatus.Stale,
            LastVerifiedUtc = DateTime.UtcNow.AddDays(-2)
        };
        var activeDiscWithMissingFile = new AudioDiscLocationObservation(
            "NeoclassicalCdRip",
            "0200 Unknown disc",
            200,
            null,
            AudioFolderNamingFormat.Leading,
            AudioLocationStatus.Known,
            20,
            DateTime.UtcNow,
            DateTime.UtcNow);
        fixture.Snapshot.Current = fixture.Snapshot.Current with
        {
            DiscLocations = [staleDisc, activeDiscWithMissingFile],
            AudioFileLocations =
            [
                new AudioFileLocationObservation(
                    staleDisc,
                    "01 - First.flac",
                    1,
                    AudioLocationStatus.Known,
                    DateTime.UtcNow.AddDays(-2),
                    DateTime.UtcNow.AddDays(-2)),
                new AudioFileLocationObservation(
                    activeDiscWithMissingFile,
                    "01 - Missing.flac",
                    1,
                    AudioLocationStatus.Missing,
                    DateTime.UtcNow.AddDays(-2),
                    DateTime.UtcNow.AddDays(-2))
            ]
        };
        var workspace = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);

        await workspace.SetDataScopeAsync(LibraryDataScope.New);
        await workspace.EnsurePreparedAsync();

        workspace.AllPanes.Single(pane => pane.Key == "NeoclassicalMusic").Rows
            .Should().NotContain(row => row.DiscId == 10);
        workspace.AllPanes.Single(pane => pane.Key == "NeoclassicalCdRip").Rows
            .Should().ContainSingle(row =>
                row.DiscId == 20 && row.FilePath == "(no FLAC files)");
        var missing = workspace.DockedPanes.Single(pane => pane.IsMissing);
        missing.Rows.Should().ContainSingle(row =>
            row.DiscId == 20
            && row.FilePath == "01 - Missing.flac"
            && row.Status == "missing"
            && row.DiscLocation == activeDiscWithMissingFile);
        workspace.DockedPanes.Should().NotContain(pane => pane.IsUnknown);
    }

    [Theory]
    [InlineData(AudioLocationStatus.Unknown, "no usable classification")]
    [InlineData(AudioLocationStatus.Unverified, "not yet been confirmed")]
    [InlineData(AudioLocationStatus.Known, "found during a successful filesystem scan")]
    [InlineData(AudioLocationStatus.Conflict, "conflicts with other identity evidence")]
    [InlineData(AudioLocationStatus.Stale, "path may still exist")]
    [InlineData(AudioLocationStatus.Missing, "did not find it on disk")]
    [InlineData(AudioLocationStatus.Ambiguous, "one unambiguous Disc ID")]
    [InlineData(AudioLocationStatus.Excluded, "intentionally outside the scanned inventory")]
    [InlineData(AudioLocationStatus.UnavailableRoot, "does not prove")]
    public void Every_folder_tree_status_has_a_plain_language_explanation(
        AudioLocationStatus status,
        string expectedText)
    {
        var row = new FolderTreeRowViewModel(
            1,
            1,
            1,
            "Disc",
            "Disc",
            "MUSIC",
            "Folder",
            "File.flac",
            status.ToString().ToLowerInvariant(),
            null,
            LocationStatus: status);

        row.StatusExplanation.Should().Contain(expectedText);
    }

    [Fact]
    public async Task Unverified_observation_waits_for_a_confirming_scan_before_appearing()
    {
        var fixture = CreateFixture();
        var knownMusicDisc = fixture.Snapshot.Current.DiscLocations.Single();
        var unverifiedIncomingDisc = knownMusicDisc with
        {
            RootKey = "NeoclassicalCdRip",
            RelativeFolderPath = @"Imported\First #0100",
            Status = AudioLocationStatus.Unverified
        };
        fixture.Snapshot.Current = fixture.Snapshot.Current with
        {
            DiscLocations = [knownMusicDisc, unverifiedIncomingDisc],
            AudioFileLocations =
            [
                .. fixture.Snapshot.Current.AudioFileLocations,
                new AudioFileLocationObservation(
                    unverifiedIncomingDisc,
                    "01 - Imported.flac",
                    1,
                    AudioLocationStatus.Unverified,
                    DateTime.UtcNow,
                    DateTime.UtcNow)
            ]
        };
        var workspace = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);
        await workspace.SetDataScopeAsync(LibraryDataScope.New);

        await workspace.EnsurePreparedAsync();

        workspace.DockedPanes.Select(pane => pane.Header).Should().Equal("FILES");
        workspace.AllPanes.Single(pane => pane.Key == "NeoclassicalCdRip").Rows
            .Should().NotContain(row => row.DiscId == 10);
        fixture.Snapshot.Current.DiscLocations.Should().Contain(unverifiedIncomingDisc);
    }

    [Fact]
    public async Task Forgetting_a_missing_folder_is_confirmed_once_deletes_its_child_observations_and_preserves_catalog()
    {
        var fixture = CreateFixture();
        var missingDisc = fixture.Snapshot.Current.DiscLocations.Single() with
        {
            Status = AudioLocationStatus.Missing
        };
        fixture.Snapshot.Current = fixture.Snapshot.Current with
        {
            DiscLocations = [missingDisc],
            AudioFileLocations =
            [
                new(missingDisc, "01 - First.flac", 1, AudioLocationStatus.Missing, DateTime.UtcNow, DateTime.UtcNow),
                new(missingDisc, "02 - Second.flac", 2, AudioLocationStatus.Missing, DateTime.UtcNow, DateTime.UtcNow)
            ]
        };
        var prompt = new FakeForgetConfirmationPrompt(confirm: true);
        var workspace = new FolderTreeWorkspaceViewModel(
            fixture.Service,
            fixture.Settings,
            forgetConfirmationPrompt: prompt);
        await workspace.SetDataScopeAsync(LibraryDataScope.Prime);
        await workspace.EnsurePreparedAsync();
        var missing = workspace.DockedPanes.Single(pane => pane.IsMissing);
        missing.SetSelectedRows([missing.Rows.Single(row => row.FilePath == "01 - First.flac")]);

        missing.ForgetSelectedLocationsCommand.Execute(null);
        await WaitUntilAsync(() => fixture.Repository.ForgetCalls == 1 && !missing.IsForgettingLocations);

        prompt.Plans.Should().ContainSingle().Which.Should().Match<AudioLocationForgetConfirmationPlan>(
            plan => plan.Targets.Count == 1
                && plan.FolderObservationCount == 1
                && plan.FileObservationCount == 2);
        fixture.Repository.LastTargets.Should().ContainSingle().Which.RelativeFilePath.Should().BeNull();
        fixture.Snapshot.Current.DiscLocations.Should().BeEmpty();
        fixture.Snapshot.Current.AudioFileLocations.Should().BeEmpty();
        fixture.Snapshot.Current.CatalogTracks.Should().Contain(track => track.DiscId == 10);
        workspace.DockedPanes.Select(pane => pane.Header).Should().Equal("FILES");
        missing.StatusText.Should().Contain("folders and files on disk were not changed");
    }

    [Fact]
    public async Task Forgetting_a_missing_child_file_preserves_its_active_folder_and_cancel_does_not_mutate()
    {
        var fixture = CreateFixture();
        var activeDisc = fixture.Snapshot.Current.DiscLocations.Single();
        var missingFile = fixture.Snapshot.Current.AudioFileLocations.Single() with
        {
            Status = AudioLocationStatus.Missing
        };
        fixture.Snapshot.Current = fixture.Snapshot.Current with
        {
            AudioFileLocations = [missingFile]
        };
        var cancelPrompt = new FakeForgetConfirmationPrompt(confirm: false);
        var cancelledWorkspace = new FolderTreeWorkspaceViewModel(
            fixture.Service,
            fixture.Settings,
            forgetConfirmationPrompt: cancelPrompt);
        await cancelledWorkspace.SetDataScopeAsync(LibraryDataScope.Prime);
        await cancelledWorkspace.EnsurePreparedAsync();
        var cancelledMissing = cancelledWorkspace.DockedPanes.Single(pane => pane.IsMissing);
        cancelledMissing.SetSelectedRows([cancelledMissing.Rows.Single(row => row.Status == "missing")]);

        cancelledMissing.ForgetSelectedLocationsCommand.Execute(null);
        await WaitUntilAsync(() => cancelPrompt.Plans.Count == 1);

        fixture.Repository.ForgetCalls.Should().Be(0);
        fixture.Snapshot.Current.AudioFileLocations.Should().ContainSingle();

        var confirmPrompt = new FakeForgetConfirmationPrompt(confirm: true);
        var confirmedWorkspace = new FolderTreeWorkspaceViewModel(
            fixture.Service,
            fixture.Settings,
            forgetConfirmationPrompt: confirmPrompt);
        await confirmedWorkspace.SetDataScopeAsync(LibraryDataScope.Prime);
        await confirmedWorkspace.EnsurePreparedAsync();
        var confirmedMissing = confirmedWorkspace.DockedPanes.Single(pane => pane.IsMissing);
        confirmedMissing.SetSelectedRows([confirmedMissing.Rows.Single(row => row.Status == "missing")]);

        confirmedMissing.ForgetSelectedLocationsCommand.Execute(null);
        await WaitUntilAsync(() => fixture.Repository.ForgetCalls == 1 && !confirmedMissing.IsForgettingLocations);

        fixture.Repository.LastTargets.Should().ContainSingle().Which.RelativeFilePath
            .Should().Be("01 - First.flac");
        fixture.Snapshot.Current.DiscLocations.Should().ContainSingle()
            .Which.Should().Be(activeDisc);
        fixture.Snapshot.Current.AudioFileLocations.Should().BeEmpty();
    }

    [Fact]
    public async Task Successful_shared_refresh_reprojects_every_visible_folder_tree_pane()
    {
        var fixture = CreateFixture();
        var workspace = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);
        await workspace.EnsurePreparedAsync();
        var original = fixture.Snapshot.Current.AudioFileLocations.Single();
        fixture.Snapshot.Current = fixture.Snapshot.Current with
        {
            AudioFileLocations =
            [
                original with { RelativeFilePath = "01 - Renamed.flac" }
            ]
        };

        await fixture.Service.RefreshAsync(
            [new AudioCatalogDiscIdentity(10, 100)],
            ["NeoclassicalMusic"],
            AudioLocationScanScope.Selected,
            cancellationToken: TestContext.Current.CancellationToken);

        workspace.AllPanes.Single(pane => pane.Key == $"{workspace.GenreFilter}AllLocations").Rows
            .Should().ContainSingle(row => row.FilePath == "01 - Renamed.flac");
    }

    [Fact]
    public async Task Conversion_command_aggregates_selected_rows_by_folder_and_requests_review_preview()
    {
        var fixture = CreateFixture();
        var planningService = new FakeTransformationPlanningService();
        var workspace = new FolderTreeWorkspaceViewModel(
            fixture.Service,
            fixture.Settings,
            planningService);
        AudioFolderTransformationPreviewViewModel? preview = null;
        workspace.TransformationPreviewRequested += (_, eventArgs) => preview = eventArgs.Preview;
        await workspace.SetDataScopeAsync(LibraryDataScope.Prime);
        await workspace.EnsurePreparedAsync();
        var pane = workspace.AllPanes.Single(candidate => candidate.Key == "NeoclassicalMusic");
        var row = pane.Rows.Single();
        pane.SetSelectedRows([row, row with { PhysicalTrackIndex = 2, FilePath = "02 - Finale.flac" }]);

        pane.ConvertToTrailingHashCommand.CanExecute(null).Should().BeFalse();
        pane.ConvertToLeadingCommand.CanExecute(null).Should().BeTrue();
        pane.ConvertToLeadingCommand.Execute(null);
        await WaitUntilAsync(() => preview is not null);

        planningService.Selections.Should().ContainSingle().Which.Should().Be(
            new AudioFolderTransformationSelection("NeoclassicalMusic", @"Composer\First #0100"));
        planningService.Target.Should().Be(AudioFolderTransformationTarget.Leading);
        preview!.Summary.Should().Be("0 ready, 0 blocked");
        pane.StatusText.Should().Contain("no folders changed");
        fixture.Snapshot.Current.DiscLocations.Single().RelativeFolderPath
            .Should().Be(@"Composer\First #0100");
    }

    [Fact]
    public async Task Perform_rename_executes_every_ready_folder_without_a_second_confirmation()
    {
        var fixture = CreateFixture();
        var entry = new AudioFolderTransformationPlanEntry(
            "ready-entry",
            "NeoclassicalMusic",
            AudioStorageRootRole.Curated,
            @"Composer\First #0100",
            @"Composer\0100 First",
            @"F:\MUSIC\NEOCLASSICAL\Composer\First #0100",
            @"F:\MUSIC\NEOCLASSICAL\Composer\0100 First",
            new AudioFolderIdentity(100, "First", null, AudioFolderNamingFormat.TrailingHash),
            10,
            100,
            ["01 - First.flac"],
            "fingerprint",
            11,
            10,
            70,
            69,
            [],
            []);
        var planningService = new FakeTransformationPlanningService { Entries = [entry] };
        var executionService = new FakeTransformationExecutionService();
        var workspace = new FolderTreeWorkspaceViewModel(
            fixture.Service,
            fixture.Settings,
            planningService,
            executionService);
        AudioFolderTransformationPreviewViewModel? preview = null;
        workspace.TransformationPreviewRequested += (_, eventArgs) => preview = eventArgs.Preview;
        await workspace.SetDataScopeAsync(LibraryDataScope.Prime);
        await workspace.EnsurePreparedAsync();
        var pane = workspace.AllPanes.Single(candidate => candidate.Key == "NeoclassicalMusic");
        pane.SetSelectedRows([pane.Rows.Single()]);
        pane.ConvertToLeadingCommand.Execute(null);
        await WaitUntilAsync(() => preview is not null);
        preview!.PerformRenameCommand.Execute(null);
        await WaitUntilAsync(() => pane.StatusText == "Folder rename completed");

        executionService.ExecuteCalls.Should().Be(1);
        executionService.ReadyEntryIds.Should().Equal("ready-entry");
        pane.StatusText.Should().Be("Folder rename completed");
    }

    [Fact]
    public async Task Conversion_commands_are_disabled_for_unknown_stale_and_already_target_rows()
    {
        var fixture = CreateFixture();
        var workspace = new FolderTreeWorkspaceViewModel(
            fixture.Service,
            fixture.Settings,
            new FakeTransformationPlanningService());
        await workspace.SetDataScopeAsync(LibraryDataScope.Prime);
        await workspace.EnsurePreparedAsync();
        var music = workspace.AllPanes.Single(pane => pane.Key == "NeoclassicalMusic");
        var row = music.Rows.Single();

        music.SetSelectedRows([row with { Status = "stale", LocationStatus = AudioLocationStatus.Stale }]);
        music.ConvertToLeadingCommand.CanExecute(null).Should().BeFalse();
        music.SetSelectedRows([row]);
        music.ConvertToTrailingHashCommand.CanExecute(null).Should().BeFalse();

        await workspace.SetDataScopeAsync(LibraryDataScope.New);
        var unknown = workspace.AllPanes.Single(pane => pane.IsUnknown);
        unknown.SetSelectedRows(unknown.Rows);
        unknown.ConvertToTrailingHashCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public void Pane_row_replacement_publishes_one_collection_reset_for_a_large_catalog()
    {
        var pane = new FolderTreePaneViewModel(
            "Unknown",
            "Unknown",
            "Unknown",
            null,
            (_, _) => Task.CompletedTask,
            _ => { },
            _ => { },
            (_, _, _) => { });
        var notifications = new List<System.Collections.Specialized.NotifyCollectionChangedEventArgs>();
        pane.Rows.CollectionChanged += (_, eventArgs) => notifications.Add(eventArgs);
        var rows = Enumerable.Range(1, 8212)
            .Select(index => new FolderTreeRowViewModel(
                index,
                index,
                1,
                $"Disc {index}",
                $"Summary {index}",
                "Unknown",
                "unknown",
                "unknown",
                "unknown",
                null,
                $"{index}: Disc {index}",
                "unknown"))
            .ToArray();

        pane.SetRows(rows);

        pane.Rows.Should().HaveCount(8212);
        pane.RowsView.GroupDescriptions
            .Cast<System.Windows.Data.PropertyGroupDescription>()
            .Select(description => description.PropertyName)
            .Should().Equal(
                nameof(FolderTreeRowViewModel.Category),
                nameof(FolderTreeRowViewModel.FolderCategory));
        notifications.Should().ContainSingle(eventArgs =>
            eventArgs.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Reset);
    }

    [Fact]
    public void Pane_column_sorting_preserves_numeric_disc_category_and_folder_order()
    {
        var pane = new FolderTreePaneViewModel(
            "Music",
            "MUSIC",
            "Music",
            "NeoclassicalMusic",
            (_, _) => Task.CompletedTask,
            _ => { },
            _ => { },
            (_, _, _) => { });
        pane.SetRows(
        [
            CreateSortRow(507, "B", 2, "second.flac", "known"),
            CreateSortRow(6, "Z", 3, "third.flac", "known"),
            CreateSortRow(507, "A", 1, "first.flac", "missing"),
            CreateSortRow(6, "A", 1, "first.flac", "missing"),
            CreateSortRow(709, "A", 1, "first.flac", "known")
        ]);

        pane.SortRowsByColumn(nameof(FolderTreeRowViewModel.Status));
        pane.SortRowsByColumn(nameof(FolderTreeRowViewModel.Status));

        pane.RowsView.Cast<FolderTreeRowViewModel>()
            .Select(row => (row.DiscIndex, row.FolderCategory, row.PhysicalTrackIndex))
            .Should().Equal(
                (6, "A", 1),
                (6, "Z", 3),
                (507, "A", 1),
                (507, "B", 2),
                (709, "A", 1));
        pane.RowsView.SortDescriptions.Take(2)
            .Select(sort => (sort.PropertyName, sort.Direction))
            .Should().Equal(
                (nameof(FolderTreeRowViewModel.DiscIndex), ListSortDirection.Ascending),
                (nameof(FolderTreeRowViewModel.FolderCategory), ListSortDirection.Ascending));
        var visibleGroups = pane.RowsView.Groups!
            .Cast<System.Windows.Data.CollectionViewGroup>()
            .ToArray();
        visibleGroups.Select(group => group.Name)
            .Should().Equal(
                "6: Disc 6",
                "507: Disc 507",
                "709: Disc 709");
        visibleGroups[0].Items
            .Cast<System.Windows.Data.CollectionViewGroup>()
            .Select(group => group.Name)
            .Should().Equal("A", "Z");
    }

    [Fact]
    public void Pane_search_can_be_cleared_and_disc_id_jump_starts_from_visible_rows()
    {
        var pane = new FolderTreePaneViewModel(
            "Music",
            "MUSIC",
            "Music",
            "NeoclassicalMusic",
            (_, _) => Task.CompletedTask,
            _ => { },
            _ => { },
            (_, _, _) => { });
        pane.SetRows(
        [
            CreateSortRow(507, "A", 1, "first.flac", "known"),
            CreateSortRow(507, "A", 2, "second.flac", "known"),
            CreateSortRow(709, "B", 1, "other.flac", "known")
        ]);

        pane.FindFirstDiscIdMatch("5").Should().BeSameAs(pane.Rows[0]);
        pane.SearchText = "709";
        pane.RowsView.Cast<FolderTreeRowViewModel>().Should().ContainSingle();
        pane.FindFirstDiscIdMatch("5").Should().BeNull();
        pane.ClearSearchCommand.CanExecute(null).Should().BeTrue();

        pane.ClearSearchCommand.Execute(null);

        pane.SearchText.Should().BeEmpty();
        pane.RowsView.Cast<FolderTreeRowViewModel>().Should().HaveCount(3);
        pane.ClearSearchCommand.CanExecute(null).Should().BeFalse();
        pane.FindFirstDiscIdMatch("7")!.DiscIndex.Should().Be(709);
        pane.FindFirstDiscIdMatch("0507").Should().BeNull(
            "Disc ID typed jump uses the same unpadded identifiers shown in group headings");
        pane.FindFirstDiscIdMatch("not-a-number").Should().BeNull();
    }

    [Fact]
    public async Task Unknown_projection_handles_thousands_of_unmatched_files()
    {
        var now = DateTime.UtcNow;
        var fixture = CreateFixture(unmatched: Enumerable.Range(1, 8212).Select(index =>
            new UnmatchedAudioLocation("NeoclassicalCdRip", $@"Discovery {index:D4}\01 - Work.flac", null, false, now)).ToArray());
        var workspace = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        await workspace.SetDataScopeAsync(LibraryDataScope.New);
        await workspace.EnsurePreparedAsync();

        stopwatch.Stop();
        workspace.DockedPanes.Single(pane => pane.IsUnknown).Rows.Should().HaveCount(8212);
        stopwatch.Elapsed.Should().BeLessThan(
            TimeSpan.FromSeconds(5),
            "Folder Tree projection is background work and must not repeat the former 18-second row-by-row cost");
    }

    private static Fixture CreateFixture(
        bool includeMultipleOccurrence = false,
        IAudioFolderTransformationExecutionService? transformationService = null,
        IReadOnlyCollection<UnmatchedAudioLocation>? unmatched = null)
    {
        var roots = new[]
        {
            new AudioStorageRoot("NeoclassicalCdRip", "INCOMING", @"F:\CD-RIP\NEOCLASSICAL", AudioStorageRootRole.Staging, 2),
            new AudioStorageRoot("NeoclassicalMusic", "MUSIC", @"F:\MUSIC\NEOCLASSICAL", AudioStorageRootRole.Curated, 0),
            new AudioStorageRoot("NeoclassicalMusicLessGood", "LESS GOOD", @"F:\MUSIC - LESS GOOD\NEOCLASSICAL", AudioStorageRootRole.Secondary, 1)
        };
        var catalogTracks = new[]
        {
            new AudioCatalogTrack(10, 100, "First disc", 1001, 1, "First track", "Neoclassical", "First Composer"),
            new AudioCatalogTrack(20, 200, "Unknown disc", 1002, 1, "Unknown track", "Neoclassical", "Unknown Composer"),
            new AudioCatalogTrack(30, 300, "Out-of-scope disc", 1003, 1, "Classical track", "Classical")
        };
        var musicDisc = new AudioDiscLocationObservation(
            "NeoclassicalMusic", @"Composer\First #0100", 100, null,
            AudioFolderNamingFormat.TrailingHash, AudioLocationStatus.Known, 10,
            DateTime.UtcNow, DateTime.UtcNow);
        var audioFileLocations = new List<AudioFileLocationObservation>
        {
            new(
                musicDisc,
                "01 - First.flac",
                1,
                AudioLocationStatus.Known,
                DateTime.UtcNow,
                DateTime.UtcNow)
        };
        var discLocations = new List<AudioDiscLocationObservation> { musicDisc };

        if (includeMultipleOccurrence)
        {
            var stagingDisc = new AudioDiscLocationObservation(
                "NeoclassicalCdRip", "0100 First", 100, null,
                AudioFolderNamingFormat.Leading, AudioLocationStatus.Known, 10,
                DateTime.UtcNow, DateTime.UtcNow);
            discLocations.Add(stagingDisc);
            audioFileLocations.Add(new AudioFileLocationObservation(
                stagingDisc, "01 - First.flac", 1, AudioLocationStatus.Known,
                DateTime.UtcNow, DateTime.UtcNow));
        }

        var state = new AudioLocationSnapshotState(
            DateTime.UtcNow,
            roots,
            catalogTracks,
            discLocations,
            audioFileLocations)
        {
            UnmatchedLocations = unmatched ?? []
        };
        var snapshot = new FakeSnapshot(state);
        var scanService = new FakeScanService();
        var repository = new FakeRepository(snapshot);
        var maintenance = new AudioLocationMaintenanceService(
            repository,
            new AudioLocationSnapshotPublisher(snapshot),
            TestAudioLocationOperationAdmission.Instance);
        var service = new AudioLocationPresentationService(
            snapshot,
            scanService,
            maintenance,
            transformationService: transformationService);
        return new Fixture(
            service,
            snapshot,
            scanService,
            repository,
            new FakeUserSettingsStore());
    }

    private static FolderTreeRowViewModel CreateSortRow(
        int discIndex,
        string folderCategory,
        int trackIndex,
        string filePath,
        string status) =>
        new(
            discIndex,
            discIndex,
            trackIndex,
            $"Disc {discIndex}",
            string.Empty,
            "MUSIC",
            folderCategory,
            filePath,
            status,
            null,
            $"{discIndex}: Disc {discIndex}",
            folderCategory);

    private static Task WaitUntilAsync(Func<bool> condition) =>
        TestWait.UntilAsync(condition, timeout: TimeSpan.FromSeconds(2));

    // Groups the controllable snapshot, scan, persistence, and settings interfaces used by each workspace scenario.
    private sealed record Fixture(
        AudioLocationPresentationService Service,
        FakeSnapshot Snapshot,
        FakeScanService ScanService,
        FakeRepository Repository,
        FakeUserSettingsStore Settings);

    // Captures the exact paths sent to the external commands without launching a Windows application.
    private sealed class RecordingExternalActions : IPathRevealService, IExternalAudioPlayerService
    {
        public string? LastPlayed { get; private set; }
        public PathRevealTarget? LastRevealed { get; private set; }

        public Task<PathRevealResult> RevealAsync(PathRevealTarget target, CancellationToken cancellationToken = default)
        {
            LastRevealed = target;
            return Task.FromResult(PathRevealResult.Success("Opened"));
        }

        public Task<AudioPlaybackResult> PlayFileAsync(string filePath, CancellationToken cancellationToken = default)
        {
            LastPlayed = filePath;
            return Task.FromResult(AudioPlaybackResult.Success("Playing"));
        }
    }

    // Publishes chosen audio snapshots and records when the workspace requests a reload.
    private sealed class FakeSnapshot : IAudioLocationSnapshot
    {
        public FakeSnapshot(AudioLocationSnapshotState state)
        {
            Current = state;
        }

        public AudioLocationSnapshotState Current { get; set; }
        public int RefreshCount { get; private set; }
        public event EventHandler<AudioLocationSnapshotPublishedEventArgs>? Published;

        public Task RefreshAsync(CancellationToken cancellationToken = default)
        {
            RefreshCount++;
            Current = Current with { Version = Current.Version + 1 };
            Published?.Invoke(this, new AudioLocationSnapshotPublishedEventArgs(Current));
            return Task.CompletedTask;
        }
    }

    // Captures explicit refresh scope and builds a test result without scanning physical folders.
    private sealed class FakeScanService : IAudioLocationScanService
    {
        public int ScanCount { get; private set; }
        public List<AudioLocationScanRequest> Requests { get; } = [];
        public Func<AudioLocationScanRequest, AudioLocationScanResult>? ResultFactory { get; set; }
        public Func<AudioLocationScanRequest, CancellationToken, Task>? OnScanAsync { get; set; }

        public async Task<AudioLocationScanResult> ScanAsync(
            AudioLocationScanRequest request,
            CancellationToken cancellationToken = default,
            IProgress<AudioLocationScanProgress>? progress = null,
            AudioLocationSnapshotRefreshMode snapshotRefreshMode =
                AudioLocationSnapshotRefreshMode.AfterScan,
            bool waitForAvailability = false)
        {
            ScanCount++;
            Requests.Add(request);
            if (OnScanAsync is not null)
            {
                await OnScanAsync(request, cancellationToken);
            }
            if (ResultFactory is not null)
            {
                return ResultFactory(request);
            }

            var now = DateTime.UtcNow;
            return new AudioLocationScanResult(request.RootKey, now, now, true, [], [], []);
        }
    }

    // Provides retained location observations and records the exact maintenance targets requested by Folder Tree.
    private sealed class FakeRepository : IAudioFileLocationRepository
    {
        private readonly FakeSnapshot snapshot;

        public FakeRepository(FakeSnapshot snapshot)
        {
            this.snapshot = snapshot;
        }

        public int ForgetCalls { get; private set; }
        public IReadOnlyCollection<AudioLocationForgetTarget> LastTargets { get; private set; } = [];

        public Task<AudioLocationSnapshotState> LoadSnapshotAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(snapshot.Current);

        public Task ReconcileScanAsync(
            AudioLocationScanRequest request,
            AudioLocationScanResult result,
            string observedRootPath,
            CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<AudioLocationForgetResult> ForgetLocationsAsync(
            IReadOnlyCollection<AudioLocationForgetTarget> targets,
            CancellationToken cancellationToken = default)
        {
            ForgetCalls++;
            LastTargets = targets.ToArray();
            var folders = targets
                .Where(target => target.RelativeFilePath is null)
                .ToArray();
            var files = targets
                .Where(target => target.RelativeFilePath is not null)
                .ToArray();
            var removedFiles = snapshot.Current.AudioFileLocations.Count(location =>
                folders.Any(target => Matches(location.DiscLocation, target))
                || files.Any(target =>
                    Matches(location.DiscLocation, target)
                    && string.Equals(
                        location.RelativeFilePath,
                        target.RelativeFilePath,
                        StringComparison.OrdinalIgnoreCase)));
            snapshot.Current = snapshot.Current with
            {
                DiscLocations = snapshot.Current.DiscLocations
                    .Where(location => !folders.Any(target => Matches(location, target)))
                    .ToArray(),
                AudioFileLocations = snapshot.Current.AudioFileLocations
                    .Where(location =>
                        !folders.Any(target => Matches(location.DiscLocation, target))
                        && !files.Any(target =>
                            Matches(location.DiscLocation, target)
                            && string.Equals(
                                location.RelativeFilePath,
                                target.RelativeFilePath,
                                StringComparison.OrdinalIgnoreCase)))
                    .ToArray()
            };
            return Task.FromResult(new AudioLocationForgetResult(folders.Length, removedFiles));
        }

        private static bool Matches(
            AudioDiscLocationObservation location,
            AudioLocationForgetTarget target) =>
            string.Equals(location.RootKey, target.RootKey, StringComparison.OrdinalIgnoreCase)
            && string.Equals(
                location.RelativeFolderPath,
                target.RelativeFolderPath,
                StringComparison.OrdinalIgnoreCase)
            && location.ObservedDiscIndex == target.ObservedDiscIndex;
    }

    // Publishes chosen startup scan phases so tab state and command gating can be asserted.
    private sealed class MutableStartupScanService(AudioLocationStartupScanState current)
        : IAudioLocationStartupScanService
    {
        public AudioLocationStartupScanState Current { get; private set; } = current;
        public Task Completion => Task.CompletedTask;
        public event EventHandler? StateChanged;

        public void Start(CancellationToken cancellationToken = default)
        {
        }

        public void Publish(AudioLocationStartupScanState state)
        {
            Current = state;
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    // Bounds dispatcher-style posts to exercise the workspace when a continuation does not retain its UI context.
    private sealed class NonPreservingSynchronizationContext(int maximumPosts)
        : SynchronizationContext
    {
        private int postCount;

        public int PostCount => Volatile.Read(ref postCount);

        public override void Post(SendOrPostCallback callback, object? state)
        {
            var currentPostCount = Interlocked.Increment(ref postCount);
            if (currentPostCount > maximumPosts)
            {
                throw new InvalidOperationException(
                    "The callback recursively reposted itself instead of entering its UI handler.");
            }

            var previousContext = Current;
            SetSynchronizationContext(null);
            try
            {
                callback(state);
            }
            finally
            {
                SetSynchronizationContext(previousContext);
            }
        }
    }

    // Captures the observation reset shown by Folder Tree and returns the fixture's approval choice.
    private sealed class FakeForgetConfirmationPrompt(bool confirm)
        : IAudioLocationForgetConfirmationPrompt
    {
        public List<AudioLocationForgetConfirmationPlan> Plans { get; } = [];

        public Task<bool> ConfirmAsync(AudioLocationForgetConfirmationPlan plan)
        {
            Plans.Add(plan);
            return Task.FromResult(confirm);
        }
    }

    // Captures the selected folders and target format while returning planned entries for preview assertions.
    private sealed class FakeTransformationPlanningService : IAudioFolderTransformationPlanningService
    {
        public IReadOnlyCollection<AudioFolderTransformationSelection> Selections { get; private set; } = [];
        public AudioFolderTransformationTarget? Target { get; private set; }
        public IReadOnlyCollection<AudioFolderTransformationPlanEntry> Entries { get; init; } = [];

        // Records the inputs taken from the pane and supplies the fixture's proposed entries for review.
        public Task<AudioFolderTransformationPlan> CreatePlanAsync(
            AudioLocationSnapshotState state,
            IReadOnlyCollection<AudioFolderTransformationSelection> selections,
            AudioFolderTransformationTarget target,
            CancellationToken cancellationToken = default)
        {
            Selections = selections.ToArray();
            Target = target;
            return Task.FromResult(new AudioFolderTransformationPlan(
                Guid.Parse("22222222-2222-2222-2222-222222222222"),
                DateTime.UtcNow,
                target,
                Entries));
        }
    }

    // Supplies selected execution, pending-journal, and recovery results to the workspace.
    private sealed class FakeTransformationExecutionService : IAudioFolderTransformationExecutionService
    {
        public IReadOnlyCollection<AudioFolderRecoveryIssue> RecoveryIssues { get; init; } = [];
        public int RecoveryCalls { get; private set; }

        public Task<IReadOnlyCollection<AudioFolderRecoveryIssue>> ReadRecoveryIssuesAsync(
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyCollection<AudioFolderRecoveryIssue>>(RecoveryCalls == 0 ? RecoveryIssues : []);

        public int ExecuteCalls { get; private set; }
        public IReadOnlyCollection<string> ReadyEntryIds { get; private set; } = [];

        public Task<AudioFolderTransformationExecutionResult> ExecuteAsync(
            AudioFolderTransformationPlan plan,
            IReadOnlyCollection<string> readyEntryIds,
            CancellationToken cancellationToken = default)
        {
            ExecuteCalls++;
            ReadyEntryIds = readyEntryIds.ToArray();
            var entries = readyEntryIds
                .Select(entryId => new AudioFolderTransformationExecutionEntryResult(
                    entryId,
                    AudioFolderOperationEntryState.Completed,
                    "Completed and verified."))
                .ToArray();
            return Task.FromResult(new AudioFolderTransformationExecutionResult(
                Guid.NewGuid(),
                AudioFolderOperationState.Completed,
                entries,
                "Folder rename completed"));
        }

        public Task<AudioFolderTransformationPlan> CreateReversePlanAsync(
            Guid operationId,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyCollection<AudioFolderTransformationExecutionResult>> RecoverIncompleteAsync(
            CancellationToken cancellationToken = default)
        {
            RecoveryCalls++;
            return Task.FromResult<IReadOnlyCollection<AudioFolderTransformationExecutionResult>>([]);
        }
    }

    // Keeps tab and column choices available for assertions without writing the user's settings.
    private sealed class FakeUserSettingsStore : IUserSettingsStore
    {
        public StoredUiState? State { get; private set; }

        public Dictionary<string, Dictionary<string, DataGridLength>> LoadColumnWidths() => [];
        public void SaveColumnWidths(Dictionary<string, Dictionary<string, DataGridLength>> columnWidths) { }
        public StoredUiState? LoadUiState() => State;
        public void SaveUiState(StoredUiState state) => State = state;
    }
}
