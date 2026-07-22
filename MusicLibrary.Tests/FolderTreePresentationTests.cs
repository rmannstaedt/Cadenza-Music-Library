using FluentAssertions;
using System.ComponentModel;
using System.Windows.Controls;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Application.Options;
using MusicLibrary.Presentation.Services;
using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary.Tests;

public sealed class FolderTreePresentationTests
{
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
        string[] expectedPaneOrder = ["MUSIC", "LESS GOOD", "CD-RIP"];
        AudioGenreStorageCatalog.Scopes.Should().OnlyContain(scope =>
            scope.Roots.OrderBy(root => root.PaneOrder).Select(root => root.DisplayName)
                .SequenceEqual(expectedPaneOrder));
    }

    [Fact]
    public async Task Workspace_filters_roots_catalog_rows_and_unknown_state_by_genre()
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
        await workspace.EnsurePreparedAsync();

        workspace.AllPanes.Select(pane => pane.Header)
            .Should().Equal("MUSIC", "LESS GOOD", "CD-RIP", "Unknown");
        workspace.SelectedPane.Should().BeSameAs(
            workspace.AllPanes.Single(pane => pane.Header == "MUSIC"));
        workspace.AllPanes.Single(pane => pane.Header == "MUSIC").ScopeText
            .Should().Be(@"Root: C:\Music    Category: MODERN");
        workspace.AllPanes.SelectMany(pane => pane.Rows)
            .Should().NotContain(row => row.DiscId == 10 || row.DiscId == 20);
        workspace.AllPanes.Single(pane => pane.Header == "MUSIC").Rows
            .Should().ContainSingle(row => row.DiscId == 40);
        workspace.AllPanes.Single(pane => pane.IsUnknown).Rows
            .Should().ContainSingle(row => row.DiscId == 50);
    }

    [Fact]
    public async Task Workspace_prepares_in_background_without_scanning_and_preserves_pane_on_detach()
    {
        var fixture = CreateFixture();
        var workspace = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);

        workspace.AllPanes.Should().BeEmpty();
        fixture.Snapshot.RefreshCount.Should().Be(0);

        await workspace.EnsurePreparedAsync();

        workspace.AllPanes.Select(pane => pane.Header)
            .Should().Equal("MUSIC", "LESS GOOD", "CD-RIP", "Unknown");
        workspace.SelectedPane.Should().BeSameAs(
            workspace.AllPanes.Single(pane => pane.Header == "MUSIC"));
        workspace.AllPanes.Single(pane => pane.Header == "MUSIC").ScopeText
            .Should().Be(@"Root: F:\MUSIC    Category: NEOCLASSICAL");
        workspace.AllPanes.Single(pane => pane.IsUnknown).ScopeText
            .Should().Be("Category: NEOCLASSICAL    Catalog-only view");
        workspace.AllPanes.Single(pane => pane.Header == "MUSIC").Rows
            .Should().ContainSingle(row => row.DiscId == 10 && row.Status == "known")
            .Which.Should().Match<FolderTreeRowViewModel>(row =>
                row.Category == "100: First disc"
                && row.FolderCategory == @"Composer\First #0100"
                && row.PhysicalTrackIndex == 1
                && row.FilePath == "01 - First.flac");
        workspace.AllPanes.Single(pane => pane.IsUnknown).Rows
            .Should().ContainSingle(row => row.DiscId == 20 && row.Status == string.Empty)
            .Which.Should().Match<FolderTreeRowViewModel>(row =>
                row.Category == "200: Unknown disc"
                && row.FolderCategory == "Composer, Unknown"
                && row.FilePath == "No scanned folder"
                && row.PhysicalTrackIndex == null);
        fixture.Snapshot.RefreshCount.Should().Be(1);
        fixture.ScanService.ScanCount.Should().Be(0);

        var musicPane = workspace.AllPanes.Single(pane => pane.Header == "MUSIC");
        musicPane.SearchText = "First";
        musicPane.VerticalOffset = 73;
        workspace.SelectedPane = musicPane;
        workspace.Detach(musicPane);

        workspace.DockedPanes.Should().NotContain(musicPane);
        musicPane.IsDetached.Should().BeTrue();
        workspace.SelectedPane.Should().NotBeSameAs(musicPane);
        musicPane.SearchText.Should().Be("First");
        musicPane.VerticalOffset.Should().Be(73);
        fixture.ScanService.ScanCount.Should().Be(0);

        workspace.Reattach(musicPane);
        workspace.DockedPanes.Select(pane => pane.Header)
            .Should().Equal("MUSIC", "LESS GOOD", "CD-RIP", "Unknown");
        workspace.SelectedPane.Should().BeSameAs(musicPane);
    }

    [Fact]
    public async Task File_selection_waits_for_matching_visual_completion_and_ignores_superseded_results()
    {
        var fixture = CreateFixture();
        var workspace = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);
        await workspace.EnsurePreparedAsync();
        var pane = workspace.AllPanes.Single(candidate => candidate.Header == "MUSIC");
        var row = pane.Rows.Single();

        var firstRequest = workspace.SelectFileAsync(
            pane.RootKey!,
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
    public async Task Detach_command_requests_the_owning_workspace_pane()
    {
        var fixture = CreateFixture();
        var workspace = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);
        FolderTreePaneViewModel? requestedPane = null;
        workspace.DetachRequested += (_, pane) => requestedPane = pane;
        await workspace.EnsurePreparedAsync();
        var musicPane = workspace.AllPanes.Single(pane => pane.Header == "MUSIC");

        musicPane.DetachCommand.Execute(null);
        await WaitUntilAsync(() => requestedPane is not null);

        requestedPane.Should().BeSameAs(musicPane);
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
        await workspace.EnsurePreparedAsync();

        workspace.SelectedPane.Should().BeSameAs(
            workspace.AllPanes.Single(pane => pane.Header == "MUSIC"));
        fixture.Settings.State!.FolderTreeSelectedTabKeys!["Modern"]
            .Should().Be("ModernMusicLessGood");

        workspace.SelectedPane = workspace.AllPanes.Single(pane => pane.Header == "CD-RIP");
        var reopened = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);
        await reopened.EnsurePreparedAsync();

        reopened.SelectedPane.Should().BeSameAs(
            reopened.AllPanes.Single(pane => pane.Header == "CD-RIP"));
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
        var pane = workspace.AllPanes.Single(candidate => candidate.Header == "MUSIC");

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
    public async Task Unknown_refresh_keeps_root_specific_issues_on_their_root_panes()
    {
        var fixture = CreateFixture();
        fixture.ScanService.ResultFactory = request =>
        {
            var now = DateTime.UtcNow;
            var issues = request.RootKey == "NeoclassicalMusicLessGood"
                ? new[]
                {
                    new AudioLocationScanIssue(
                        "unavailable-root",
                        @"F:\MUSIC - LESS GOOD\NEOCLASSICAL",
                        AudioLocationStatus.UnavailableRoot,
                        "The configured audio storage root is unavailable.")
                }
                : [];
            return new AudioLocationScanResult(
                request.RootKey,
                now,
                now,
                issues.Length == 0,
                [],
                [],
                issues);
        };
        var workspace = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);
        await workspace.EnsurePreparedAsync();
        var unknownPane = workspace.AllPanes.Single(pane => pane.IsUnknown);

        unknownPane.RefreshCurrentTabCommand.Execute(null);
        await WaitUntilAsync(() => !unknownPane.IsRefreshing);

        workspace.AllPanes.Single(pane => pane.Header == "LESS GOOD").Rows
            .Should().ContainSingle(row => row.Category == "Scan issues");
        unknownPane.Rows.Should().NotContain(row => row.Category == "Scan issues");
        unknownPane.StatusText.Should().Be(
            "1 catalog disc remains unknown; 1 issue in root tabs");
    }

    [Fact]
    public async Task Unknown_refresh_scans_only_the_current_genre_roots()
    {
        var fixture = CreateFixture();
        fixture.Snapshot.Current = fixture.Snapshot.Current with
        {
            Roots = CreateConfiguredRoots()
        };
        var workspace = new FolderTreeWorkspaceViewModel(
            fixture.Service,
            fixture.Settings,
            genreFilter: "Baroque");
        await workspace.EnsurePreparedAsync();
        var unknownPane = workspace.AllPanes.Single(pane => pane.IsUnknown);

        unknownPane.RefreshCurrentTabCommand.Execute(null);
        await WaitUntilAsync(() => !unknownPane.IsRefreshing);

        fixture.ScanService.Requests.Select(request => request.RootKey)
            .Should().BeEquivalentTo(
                AudioGenreStorageCatalog.GetByGenreFilter("Baroque").Roots.Select(root => root.Key));
        unknownPane.StatusText.Should().Be("0 catalog discs remain unknown");
        unknownPane.StatusText.Should().NotStartWith("Refresh failed:");
    }

    private static IReadOnlyCollection<AudioStorageRoot> CreateConfiguredRoots() =>
        AudioGenreStorageCatalog.CreateConfiguredRoots(new AudioStorageOptions
        {
            CuratedBasePath = @"C:\Music",
            SecondaryBasePath = @"C:\Music - Less Good",
            StagingBasePath = @"C:\CD-RIP"
        });

    [Fact]
    public async Task Unknown_refresh_reports_remaining_catalog_discs_instead_of_scanned_audio_files()
    {
        var fixture = CreateFixture();
        var now = DateTime.UtcNow;
        var discoveredDisc = new AudioDiscLocationObservation(
            "NeoclassicalCdRip",
            "0200 Unknown disc",
            200,
            null,
            AudioFolderNamingFormat.Leading,
            AudioLocationStatus.Known,
            20,
            now,
            now);
        fixture.Snapshot.Current = fixture.Snapshot.Current with
        {
            DiscLocations = fixture.Snapshot.Current.DiscLocations
                .Append(discoveredDisc)
                .ToArray()
        };
        fixture.ScanService.ResultFactory = request =>
        {
            var scannedDisc = discoveredDisc with { RootKey = request.RootKey };
            var scannedFile = new AudioFileLocationObservation(
                scannedDisc,
                "01 - Scanned.flac",
                1,
                AudioLocationStatus.Known,
                now,
                now);
            return new AudioLocationScanResult(
                request.RootKey,
                now,
                now,
                true,
                [scannedDisc],
                [scannedFile],
                []);
        };
        var workspace = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);
        await workspace.EnsurePreparedAsync();
        var unknownPane = workspace.AllPanes.Single(pane => pane.IsUnknown);

        unknownPane.RefreshCurrentTabCommand.Execute(null);
        await WaitUntilAsync(() => !unknownPane.IsRefreshing);

        unknownPane.Rows.Should().BeEmpty();
        unknownPane.StatusText.Should().Be("0 catalog discs remain unknown");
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

        workspace.AllPanes.Single(pane => pane.Header == "MUSIC").Rows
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
        await workspace.EnsurePreparedAsync();
        var pane = workspace.AllPanes.Single(candidate => candidate.Header == "MUSIC");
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
        await workspace.EnsurePreparedAsync();
        var pane = workspace.AllPanes.Single(candidate => candidate.Header == "MUSIC");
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
        await workspace.EnsurePreparedAsync();
        var unknown = workspace.AllPanes.Single(pane => pane.IsUnknown);
        unknown.SetSelectedRows(unknown.Rows);
        var music = workspace.AllPanes.Single(pane => pane.Header == "MUSIC");
        var row = music.Rows.Single();

        unknown.ConvertToTrailingHashCommand.CanExecute(null).Should().BeFalse();
        music.SetSelectedRows([row with { Status = "stale", LocationStatus = AudioLocationStatus.Stale }]);
        music.ConvertToLeadingCommand.CanExecute(null).Should().BeFalse();
        music.SetSelectedRows([row]);
        music.ConvertToTrailingHashCommand.CanExecute(null).Should().BeFalse();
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
    public async Task Background_projection_scopes_the_real_catalog_scale_without_startup_sized_delay()
    {
        var fixture = CreateFixture();
        fixture.Snapshot.Current = fixture.Snapshot.Current with
        {
            CatalogTracks = Enumerable.Range(1, 8212)
                .Select(index => new AudioCatalogTrack(
                    index,
                    index,
                    $"Disc {index}",
                    index,
                    1,
                    $"Track {index}",
                    index <= 303 ? "Neoclassical" : "Classical"))
                .ToArray(),
            DiscLocations = [],
            AudioFileLocations = []
        };
        var workspace = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        await workspace.EnsurePreparedAsync();

        stopwatch.Stop();
        workspace.AllPanes.Single(pane => pane.IsUnknown).Rows.Should().HaveCount(303);
        stopwatch.Elapsed.Should().BeLessThan(
            TimeSpan.FromSeconds(5),
            "Folder Tree projection is background work and must not repeat the former 18-second row-by-row cost");
    }

    private static Fixture CreateFixture(bool includeMultipleOccurrence = false)
    {
        var roots = new[]
        {
            new AudioStorageRoot("NeoclassicalCdRip", "CD-RIP", @"F:\CD-RIP\NEOCLASSICAL", AudioStorageRootRole.Staging, 2),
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
            audioFileLocations);
        var snapshot = new FakeSnapshot(state);
        var scanService = new FakeScanService();
        var service = new AudioLocationPresentationService(
            snapshot,
            scanService);
        return new Fixture(service, snapshot, scanService, new FakeUserSettingsStore());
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

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        while (!condition())
        {
            await Task.Delay(10, cancellation.Token);
        }
    }

    private sealed record Fixture(
        AudioLocationPresentationService Service,
        FakeSnapshot Snapshot,
        FakeScanService ScanService,
        FakeUserSettingsStore Settings);

    private sealed class FakeSnapshot : IAudioLocationSnapshot
    {
        public FakeSnapshot(AudioLocationSnapshotState state)
        {
            Current = state;
        }

        public AudioLocationSnapshotState Current { get; set; }
        public int RefreshCount { get; private set; }

        public Task RefreshAsync(CancellationToken cancellationToken = default)
        {
            RefreshCount++;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeScanService : IAudioLocationScanService
    {
        public int ScanCount { get; private set; }
        public List<AudioLocationScanRequest> Requests { get; } = [];
        public Func<AudioLocationScanRequest, AudioLocationScanResult>? ResultFactory { get; set; }

        public Task<AudioLocationScanResult> ScanAsync(
            AudioLocationScanRequest request,
            CancellationToken cancellationToken = default,
            IProgress<AudioLocationScanProgress>? progress = null)
        {
            ScanCount++;
            Requests.Add(request);
            if (ResultFactory is not null)
            {
                return Task.FromResult(ResultFactory(request));
            }

            var now = DateTime.UtcNow;
            return Task.FromResult(new AudioLocationScanResult(
                request.RootKey, now, now, true, [], [], []));
        }
    }

    private sealed class FakeRepository : IAudioFileLocationRepository
    {
        private readonly FakeSnapshot snapshot;

        public FakeRepository(FakeSnapshot snapshot)
        {
            this.snapshot = snapshot;
        }

        public Task<AudioLocationSnapshotState> LoadSnapshotAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(snapshot.Current);

        public Task ReconcileScanAsync(
            AudioLocationScanRequest request,
            AudioLocationScanResult result,
            CancellationToken cancellationToken = default) => Task.CompletedTask;

    }

    private sealed class FakeTransformationPlanningService : IAudioFolderTransformationPlanningService
    {
        public IReadOnlyCollection<AudioFolderTransformationSelection> Selections { get; private set; } = [];
        public AudioFolderTransformationTarget? Target { get; private set; }
        public IReadOnlyCollection<AudioFolderTransformationPlanEntry> Entries { get; init; } = [];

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

    private sealed class FakeTransformationExecutionService : IAudioFolderTransformationExecutionService
    {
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
            CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyCollection<AudioFolderTransformationExecutionResult>>([]);
    }

    private sealed class FakeUserSettingsStore : IUserSettingsStore
    {
        public StoredUiState? State { get; private set; }

        public Dictionary<string, Dictionary<string, DataGridLength>> LoadColumnWidths() => [];
        public void SaveColumnWidths(Dictionary<string, Dictionary<string, DataGridLength>> columnWidths) { }
        public StoredUiState? LoadUiState() => State;
        public void SaveUiState(StoredUiState state) => State = state;
    }
}
