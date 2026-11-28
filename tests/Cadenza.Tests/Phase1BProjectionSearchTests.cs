using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Controls;
using System.Windows.Data;
using FluentAssertions;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;
using Cadenza.Presentation.Services;
using Cadenza.Presentation.ViewModels;

namespace Cadenza.Tests;

// Verifies catalog row projection, startup publication, search, and browse scope behavior through the shell.
public sealed class Phase1BProjectionSearchTests
{
    [Fact]
    public async Task Prime_startup_publishes_its_first_rows_from_a_single_filepath_snapshot()
    {
        var primeRow = Row(1, 101, "Prime track", "Composer");
        var newRow = Row(2, 102, "New track", "Composer");
        var rows = new[] { primeRow, newRow };
        var loaded = ScopeSnapshot(rows, [
            ScopeLocation("Music", primeRow.DiscId),
            ScopeLocation("Incoming", newRow.DiscId)
        ]);
        var snapshot = new FixedAudioSnapshot(AudioLocationSnapshotState.Empty, loaded);
        var viewModel = new MainWindowViewModel(
            new FakeQueryService(rows),
            new FakeEditingService(new DiscEditorModel()),
            ScopeSettings(LibraryDataScope.Prime),
            audioLocations: CreateAudioPresentationService(snapshot));

        await viewModel.InitializeAsync();
        await WaitUntilAsync(() => viewModel.FolderTree?.IsPrepared == true
            && viewModel.Browser.LibraryRows.Count == 1);

        viewModel.Browser.LibraryRows.Should().Equal(primeRow);
        viewModel.SelectedDataScope.Should().Be(LibraryDataScope.Prime);
        snapshot.RefreshCount.Should().Be(1);
    }

    [Fact]
    public async Task Repair_alerts_load_in_all_and_survive_view_changes_until_the_snapshot_clears_them()
    {
        var now = DateTime.UtcNow;
        var prime = new AudioStorageRoot("BaroqueMusic", "MUSIC", @"F:\MUSIC\BAROQUE",
            AudioStorageRootRole.Curated, 0);
        var offline = new AudioStorageRoot("ClassicalMusicLessGood", "LESS GOOD", @"D:\Archives\CLASSICAL",
            AudioStorageRootRole.Secondary, 1, LastFailedScanUtc: now);
        var unused = new AudioStorageRoot("source-unused", "LESS GOOD", @"D:\Archives\Empty",
            AudioStorageRootRole.Secondary, 1, LastFailedScanUtc: now);
        var offlineDisc = new AudioDiscLocationObservation(offline.Key, "0037 Saved", 37, null,
            AudioFolderNamingFormat.Leading, AudioLocationStatus.Known, 37, now, now);
        var offlineFile = new AudioFileLocationObservation(offlineDisc, "01 - Saved.flac", 1, AudioLocationStatus.Known, now, now);
        var folder = new AudioGenreMoveFolder(prime.Key, prime.RootPath, "0654 Dawn Chorus");
        var move = new AudioGenreMoveEvidence(42, 654, TrackGenre.Baroque, [folder], DestinationStillBound: true);
        var issue = new CatalogRepairIssue("Baroque requires a composer or performer for this track.", 654, 1,
            "Baroque", prime.Key, folder.RelativeFolderPath, 42, 70, IsGenreMove: true);
        var loaded = new AudioLocationSnapshotState(now, [prime, offline, unused], [], [offlineDisc], [offlineFile])
        {
            GenreMoves = [move],
            RepairIssues = [issue, issue with { TrackIndex = 2, TrackId = 71 }]
        };
        var snapshot = new FixedAudioSnapshot(AudioLocationSnapshotState.Empty, loaded);
        var settings = new FakeUserSettingsStore(new StoredUiState
        {
            SelectedView = new StoredSelectedView("Music: Neoclassical", "index", "Neoclassical")
        });
        var viewModel = new MainWindowViewModel(
            new FakeQueryService([]),
            new FakeEditingService(new DiscEditorModel()),
            settings,
            audioLocations: CreateAudioPresentationService(snapshot));

        viewModel.HasPersistentErrors.Should().BeFalse();
        await viewModel.InitializeAsync();
        await WaitUntilAsync(() => viewModel.HasPersistentErrors && viewModel.FolderTree?.IsPrepared == true);

        var offlineMessage = $"2nd SORT audio folder unavailable at '{offline.RootPath}'.";
        var expected = string.Join(Environment.NewLine, offlineMessage, "File errors in PRIME Baroque.");
        viewModel.PersistentErrors.Should().Be(expected);
        viewModel.SelectedDataScope.Should().Be(LibraryDataScope.All);
        viewModel.Browser.SelectedView.GenreFilter.Should().Be("Neoclassical");
        viewModel.IsCatalogViewActive.Should().BeTrue();
        viewModel.FolderTreeWorkspaces.Single(workspace => workspace.GenreFilter == "Baroque")
            .IsPrepared.Should().BeFalse();
        snapshot.Current.Version.Should().Be(1);

        viewModel.Browser.SelectedView = viewModel.Browser.ViewOptions.Single(view =>
            view.GenreFilter == "Modern" && view.Name == "index");
        await viewModel.SelectDataScopeAsync(LibraryDataScope.SecondSort);
        var searchLoaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        viewModel.Browser.RowsLoaded += (_, _) => searchLoaded.TrySetResult();
        viewModel.Browser.SearchText = "unrelated search";
        await WaitUntilAsync(() => searchLoaded.Task.IsCompleted);
        viewModel.PersistentErrors.Should().Be(expected);

        snapshot.Publish(loaded with { RepairIssues = [], GenreMoves = [] });
        await WaitUntilAsync(() => viewModel.PersistentErrors == offlineMessage);
        viewModel.HasPersistentErrors.Should().BeTrue();

        snapshot.Publish(loaded with { AudioFileLocations = [], RepairIssues = [], GenreMoves = [] });
        await WaitUntilAsync(() => !viewModel.HasPersistentErrors);
        viewModel.PersistentErrors.Should().BeNull();
    }

    [Fact]
    public async Task Repair_alerts_name_current_tiers_and_route_unlocated_issues_to_all()
    {
        var now = DateTime.UtcNow;
        var rebound = new AudioStorageRoot("BaroqueMusic", "MUSIC", @"E:\New\BAROQUE",
            AudioStorageRootRole.Curated, 0);
        var staging = new AudioStorageRoot("BaroqueCdRip", "INCOMING", @"D:\Staging\BAROQUE",
            AudioStorageRootRole.Staging, 2);
        var compilation = new AudioStorageRoot("ClassicCompilationsMusicLessGood", "LESS GOOD",
            @"D:\Archives\CLASSICAL COMPILATIONS", AudioStorageRootRole.Secondary, 1);
        var folders = new[]
        {
            new AudioGenreMoveFolder(rebound.Key, @"F:\MUSIC\BAROQUE", "0654a Dawn Chorus"),
            new AudioGenreMoveFolder(staging.Key, staging.RootPath, "0654b Dawn Chorus")
        };
        var move = new AudioGenreMoveEvidence(42, 654, TrackGenre.Baroque, folders, DestinationStillBound: false);
        var pendingMove = new CatalogRepairIssue("Verify the move to Baroque.", 654, Genre: "Baroque",
            RootKey: rebound.Key, DiscId: 42, IsGenreMove: true);
        var track = new AudioCatalogTrack(43, 655, "Compilation", 80, 1, "Work", "Classical Compilations");
        var location = new AudioDiscLocationObservation(compilation.Key, "0655 Compilation", 655, null,
            AudioFolderNamingFormat.Leading, AudioLocationStatus.Known, track.DiscId, now, now);
        var loaded = new AudioLocationSnapshotState(now, [rebound, staging, compilation], [track], [location], [])
        {
            GenreMoves = [move],
            RepairIssues =
            [
                pendingMove,
                new CatalogRepairIssue("Unsafe restored path.", RootKey: "NeoclassicalCdRip"),
                new CatalogRepairIssue("Unrecognized genre.", Genre: "Old vocal label"),
                new CatalogRepairIssue("Missing credits.", Genre: "classicalcompilations", DiscId: 43, TrackId: 80),
                new CatalogRepairIssue("Missing media.", DiscId: 43)
            ]
        };
        var snapshot = new FixedAudioSnapshot(loaded);
        var viewModel = new MainWindowViewModel(
            new FakeQueryService([]),
            new FakeEditingService(new DiscEditorModel()),
            ScopeSettings(LibraryDataScope.Prime),
            audioLocations: CreateAudioPresentationService(snapshot));

        viewModel.PersistentErrors!.Split(Environment.NewLine).Should().BeEquivalentTo(new[]
        {
            "File errors in ALL Music.",
            "File errors in ALL Neoclassical.",
            "File errors in 2nd SORT Classical Compilations.",
            "File errors in NEW Baroque."
        });

        snapshot.Publish(loaded with { Roots = [rebound, compilation] });
        await WaitUntilAsync(() => viewModel.PersistentErrors!.Contains("File errors in ALL Baroque."));
        viewModel.PersistentErrors.Should().NotContain("File errors in NEW Baroque.")
            .And.NotContain("File errors in PRIME Baroque.");
    }

    [Fact]
    public async Task Disabled_remembered_tier_falls_back_to_all_and_cannot_be_selected()
    {
        var viewModel = new MainWindowViewModel(
            new FakeQueryService([]),
            new FakeEditingService(new DiscEditorModel()),
            ScopeSettings(LibraryDataScope.SecondSort),
            availableDataScopes: [LibraryDataScope.All, LibraryDataScope.Prime]);

        viewModel.SelectedDataScope.Should().Be(LibraryDataScope.All);
        viewModel.IsAllDataScopeSelected.Should().BeTrue();
        viewModel.IsPrimeDataScopeAvailable.Should().BeTrue();
        viewModel.IsNewDataScopeAvailable.Should().BeFalse();
        viewModel.IsSecondSortDataScopeAvailable.Should().BeFalse();
        viewModel.SelectSecondSortDataScopeCommand.CanExecute(null).Should().BeFalse();

        await viewModel.SelectDataScopeAsync(LibraryDataScope.SecondSort);

        viewModel.SelectedDataScope.Should().Be(LibraryDataScope.All);
    }

    [Fact]
    public async Task Catalog_disc_actions_use_the_same_best_matching_physical_file()
    {
        var row = Row(1, 8, "Brandenburg Concerto no. 2 in F major", "Bach", "BWV 1047");
        var root = new AudioStorageRoot(
            "BaroqueMusic",
            "MUSIC",
            @"F:\MUSIC\BAROQUE",
            AudioStorageRootRole.Curated,
            0);
        var location = new AudioDiscLocationObservation(
            root.Key,
            "Bach\\Bach Concertos #0008",
            8,
            null,
            AudioFolderNamingFormat.TrailingHash,
            AudioLocationStatus.Known,
            row.DiscId,
            DateTime.UtcNow,
            DateTime.UtcNow);
        var snapshot = new FixedAudioSnapshot(new AudioLocationSnapshotState(
            DateTime.UtcNow,
            [root],
            [
                new AudioCatalogTrack(
                    row.DiscId,
                    row.DiscIndex,
                    row.DiscTitle,
                    row.TrackId!.Value,
                    1,
                    row.Title,
                    row.Genre,
                    "Bach, J. S.",
                    Opus: row.Opus)
            ],
            [location],
            [
                new AudioFileLocationObservation(
                    location,
                    "05 - Brandenburg Concerto no. 2 in F major - I Allegro.flac",
                    5,
                    AudioLocationStatus.Known,
                    DateTime.UtcNow,
                    DateTime.UtcNow),
                new AudioFileLocationObservation(
                    location,
                    "01 - Brandenburg Concerto no. 1 in F major - I Allegro.flac",
                    1,
                    AudioLocationStatus.Known,
                    DateTime.UtcNow,
                    DateTime.UtcNow)
            ]));
        var player = new RecordingAudioPlayer();
        var reveal = new RecordingPathRevealService();
        var viewModel = new MainWindowViewModel(
            new FakeQueryService([row]),
            new FakeEditingService(new DiscEditorModel()),
            new FakeUserSettingsStore(),
            audioLocations: CreateAudioPresentationService(snapshot),
            pathRevealService: reveal,
            externalAudioPlayerService: player);
        await viewModel.InitializeAsync();
        viewModel.SelectRows([row]);

        viewModel.PlayDiscCommand.CanExecute(null).Should().BeTrue();
        viewModel.OpenDiscFolderCommand.CanExecute(null).Should().BeTrue();
        viewModel.ListDiscFilesCommand.CanExecute(null).Should().BeTrue();

        viewModel.CatalogRowDoubleClickCommand.Execute(null);
        TestWait.Until(() => player.Files.Count == 1, timeout: TimeSpan.FromSeconds(1));
        player.Files.Single().Should().Be(
            @"F:\MUSIC\BAROQUE\Bach\Bach Concertos #0008\05 - Brandenburg Concerto no. 2 in F major - I Allegro.flac");
        viewModel.StatusMessage.Should().Be("Handed the physical file to Windows");

        viewModel.OpenDiscFolderCommand.Execute(null);
        TestWait.Until(() => reveal.Targets.Count == 1, timeout: TimeSpan.FromSeconds(1));
        reveal.Targets.Single().Should().Be(new PathRevealTarget(
            @"F:\MUSIC\BAROQUE\Bach\Bach Concertos #0008",
            PathRevealTargetKind.Folder));

        viewModel.ListDiscFilesCommand.Execute(null);
        await WaitUntilAsync(() =>
            viewModel.Browser.IsFolderTreeView
            && viewModel.FolderTree?.SelectedPane?.RootKeys.Contains(root.Key) == true
            && viewModel.FolderTree.SelectedPane.TryGetPendingSelection(out _, out _));
        viewModel.FolderTree!.SelectedPane!.RootKeys.Should().Contain(root.Key);
        viewModel.FolderTree.SelectedPane.TryGetPendingSelection(out var selectedFile, out _).Should().BeTrue();
        selectedFile!.FilePath.Should().Be(
            "05 - Brandenburg Concerto no. 2 in F major - I Allegro.flac");
        selectedFile.Location!.DiscLocation.RootKey.Should().Be(root.Key);
    }

    [Fact]
    public void List_files_from_a_source_without_a_genre_opens_the_combined_folder_tree() =>
        WpfTestThread.RunWithDispatcher(async () =>
        {
            var row = Row(810, 810, "Concertos", "Bach");
            var root = new AudioStorageRoot("prime-inbox", "PRIME", @"D:\Prime\Intake", AudioStorageRootRole.Curated, 0);
            var now = DateTime.UtcNow;
            var location = new AudioDiscLocationObservation(root.Key, "Concertos #0810", 810, null,
                AudioFolderNamingFormat.TrailingHash, AudioLocationStatus.Known, row.DiscId, now, now);
            var file = new AudioFileLocationObservation(location, "01 - Concertos.flac", 1, AudioLocationStatus.Known, now, now);
            var snapshot = new FixedAudioSnapshot(new AudioLocationSnapshotState(now, [root],
                [new AudioCatalogTrack(row.DiscId, row.DiscIndex, row.DiscTitle, row.TrackId!.Value, 1, row.Title, row.Genre, "Bach")],
                [location], [file]));
            var settings = new FakeUserSettingsStore(new StoredUiState { SelectedDataScope = nameof(LibraryDataScope.Prime) });
            var viewModel = new MainWindowViewModel(new FakeQueryService([row]), new FakeEditingService(new DiscEditorModel()),
                settings, audioLocations: CreateAudioPresentationService(snapshot),
                storage: new AudioSourceStartupState([new(root, true)]));
            await viewModel.InitializeAsync();
            viewModel.SelectRows([row]);

            viewModel.Browser.NavigationItems.Should().ContainSingle().Which.DisplayName.Should().Be("Music");
            viewModel.ListDiscFilesCommand.CanExecute(null).Should().BeTrue();
            viewModel.ListDiscFilesCommand.Execute(null);
            await WaitUntilAsync(() => viewModel.IsFolderTreeActive
                && viewModel.FolderTree!.SelectedPane?.TryGetPendingSelection(out _, out _) == true);

            viewModel.Browser.SelectedView.CategoryName.Should().Be("Music");
            var pane = viewModel.FolderTree!.SelectedPane!;
            pane.TryGetPendingSelection(out var selectedFile, out var requestId).Should().BeTrue();
            selectedFile!.Location!.DiscLocation.RootKey.Should().Be(root.Key);
            selectedFile.FilePath.Should().Be(file.RelativeFilePath);
            pane.CompletePendingSelection(requestId, success: true);
            await WaitUntilAsync(() => viewModel.StatusMessage == "Showing files for Disc ID 0810");
        });

    [Fact]
    public async Task Genre_management_updates_the_selected_tier_from_committed_roots_without_a_filepath_snapshot()
    {
        var catalog = GenreCatalogSnapshot.Default;
        var primeOther = new AudioStorageRoot("early", "PRIME", @"D:\Baroque", AudioStorageRootRole.Curated, 0)
            { GenreKey = TrackGenre.Baroque };
        var primeMetal = new AudioStorageRoot("prime-metal", "PRIME", @"D:\Metal", AudioStorageRootRole.Curated, 0)
            { GenreKey = TrackGenre.HeavyMetal };
        var secondaryMetal = new AudioStorageRoot("dump-metal", "DUMP", @"E:\Metal", AudioStorageRootRole.Secondary, 1)
            { GenreKey = TrackGenre.HeavyMetal };
        var storage = new AudioSourceStartupState([new(primeOther, true), new(primeMetal, true), new(secondaryMetal, true)]);
        var state = new StoredUiState
        {
            SelectedDataScope = nameof(LibraryDataScope.Prime),
            SelectedView = new StoredSelectedView("Music: Heavy Metal", "folder tree", "HeavyMetal")
        };
        var settings = new FakeUserSettingsStore(state);
        var result = new GenreManagementResult(catalog, [primeOther, secondaryMetal]);
        var shell = new MainWindowViewModel(new FakeQueryService([]), settings,
            new MainWindowWorkspaceFactory(new FolderTreeWorkspaceFactory(settings),
                new DiscEditorWorkspaceFactory(new FakeEditingService(new DiscEditorModel()))),
            availableDataScopes: AudioGenreStorageCatalog.GetEnabledDataScopes(storage.EffectiveRoots), storage: storage,
            catalog: catalog, genreManagement: new SavedGenreManagementActions(() => result));

        shell.SelectedDataScope.Should().Be(LibraryDataScope.Prime);
        shell.Browser.SelectedView.GenreFilter.Should().Be("HeavyMetal");
        shell.ManageGenresCommand.Execute(null);
        await WaitUntilAsync(() => !shell.IsBusy && shell.StatusMessage == "Genre changes saved");

        shell.SelectedDataScope.Should().Be(LibraryDataScope.Prime);
        shell.Browser.NavigationItems.Should().NotContain(item => item.DisplayName == "Heavy Metal");
        shell.Browser.SelectedView.Should().Match<LibraryViewOption>(view => view.CategoryName == "Music" && view.Name == "folder tree");
        shell.Browser.SelectedNavigationItem!.ViewOption.Should().Be(shell.Browser.SelectedView);
        state.SelectedView!.CategoryName.Should().Be("Music");

        await shell.SelectDataScopeAsync(LibraryDataScope.SecondSort);
        shell.Browser.NavigationItems.Should().Contain(item => item.DisplayName == "Heavy Metal");
        await shell.SelectDataScopeAsync(LibraryDataScope.Prime);
        result = new GenreManagementResult(catalog, [secondaryMetal]);
        shell.ManageGenresCommand.Execute(null);
        await WaitUntilAsync(() => !shell.IsBusy && shell.SelectedDataScope == LibraryDataScope.All);

        shell.IsPrimeDataScopeAvailable.Should().BeFalse();
        shell.Browser.NavigationItems.Should().Contain(item => item.DisplayName == "Heavy Metal");
    }

    [Fact]
    public async Task Scattered_disc_track_matched_only_in_prime_is_not_listed_in_new()
    {
        var row = Row(1560, 1560, "String Quartet in A major", "Haydn", "9.6");
        var music = new AudioStorageRoot(
            "ClassicalMusic",
            "MUSIC",
            @"F:\MUSIC\CLASSICAL",
            AudioStorageRootRole.Curated,
            0);
        var staging = new AudioStorageRoot(
            "ClassicalCdRip",
            "INCOMING",
            @"F:\CD-RIP\CLASSICAL",
            AudioStorageRootRole.Staging,
            2);
        var musicLocation = ScopeLocation(music.Key, row.DiscId) with
        {
            RelativeFolderPath = @"Haydn\1560 Haydn - Complete String Quartets"
        };
        var stagingLocation = ScopeLocation(staging.Key, row.DiscId) with
        {
            RelativeFolderPath = @"Haydn\1560 Haydn - Complete String Quartets"
        };
        var snapshot = new FixedAudioSnapshot(new AudioLocationSnapshotState(
            DateTime.UtcNow,
            [music, staging],
            [
                new AudioCatalogTrack(
                    row.DiscId,
                    row.DiscIndex,
                    row.DiscTitle,
                    row.TrackId!.Value,
                    1,
                    row.Title,
                    "Classical",
                    "Haydn, Joseph",
                    Opus: row.Opus)
            ],
            [musicLocation, stagingLocation],
            [
                new AudioFileLocationObservation(
                    musicLocation,
                    "01 - Haydn - String Quartet op.9,6 in A major Hob.III-24 - I.flac",
                    1,
                    AudioLocationStatus.Known,
                    DateTime.UtcNow,
                    DateTime.UtcNow),
                new AudioFileLocationObservation(
                    stagingLocation,
                    "01 - String Quartet op.9,5 in F minor Hob.III-35 - IV.flac",
                    1,
                    AudioLocationStatus.Known,
                    DateTime.UtcNow,
                    DateTime.UtcNow)
            ]));
        var viewModel = new MainWindowViewModel(
            new FakeQueryService([row]),
            new FakeEditingService(new DiscEditorModel()),
            ScopeSettings(LibraryDataScope.New),
            audioLocations: CreateAudioPresentationService(snapshot));
        await viewModel.InitializeAsync();

        viewModel.Browser.LibraryRows.Should().BeEmpty();

        await viewModel.Browser.SetDataScopeAsync(LibraryDataScope.Prime);
        viewModel.Browser.LibraryRows.Should().ContainSingle().Which.TrackId.Should().Be(row.TrackId);

        await viewModel.Browser.SetDataScopeAsync(LibraryDataScope.All);
        viewModel.Browser.LibraryRows.Should().ContainSingle().Which.TrackId.Should().Be(row.TrackId);
    }

    [Fact]
    public async Task Single_tier_fallback_and_scattered_tier_match_keep_the_normal_selection_status()
    {
        var row = Row(42, 42, "Piano Concerto no. 1 in C major", "Beethoven", "15");
        var music = new AudioStorageRoot(
            "ClassicalMusic",
            "MUSIC",
            @"F:\MUSIC\CLASSICAL",
            AudioStorageRootRole.Curated,
            0);
        var staging = new AudioStorageRoot(
            "ClassicalCdRip",
            "INCOMING",
            @"F:\CD-RIP\CLASSICAL",
            AudioStorageRootRole.Staging,
            2);
        var stagingLocation = ScopeLocation(staging.Key, row.DiscId);
        var catalogTrack = new AudioCatalogTrack(
            row.DiscId,
            row.DiscIndex,
            row.DiscTitle,
            row.TrackId!.Value,
            1,
            row.Title,
            "Classical",
            "Beethoven, Ludwig van",
            Opus: row.Opus);
        var singleTierSnapshot = new FixedAudioSnapshot(new AudioLocationSnapshotState(
            DateTime.UtcNow,
            [staging],
            [catalogTrack],
            [stagingLocation],
            [
                new AudioFileLocationObservation(
                    stagingLocation,
                    "01 - Unrelated overture.flac",
                    1,
                    AudioLocationStatus.Known,
                    DateTime.UtcNow,
                    DateTime.UtcNow)
            ]));
        var singleTier = new MainWindowViewModel(
            new FakeQueryService([row]),
            new FakeEditingService(new DiscEditorModel()),
            ScopeSettings(LibraryDataScope.New),
            audioLocations: CreateAudioPresentationService(singleTierSnapshot),
            externalAudioPlayerService: new RecordingAudioPlayer());
        await singleTier.InitializeAsync();
        TestWait.Until(
            () => singleTier.Browser.LibraryRows.Count == 1,
            timeout: TimeSpan.FromSeconds(1));
        var singleTierRow = singleTier.Browser.LibraryRows.Single();
        singleTier.Browser.SelectedRow = Row(-1, -1, "Selection trigger", "Test");
        singleTier.Browser.SelectedRow = singleTierRow;
        TestWait.Until(
            () => singleTier.StatusMessage != "1 rows loaded",
            timeout: TimeSpan.FromSeconds(1));

        singleTier.StatusMessage.Should().Be($"Selected {row.DiscTitle}");

        var musicLocation = ScopeLocation(music.Key, row.DiscId);
        var scatteredMatchedSnapshot = new FixedAudioSnapshot(new AudioLocationSnapshotState(
            DateTime.UtcNow,
            [music, staging],
            [catalogTrack],
            [musicLocation, stagingLocation],
            [
                new AudioFileLocationObservation(
                    musicLocation,
                    "01 - Unrelated overture.flac",
                    1,
                    AudioLocationStatus.Known,
                    DateTime.UtcNow,
                    DateTime.UtcNow),
                new AudioFileLocationObservation(
                    stagingLocation,
                    "05 - Beethoven - Piano Concerto no. 1 in C major op.15 - I.flac",
                    5,
                    AudioLocationStatus.Known,
                    DateTime.UtcNow,
                    DateTime.UtcNow)
            ]));
        var scatteredMatched = new MainWindowViewModel(
            new FakeQueryService([row]),
            new FakeEditingService(new DiscEditorModel()),
            ScopeSettings(LibraryDataScope.New),
            audioLocations: CreateAudioPresentationService(scatteredMatchedSnapshot),
            externalAudioPlayerService: new RecordingAudioPlayer());
        await scatteredMatched.InitializeAsync();
        TestWait.Until(
            () => scatteredMatched.Browser.LibraryRows.Count == 1,
            timeout: TimeSpan.FromSeconds(1));
        var matchedRow = scatteredMatched.Browser.LibraryRows.Single();
        scatteredMatched.Browser.SelectedRow = Row(-1, -1, "Selection trigger", "Test");
        scatteredMatched.Browser.SelectedRow = matchedRow;
        TestWait.Until(
            () => scatteredMatched.StatusMessage != "1 rows loaded",
            timeout: TimeSpan.FromSeconds(1));

        scatteredMatched.StatusMessage.Should().Be($"Selected {row.DiscTitle}");
    }

    [Fact]
    public async Task Scattered_disc_without_a_playable_file_in_the_selected_tier_still_warns_on_selection()
    {
        var row = Row(8, 8, "Brandenburg Concerto no. 2 in F major", "Bach", "BWV 1047");
        var music = new AudioStorageRoot(
            "BaroqueMusic",
            "MUSIC",
            @"F:\MUSIC\BAROQUE",
            AudioStorageRootRole.Curated,
            0);
        var staging = new AudioStorageRoot(
            "BaroqueCdRip",
            "INCOMING",
            @"F:\CD-RIP\BAROQUE",
            AudioStorageRootRole.Staging,
            2);
        var musicLocation = ScopeLocation(music.Key, row.DiscId);
        var stagingLocation = ScopeLocation(staging.Key, row.DiscId);
        var snapshot = new FixedAudioSnapshot(new AudioLocationSnapshotState(
            DateTime.UtcNow,
            [music, staging],
            [
                new AudioCatalogTrack(
                    row.DiscId,
                    row.DiscIndex,
                    row.DiscTitle,
                    row.TrackId!.Value,
                    1,
                    row.Title,
                    "Baroque",
                    "Bach, J. S.",
                    Opus: row.Opus)
            ],
            [musicLocation, stagingLocation],
            [
                new AudioFileLocationObservation(
                    musicLocation,
                    "05 - Unrelated physical track.flac",
                    5,
                    AudioLocationStatus.Known,
                    DateTime.UtcNow,
                    DateTime.UtcNow)
            ]));
        var viewModel = new MainWindowViewModel(
            new FakeQueryService([row]),
            new FakeEditingService(new DiscEditorModel()),
            ScopeSettings(LibraryDataScope.New),
            audioLocations: CreateAudioPresentationService(snapshot),
            externalAudioPlayerService: new RecordingAudioPlayer());
        await viewModel.InitializeAsync();
        TestWait.Until(
            () => viewModel.Browser.LibraryRows.Count == 1,
            timeout: TimeSpan.FromSeconds(1));
        var selectedRow = viewModel.Browser.LibraryRows.Single();
        viewModel.Browser.SelectedRow = Row(-1, -1, "Selection trigger", "Test");
        viewModel.Browser.SelectedRow = selectedRow;
        TestWait.Until(
            () => viewModel.StatusMessage != "1 rows loaded",
            timeout: TimeSpan.FromSeconds(1));

        viewModel.StatusMessage.Should().Be(
            "This disc spans several tiers; no confident file match for this entry was found in NEW");
        viewModel.SelectRows([selectedRow]);
        viewModel.PlayDiscCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task Catalog_disc_actions_remain_disabled_without_one_eligible_catalog_disc()
    {
        var row = Row(1, 8, "Concerto", "Bach");
        var viewModel = new MainWindowViewModel(
            new FakeQueryService([row]),
            new FakeEditingService(new DiscEditorModel()),
            new FakeUserSettingsStore(),
            audioLocations: CreateAudioPresentationService(new FixedAudioSnapshot(
                AudioLocationSnapshotState.Empty)),
            pathRevealService: new RecordingPathRevealService(),
            externalAudioPlayerService: new RecordingAudioPlayer());
        await viewModel.InitializeAsync();

        viewModel.SelectRows([row]);
        viewModel.PlayDiscCommand.CanExecute(null).Should().BeFalse();
        viewModel.ListDiscFilesCommand.CanExecute(null).Should().BeFalse();
        viewModel.OpenDiscFolderCommand.CanExecute(null).Should().BeFalse();

        viewModel.SelectRows([row, Row(2, 9, "Other", "Bach")]);
        viewModel.PlayDiscCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public async Task Ordinary_startup_loads_catalog_before_background_folder_tree_data()
    {
        var queryService = new FakeQueryService([Row(1, 1, "Track", "Composer")]);
        var snapshot = new StartupAudioSnapshot(() => queryService.StreamRowsCallCount > 0);
        var viewModel = new MainWindowViewModel(
            queryService,
            new FakeEditingService(new DiscEditorModel()),
            new FakeUserSettingsStore(),
            audioLocations: CreateAudioPresentationService(snapshot));

        await viewModel.InitializeAsync();
        await WaitUntilAsync(() => snapshot.RefreshCount == 1);

        snapshot.PriorityConditionWasTrue.Should().BeTrue();
        viewModel.Browser.LibraryRows.Should().ContainSingle();
        await WaitUntilAsync(() => viewModel.FolderTree!.IsPrepared);
        viewModel.FolderTree!.IsPrepared.Should().BeTrue();
    }

    [Fact]
    public async Task Folder_tree_startup_remains_navigable_while_filepath_snapshot_load_is_blocked()
    {
        var queryService = new FakeQueryService([Row(1, 1, "Track", "Composer")]);
        var snapshot = new BlockingAudioSnapshot();
        var settings = new FakeUserSettingsStore(new StoredUiState
        {
            SelectedView = new StoredSelectedView("Music: Neoclassical", "folder tree", "Neoclassical")
        });
        var viewModel = new MainWindowViewModel(
            queryService,
            new FakeEditingService(new DiscEditorModel()),
            settings,
            audioLocations: CreateAudioPresentationService(snapshot));

        await viewModel.InitializeAsync().WaitAsync(
            TimeSpan.FromSeconds(1),
            TestContext.Current.CancellationToken);
        await snapshot.Started.WaitAsync(
            TimeSpan.FromSeconds(1),
            TestContext.Current.CancellationToken);

        var preparingWorkspace = viewModel.FolderTree;
        preparingWorkspace.Should().NotBeNull();
        preparingWorkspace!.IsPreparing.Should().BeTrue();
        preparingWorkspace.IsActive.Should().BeTrue();
        preparingWorkspace.PreparationStatus.Should().Contain("in the background");

        viewModel.Browser.SelectedView = viewModel.Browser.ViewOptions.Single(option =>
            option.CategoryName == "Music: Neoclassical"
            && option.Name == "index");
        await WaitUntilAsync(() => viewModel.Browser.LibraryRows.Count == 1);

        viewModel.IsCatalogViewActive.Should().BeTrue();
        viewModel.Browser.IsFolderTreeView.Should().BeFalse();
        preparingWorkspace.IsActive.Should().BeFalse();
        await WaitUntilAsync(() => queryService.PreloadCatalogCallCount == 1);

        snapshot.Release();
        await WaitUntilAsync(() => preparingWorkspace.IsPrepared);

        preparingWorkspace.IsPrepared.Should().BeTrue();
        preparingWorkspace.AllPanes.SelectMany(pane => pane.Rows).Should().BeEmpty(
            "an inactive Folder Tree must not publish cached rows into WPF-bound collections");
        viewModel.IsCatalogViewActive.Should().BeTrue();
        viewModel.Browser.SelectedView.Name.Should().Be("index");
    }

    [Fact]
    public async Task Projection_includes_only_rows_matching_view_and_filters()
    {
        var service = new CadenzaQueryService(new FakeDiscReader(CreateCatalog()));

        var baroqueRows = await service.SearchRowsAsync(
            null,
            LibraryViewMode.AllDiscs,
            "index",
            "Baroque",
            TestContext.Current.CancellationToken);
        var modernRows = await service.SearchRowsAsync(
            null,
            LibraryViewMode.AllDiscs,
            "index",
            "Modern",
            TestContext.Current.CancellationToken);

        baroqueRows.Should().ContainSingle()
            .Which.Should().Match<LibraryViewRow>(row =>
                row.DiscIndex == 100
                && row.Title == "Brandenburg Concerto"
                && row.Genre == "Baroque");
        modernRows.Should().ContainSingle()
            .Which.Should().Match<LibraryViewRow>(row =>
                row.DiscIndex == 200
                && row.Title == "Blue Album"
                && row.PerformedBy == "The Example Band"
                && row.Genre == "Modern");
    }

    [Theory]
    [InlineData("Christmas")]
    [InlineData("Modern Compilations")]
    [InlineData("Ethnic")]
    [InlineData("Folk")]
    [InlineData("Heavy Metal")]
    [InlineData("Jazz & Neo")]
    [InlineData("Modern")]
    [InlineData("Musical & Plays")]
    [InlineData("New Age")]
    [InlineData("Russian")]
    [InlineData("Singer-Songwriter")]
    [InlineData("Sounds & Other")]
    [InlineData("Techno")]
    public async Task Modern_category_projection_uses_composer_when_performed_by_is_blank(
        string genreFilter)
    {
        var genre = EnumDisplay.ToTrackGenre(genreFilter);
        var disc = new Disc
        {
            Id = 901,
            DiscIndex = 1901,
            Title = "Modern Album"
        };
        var track = new Track
        {
            Id = 902,
            DiscId = disc.Id,
            Genre = genre,
            Composer = "Fallback Artist",
            Title = "Modern Track",
            PerformedBy = "  "
        };
        disc.Tracks.Add(track);
        var service = new CadenzaQueryService(new FakeDiscReader([disc]));

        var indexRows = await service.SearchRowsAsync(
            null,
            LibraryViewMode.AllDiscs,
            "index",
            genreFilter,
            TestContext.Current.CancellationToken);
        var performerRows = await service.SearchRowsAsync(
            null,
            LibraryViewMode.ByPerformer,
            "performed by",
            genreFilter,
            TestContext.Current.CancellationToken);

        indexRows.Should().ContainSingle()
            .Which.PerformedBy.Should().Be("Fallback Artist");
        performerRows.Should().ContainSingle()
            .Which.Category.Should().Be("Fallback Artist");
        track.PerformedBy.Should().Be("  ", "the fallback is projection-only");
    }

    [Fact]
    public async Task Modern_performer_projection_prefers_explicit_value_and_preserves_unknown_sentinels()
    {
        var explicitDisc = ModernDisc(910, 1910, "Explicit Album", "Composer Name", "Explicit Artist");
        var variousDisc = ModernDisc(920, 1920, "Various Album", "Fallback Various Composer", "Various");
        var traditionalDisc = ModernDisc(
            930,
            1930,
            "Traditional Album",
            "Fallback Traditional Composer",
            "Traditional");
        var emptyDisc = ModernDisc(940, 1940, "Empty Album", null, null);
        var service = new CadenzaQueryService(new FakeDiscReader(
            [explicitDisc, variousDisc, traditionalDisc, emptyDisc]));

        var indexRows = await service.SearchRowsAsync(
            null,
            LibraryViewMode.AllDiscs,
            "index",
            "HeavyMetal",
            TestContext.Current.CancellationToken);
        var performerRows = await service.SearchRowsAsync(
            null,
            LibraryViewMode.ByPerformer,
            "performed by",
            "HeavyMetal",
            TestContext.Current.CancellationToken);

        indexRows.Single(row => row.DiscIndex == 1910).PerformedBy.Should().Be("Explicit Artist");
        indexRows.Single(row => row.DiscIndex == 1920).PerformedBy.Should().Be("Various");
        indexRows.Single(row => row.DiscIndex == 1930).PerformedBy.Should().Be("Traditional");
        indexRows.Single(row => row.DiscIndex == 1940).PerformedBy.Should().BeNullOrWhiteSpace();
        performerRows.Should().ContainSingle()
            .Which.Category.Should().Be("Explicit Artist");
    }

    [Fact]
    public async Task Classical_and_general_music_projections_do_not_apply_modern_performer_fallback()
    {
        var disc = new Disc
        {
            Id = 960,
            DiscIndex = 1960,
            Title = "Classical Album"
        };
        disc.Tracks.Add(new Track
        {
            Id = 961,
            DiscId = disc.Id,
            Genre = TrackGenre.Baroque,
            Composer = "Classical Composer",
            Title = "Classical Track"
        });
        var service = new CadenzaQueryService(new FakeDiscReader([disc]));

        var classicalIndex = await service.SearchRowsAsync(
            null,
            LibraryViewMode.AllDiscs,
            "index",
            "Baroque",
            TestContext.Current.CancellationToken);
        var classicalPerformer = await service.SearchRowsAsync(
            null,
            LibraryViewMode.ByPerformer,
            "performed by",
            "Baroque",
            TestContext.Current.CancellationToken);
        var generalSource = new CatalogTrackRow(
            disc.Id,
            961,
            1,
            disc.DiscIndex,
            disc.Title,
            "Classical Composer",
            null,
            "Classical Track",
            null,
            null,
            null,
            TrackGenre.Baroque);
        var generalService = new CadenzaQueryService(
            new FakeDiscReader([]),
            new FakeLibraryViewRowSource([generalSource]));
        var generalRows = await ToArrayAsync(generalService.StreamRowsAsync(
            null,
            LibraryViewMode.AllDiscs,
            "index",
            null,
            TestContext.Current.CancellationToken));

        classicalIndex.Should().ContainSingle()
            .Which.PerformedBy.Should().BeNull();
        classicalPerformer.Should().BeEmpty();
        generalRows.Should().ContainSingle()
            .Which.PerformedBy.Should().BeNull();
    }

    [Fact]
    public async Task Neoclassical_projection_uses_classical_track_rows()
    {
        var service = new CadenzaQueryService(new FakeDiscReader(CreateNeoclassicalCatalog()));

        var rows = await service.SearchRowsAsync(
            null,
            LibraryViewMode.AllDiscs,
            "index",
            "Neoclassical",
            TestContext.Current.CancellationToken);

        rows.Should().HaveCount(2);
        rows.Should().OnlyContain(row => row.Category == "300: Neoclassical Works");
        rows.Select(row => row.Subcategory).Should().OnlyContain(subcategory => subcategory == "Composer, Example");
        rows.Select(row => row.Title).Should().Equal("First Piece", "Second Piece");
    }

    [Fact]
    public async Task Initial_music_index_stream_uses_catalog_track_row_fast_path()
    {
        var repository = new FakeDiscReader(CreateCatalog());
        var rowSource = new FakeLibraryViewRowSource(new[]
        {
            new CatalogTrackRow(
                10,
                101,
                1,
                400,
                "Fast Disc",
                "Fast Composer",
                "Op. 1",
                "Fast Track",
                "Fast Conductor",
                "Fast Orchestra",
                "Fast Performer",
                TrackGenre.Baroque),
            new CatalogTrackRow(
                20,
                201,
                1,
                500,
                "Performer Disc",
                null,
                null,
                "Performer Track",
                null,
                null,
                "Featured Performer",
                TrackGenre.Modern)
        });
        var service = new CadenzaQueryService(repository, rowSource);

        var rows = await ToArrayAsync(service.StreamRowsAsync(
            null,
            LibraryViewMode.AllDiscs,
            "index",
            null,
            TestContext.Current.CancellationToken));

        rowSource.StreamCallCount.Should().Be(1);
        repository.GetDiscsWithTracksCallCount.Should().Be(0);
        rows.Should().Equal(
            new LibraryViewRow(
                10,
                101,
                400,
                "Fast Disc",
                "400: Fast Disc",
                "Fast Composer",
                "Fast Track",
                "Op. 1",
                "Fast Conductor",
                "Fast Orchestra",
                "Fast Performer",
                "Baroque"),
            new LibraryViewRow(
                20,
                201,
                500,
                "Performer Disc",
                "500: Performer Disc",
                "Featured Performer",
                "Performer Track",
                null,
                null,
                null,
                "Featured Performer",
                "Modern"));
    }

    [Fact]
    public async Task Search_stream_keeps_aggregate_projection_path()
    {
        var repository = new FakeDiscReader(CreateCatalog());
        var rowSource = new FakeLibraryViewRowSource(new[]
        {
            new CatalogTrackRow(
                10,
                101,
                1,
                400,
                "Fast Disc",
                "Fast Composer",
                null,
                "Unfiltered Row",
                null,
                null,
                null,
                TrackGenre.Baroque)
        });
        var service = new CadenzaQueryService(repository, rowSource);

        var rows = await ToArrayAsync(service.StreamRowsAsync(
            "concerto",
            LibraryViewMode.AllDiscs,
            "index",
            null,
            TestContext.Current.CancellationToken));

        rowSource.StreamCallCount.Should().Be(0);
        repository.GetDiscsWithTracksCallCount.Should().Be(1);
        rows.Should().ContainSingle()
            .Which.Title.Should().Be("Brandenburg Concerto");
    }

    [Fact]
    public async Task Browser_configures_grouping_and_default_sorting_for_selected_view()
    {
        var canRunCommand = false;
        var browser = CreateBrowser(
            new FakeQueryService(new[]
            {
                Row(1, 101, "Cello Suite", "Bach, Johann Sebastian", "BWV 1007"),
                Row(2, 102, "Goldberg Variations", "Bach, Johann Sebastian", "BWV 988")
            }),
            () => canRunCommand);
        browser.SelectedView = browser.ViewOptions.Single(option =>
            option.CategoryName == "Music: Baroque"
            && option.Name == "composer");

        canRunCommand = true;
        await browser.LoadRowsAsync();

        browser.LibraryRowsView.GroupDescriptions
            .Cast<PropertyGroupDescription>()
            .Select(group => group.PropertyName)
            .Should().Equal(nameof(LibraryViewRow.Category));
        browser.LibraryRowsView.SortDescriptions
            .Select(sort => (sort.PropertyName, sort.Direction))
            .Should().Equal(
                (nameof(LibraryViewRow.Category), ListSortDirection.Ascending),
                (nameof(LibraryViewRow.TitleSortKey), ListSortDirection.Ascending),
                (nameof(LibraryViewRow.OpusSortKey), ListSortDirection.Ascending),
                (nameof(LibraryViewRow.DiscIndex), ListSortDirection.Ascending));
    }

    [Fact]
    public async Task Browser_orders_categorized_index_view_groups_by_numeric_disc_index()
    {
        var canRunCommand = false;
        var browser = CreateBrowser(
            new FakeQueryService(new[]
            {
                Row(1, 999, "Disc 999", "999: Disc 999"),
                Row(2, 1000, "Disc 1000", "1000: Disc 1000"),
                Row(3, 99, "Disc 99", "99: Disc 99")
            }),
            () => canRunCommand);
        browser.SelectedView = browser.ViewOptions.Single(option =>
            option.CategoryName == "Music"
            && option.Name == "index");

        canRunCommand = true;
        await browser.LoadRowsAsync();

        browser.LibraryRowsView.GroupDescriptions
            .Cast<PropertyGroupDescription>()
            .Select(group => group.PropertyName)
            .Should().Equal(
                nameof(LibraryViewRow.Category),
                nameof(LibraryViewRow.Subcategory));
        browser.LibraryRowsView.SortDescriptions
            .Select(sort => (sort.PropertyName, sort.Direction))
            .Take(2)
            .Should().Equal(
                (nameof(LibraryViewRow.DiscIndex), ListSortDirection.Ascending),
                (nameof(LibraryViewRow.Subcategory), ListSortDirection.Ascending));
        browser.LibraryRowsView
            .Cast<LibraryViewRow>()
            .Select(row => row.DiscIndex)
            .Should().Equal(99, 999, 1000);
    }

    [Fact]
    public async Task Browser_sorts_grouped_rows_by_clicked_column_without_flattening_groups()
    {
        var canRunCommand = false;
        var browser = CreateBrowser(
            new FakeQueryService(new[]
            {
                Row(1, 101, "Cello Suite", "Bach, Johann Sebastian", "BWV 1007", conductor: "Zulu"),
                Row(2, 102, "Goldberg Variations", "Bach, Johann Sebastian", "BWV 988", conductor: "Alpha")
            }),
            () => canRunCommand);
        browser.SelectedView = browser.ViewOptions.Single(option =>
            option.CategoryName == "Music: Baroque"
            && option.Name == "composer");

        canRunCommand = true;
        await browser.LoadRowsAsync();

        browser.SortRowsByColumn(nameof(LibraryViewRow.Conductor)).Should().Be(ListSortDirection.Ascending);
        browser.LibraryRowsView.GroupDescriptions
            .Cast<PropertyGroupDescription>()
            .Select(group => group.PropertyName)
            .Should().Equal(nameof(LibraryViewRow.Category));
        browser.LibraryRowsView.SortDescriptions
            .Select(sort => (sort.PropertyName, sort.Direction))
            .Should().Equal(
                (nameof(LibraryViewRow.Category), ListSortDirection.Ascending),
                (nameof(LibraryViewRow.Conductor), ListSortDirection.Ascending),
                (nameof(LibraryViewRow.TitleSortKey), ListSortDirection.Ascending),
                (nameof(LibraryViewRow.DiscIndex), ListSortDirection.Ascending));

        browser.SortRowsByColumn(nameof(LibraryViewRow.Conductor)).Should().Be(ListSortDirection.Descending);
        browser.LibraryRowsView.SortDescriptions
            .Select(sort => (sort.PropertyName, sort.Direction))
            .Should().Equal(
                (nameof(LibraryViewRow.Category), ListSortDirection.Ascending),
                (nameof(LibraryViewRow.Conductor), ListSortDirection.Descending),
                (nameof(LibraryViewRow.TitleSortKey), ListSortDirection.Ascending),
                (nameof(LibraryViewRow.DiscIndex), ListSortDirection.Ascending));
    }

    [Fact]
    public async Task Browser_sorts_opus_column_by_normalized_numeric_value_without_changing_display_text()
    {
        var canRunCommand = false;
        var browser = CreateBrowser(
            new FakeQueryService(new[]
            {
                Row(1, 101, "Late Sonata", "Schubert, Franz", "D 960"),
                Row(2, 102, "Early Sonata", "Schubert, Franz", "D2"),
                Row(3, 103, "String Quartet", "Schubert, Franz", "D 10"),
                Row(4, 104, "Concerto Grosso", "Albinoni, Tomaso", "7.11"),
                Row(5, 105, "Oboe Concerto", "Albinoni, Tomaso", "7"),
                Row(6, 106, "Violin Concerto", "Albinoni, Tomaso", "7.9")
            }),
            () => canRunCommand);
        browser.SelectedView = browser.ViewOptions.Single(option =>
            option.CategoryName == "Music: Baroque"
            && option.Name == "composer - opus");

        canRunCommand = true;
        await browser.LoadRowsAsync();

        browser.LibraryRowsView
            .Cast<LibraryViewRow>()
            .Select(row => row.Opus)
            .Should().Equal("7", "7.9", "7.11", "D2", "D 10", "D 960");
    }

    [Fact]
    public async Task Browser_sorts_track_titles_by_numeric_tokens_without_changing_display_text()
    {
        var canRunCommand = false;
        var browser = CreateBrowser(
            new FakeQueryService(new[]
            {
                Row(1, 101, "Symphony no. 10 in D major", "Schubert, Franz"),
                Row(2, 102, "Symphony no. 2 in B flat major", "Schubert, Franz"),
                Row(3, 103, "Symphony no. 1 in D major", "Schubert, Franz"),
                Row(4, 104, "Symphonic Fragments in D", "Schubert, Franz")
            }),
            () => canRunCommand);
        browser.SelectedView = browser.ViewOptions.Single(option =>
            option.CategoryName == "Music: Baroque"
            && option.Name == "composer");

        canRunCommand = true;
        await browser.LoadRowsAsync();

        browser.LibraryRowsView
            .Cast<LibraryViewRow>()
            .Select(row => row.Title)
            .Should().Equal(
                "Symphonic Fragments in D",
                "Symphony no. 1 in D major",
                "Symphony no. 2 in B flat major",
                "Symphony no. 10 in D major");
    }

    [Fact]
    public async Task Browser_clicking_opus_header_uses_normalized_numeric_sort_key_in_any_opus_view()
    {
        var canRunCommand = false;
        var browser = CreateBrowser(
            new FakeQueryService(new[]
            {
                Row(1, 101, "Late Sonata", "Schubert, Franz", "D 960"),
                Row(2, 102, "Early Sonata", "Schubert, Franz", "D2"),
                Row(3, 103, "String Quartet", "Schubert, Franz", "D 10")
            }),
            () => canRunCommand);
        browser.SelectedView = browser.ViewOptions.Single(option =>
            option.CategoryName == "Music: Baroque"
            && option.Name == "composer");

        canRunCommand = true;
        await browser.LoadRowsAsync();

        browser.SortRowsByColumn(nameof(LibraryViewRow.Opus)).Should().Be(ListSortDirection.Ascending);

        browser.LibraryRowsView.SortDescriptions
            .Select(sort => (sort.PropertyName, sort.Direction))
            .Should().Contain((nameof(LibraryViewRow.OpusSortKey), ListSortDirection.Ascending));
        browser.LibraryRowsView
            .Cast<LibraryViewRow>()
            .Select(row => row.Opus)
            .Should().Equal("D2", "D 10", "D 960");
    }

    [Fact]
    public async Task Projection_omits_rows_that_would_create_empty_categories()
    {
        var discWithoutPerformer = new Disc
        {
            Id = 1,
            DiscIndex = 100,
            Title = "Anonymous"
        };
        discWithoutPerformer.Tracks.Add(new Track
        {
            Id = 11,
            DiscId = discWithoutPerformer.Id,
            Genre = TrackGenre.Modern,
            Title = "Untitled",
            PerformedBy = ""
        });
        var discWithUnknownPerformer = new Disc
        {
            Id = 2,
            DiscIndex = 200,
            Title = "Various"
        };
        discWithUnknownPerformer.Tracks.Add(new Track
        {
            Id = 21,
            DiscId = discWithUnknownPerformer.Id,
            Genre = TrackGenre.Modern,
            Title = "Compilation",
            PerformedBy = "Various"
        });
        var discWithPerformer = new Disc
        {
            Id = 3,
            DiscIndex = 300,
            Title = "Known Performer"
        };
        discWithPerformer.Tracks.Add(new Track
        {
            Id = 31,
            DiscId = discWithPerformer.Id,
            Genre = TrackGenre.Modern,
            Title = "Known Song",
            PerformedBy = "Example Performer"
        });
        var service = new CadenzaQueryService(new FakeDiscReader(new[]
        {
            discWithoutPerformer,
            discWithUnknownPerformer,
            discWithPerformer
        }));

        var rows = await service.SearchRowsAsync(
            null,
            LibraryViewMode.ByPerformer,
            "performed by",
            null,
            TestContext.Current.CancellationToken);

        rows.Should().ContainSingle()
            .Which.Category.Should().Be("Example Performer");
    }

    [Fact]
    public async Task Search_filters_current_view_by_case_insensitive_terms_across_searchable_fields()
    {
        var service = new CadenzaQueryService(new FakeDiscReader(CreateCatalog()));
        await service.PreloadCatalogAsync(TestContext.Current.CancellationToken);

        var rows = await service.SearchRowsAsync(
            "bach concerto",
            LibraryViewMode.AllDiscs,
            "index",
            null,
            TestContext.Current.CancellationToken);
        var labelRows = await service.SearchRowsAsync(
            "ARCHIV",
            LibraryViewMode.AllDiscs,
            "index",
            null,
            TestContext.Current.CancellationToken);

        rows.Should().ContainSingle()
            .Which.Title.Should().Be("Brandenburg Concerto");
        labelRows.Select(row => row.Title)
            .Should().BeEquivalentTo("Brandenburg Concerto", "Piano Sonata");
    }

    [Fact]
    public async Task Failed_catalog_preload_is_discarded_so_the_next_request_can_retry()
    {
        var repository = new FakeDiscReader(CreateCatalog())
            .FailNextGetDiscsWithTracks();
        var service = new CadenzaQueryService(repository);
        var firstAttempt = () => service.PreloadCatalogAsync(TestContext.Current.CancellationToken);

        await firstAttempt.Should().ThrowAsync<InvalidOperationException>();
        await service.PreloadCatalogAsync(TestContext.Current.CancellationToken);

        repository.GetDiscsWithTracksCallCount.Should().Be(2);
    }

    [Fact]
    public async Task Search_terms_treat_punctuation_and_whitespace_as_separators()
    {
        var service = new CadenzaQueryService(new FakeDiscReader(CreateCatalog()));
        await service.PreloadCatalogAsync(TestContext.Current.CancellationToken);

        var rows = await service.SearchRowsAsync(
            "bach,   concerto!",
            LibraryViewMode.AllDiscs,
            "index",
            null,
            TestContext.Current.CancellationToken);

        rows.Should().ContainSingle()
            .Which.Title.Should().Be("Brandenburg Concerto");
    }

    [Fact]
    public async Task Search_matches_editor_exposed_fields_and_disc_index_but_not_internal_ids()
    {
        var service = new CadenzaQueryService(new FakeDiscReader(CreateSearchFieldCatalog()));
        await service.PreloadCatalogAsync(TestContext.Current.CancellationToken);

        var searchableTerms = new[]
        {
            "770",
            "Visible Disc",
            "Linn",
            "Good",
            "disc-note-token",
            "Classical",
            "BWV999",
            "Cello",
            "Gardiner",
            "English Baroque Soloists",
            "filed-token",
            "performed-token",
            "track-note-token"
        };

        foreach (var term in searchableTerms)
        {
            var rows = await service.SearchRowsAsync(
                term,
                LibraryViewMode.AllDiscs,
                "index",
                null,
                TestContext.Current.CancellationToken);

            rows.Should().ContainSingle(because: $"{term} should be searchable")
                .Which.Title.Should().Be("Cello Suite");
        }

        var internalIdRows = await service.SearchRowsAsync(
            "990001",
            LibraryViewMode.AllDiscs,
            "index",
            null,
            TestContext.Current.CancellationToken);

        internalIdRows.Should().BeEmpty();

        var unknownDisplayRows = await service.SearchRowsAsync(
            "Unknown",
            LibraryViewMode.AllDiscs,
            "index",
            null,
            TestContext.Current.CancellationToken);

        unknownDisplayRows.Should().BeEmpty("unknown enum values are internal and display as blank");
    }

    [Fact]
    public async Task Clearing_search_restores_unfiltered_current_view_without_changing_view()
    {
        var unfilteredRows = new[]
        {
            Row(1, 100, "Brandenburg Concerto", "Bach, Johann Sebastian"),
            Row(2, 200, "Blue Album", "The Example Band")
        };
        var queryService = new FakeQueryService(unfilteredRows)
            .WithSearchRows("bach", unfilteredRows.Take(1));
        var browser = CreateBrowser(queryService);
        var selectedView = browser.SelectedView;

        await browser.LoadRowsAsync();
        browser.SearchText = "bach";
        await browser.LoadRowsAsync();
        browser.SearchText = "";
        await browser.LoadRowsAsync();

        browser.SelectedView.Should().BeSameAs(selectedView);
        browser.LibraryRows.Should().Equal(unfilteredRows);
    }

    [Fact]
    public async Task Changing_search_text_updates_results_without_search_button()
    {
        var unfilteredRows = new[]
        {
            Row(1, 100, "Brandenburg Concerto", "Bach, Johann Sebastian"),
            Row(2, 200, "Blue Album", "The Example Band")
        };
        var queryService = new FakeQueryService(unfilteredRows)
            .WithSearchRows("bach", unfilteredRows.Take(1));
        var browser = CreateBrowser(queryService);

        await browser.LoadRowsAsync();
        browser.SearchText = "bach";

        browser.LibraryRows.Should().HaveCount(2);
        await WaitUntilAsync(() => browser.LibraryRows.Count == 1);
        browser.LibraryRows.Single().Title.Should().Be("Brandenburg Concerto");
    }

    [Fact]
    public async Task Clear_search_command_clears_search_text_and_restores_unfiltered_view()
    {
        var unfilteredRows = new[]
        {
            Row(1, 100, "Brandenburg Concerto", "Bach, Johann Sebastian"),
            Row(2, 200, "Blue Album", "The Example Band")
        };
        var queryService = new FakeQueryService(unfilteredRows)
            .WithSearchRows("bach", unfilteredRows.Take(1));
        var browser = CreateBrowser(queryService);

        await browser.LoadRowsAsync();
        browser.SearchText = "bach";
        await WaitUntilAsync(() => browser.LibraryRows.Count == 1);

        browser.ClearSearchCommand.Execute(null);

        await WaitUntilAsync(() => browser.LibraryRows.Count == 2);
        browser.SearchText.Should().BeEmpty();
        browser.LibraryRows.Should().Equal(unfilteredRows);
    }

    [Fact]
    public async Task Search_does_not_change_active_selection_or_editor_disc()
    {
        var selectedRow = Row(10, 100, "Brandenburg Concerto", "Bach, Johann Sebastian");
        var remainingRow = Row(20, 200, "Blue Album", "The Example Band");
        var queryService = new FakeQueryService(new[] { selectedRow, remainingRow })
            .WithSearchRows("blue", new[] { remainingRow });
        var editingService = new FakeEditingService(new DiscEditorModel
        {
            Id = selectedRow.DiscId,
            DiscIndex = selectedRow.DiscIndex,
            Title = selectedRow.DiscTitle
        });
        editingService.Disc.Tracks.Add(new TrackEditorModel
        {
            Id = selectedRow.TrackId!.Value,
            DiscId = selectedRow.DiscId,
            Genre = "Baroque",
            Title = selectedRow.Title,
            Composer = selectedRow.Category
        });
        var viewModel = new MainWindowViewModel(queryService, editingService, new FakeUserSettingsStore());

        await viewModel.Browser.LoadRowsAsync();
        viewModel.Browser.SelectedRow = selectedRow;
        viewModel.Editor.EditSelectionCommand.Execute(null);
        await WaitUntilAsync(() => viewModel.Editor.SelectedDisc is not null);

        viewModel.Browser.SearchText = "blue";
        await viewModel.Browser.LoadRowsAsync();

        viewModel.Browser.SelectedRow.Should().BeSameAs(selectedRow);
        viewModel.Editor.IsEditorOpen.Should().BeTrue();
        viewModel.Editor.SelectedDisc.Should().NotBeNull();
        viewModel.Editor.SelectedDisc!.Id.Should().Be(selectedRow.DiscId);
        viewModel.Editor.SelectedDisc.Title.Should().Be(selectedRow.DiscTitle);
    }

    [Fact]
    public async Task Clearing_search_restores_selection_when_wpf_temporarily_clears_filtered_row()
    {
        var selectedRow = Row(10, 100, "Brandenburg Concerto", "Bach, Johann Sebastian");
        var remainingRow = Row(20, 200, "Blue Album", "The Example Band");
        var queryService = new FakeQueryService(new[] { selectedRow, remainingRow })
            .WithSearchRows("blue", new[] { remainingRow });
        LibraryBrowserViewModel? browser = null;
        queryService.BeforeStreamRows = searchText =>
        {
            if (searchText == "blue")
            {
                browser!.SelectedRow = null;
            }
        };
        browser = CreateBrowser(queryService);

        await browser.LoadRowsAsync();
        browser.SelectedRow = selectedRow;
        browser.SearchText = "blue";
        await browser.LoadRowsAsync();
        browser.SearchText = "";
        await browser.LoadRowsAsync();

        browser.SelectedRow.Should().NotBeNull();
        browser.SelectedRow!.DiscId.Should().Be(selectedRow.DiscId);
        browser.SelectedRow.TrackId.Should().Be(selectedRow.TrackId);
        browser.LibraryRows.Any(row => ReferenceEquals(row, browser.SelectedRow)).Should().BeTrue();
    }

    [Fact]
    public async Task Full_rows_are_published_once_after_loading_completes()
    {
        var fullRows = Enumerable.Range(1, 6000)
            .Select(index => Row(index, index, $"Track {index}", $"Composer {index}"))
            .ToArray();
        var statusMessages = new List<string>();
        var publishedRowCounts = new List<int>();
        var queryService = new FakeQueryService(fullRows);
        LibraryBrowserViewModel? browser = null;
        browser = CreateBrowser(
            queryService,
            setStatusMessage: statusMessages.Add,
            uiRenderScheduler: new RecordingUiRenderScheduler(
                onRender: () => { },
                onBackground: () =>
                {
                    browser!.LibraryRows.Should().BeEmpty();
                    browser.PropertyChanged += (_, args) =>
                    {
                        if (args.PropertyName == nameof(LibraryBrowserViewModel.LibraryRows))
                        {
                            publishedRowCounts.Add(browser.LibraryRows.Count);
                        }
                    };
                }));

        await browser.LoadRowsAsync();

        statusMessages
            .Where(message => message.EndsWith("still loading...", StringComparison.Ordinal))
            .Should()
            .BeEmpty("incomplete catalog rows must not be published");
        statusMessages.Last().Should().Be($"{fullRows.Length} rows loaded");
        publishedRowCounts.Should().ContainSingle()
            .Which.Should().Be(fullRows.Length);
        browser.LibraryRows.Should().HaveCount(fullRows.Length);
    }

    [Fact]
    public async Task Initial_view_load_publishes_the_complete_result_once()
    {
        var fullRows = Enumerable.Range(1, 6000)
            .Select(index => Row(index, index, $"Track {index}", $"Composer {index}"))
            .ToArray();
        var queryService = new FakeQueryService(fullRows);
        var renderYieldCount = 0;
        var backgroundYieldCount = 0;
        var rowsLoader = new LibraryRowsLoader(
            queryService,
            new RecordingUiRenderScheduler(
                onRender: () => renderYieldCount++,
                onBackground: () => backgroundYieldCount++));
        var view = LibraryViewCatalog.BuildViewOptions().Single(option =>
            option.CategoryName == "Music"
            && option.Name == "index");
        var updates = new List<LibraryRowsLoadUpdate>();

        var result = await rowsLoader.LoadRowsAsync(
            new LibraryRowsLoadRequest(view, string.Empty, () => true),
            updates.Add);

        result.Should().Be(LibraryRowsLoadResult.Completed);
        queryService.StreamRowsCallCount.Should().Be(1);
        renderYieldCount.Should().Be(0);
        backgroundYieldCount.Should().Be(1);
        updates.Select(update => update.Kind).Should().Equal(
            LibraryRowsLoadUpdateKind.ClearRows,
            LibraryRowsLoadUpdateKind.ReplaceRows,
            LibraryRowsLoadUpdateKind.Status);
        updates[1].Rows.Should().Equal(fullRows);
        updates[2].Message.Should().Be($"{fullRows.Length} rows loaded");
    }

    [Fact]
    public async Task A_pending_genre_move_invalidates_only_the_destination_projection()
    {
        var query = new FakeQueryService([Row(1, 1, "Work", "Composer")]);
        var loader = new LibraryRowsLoader(query, ImmediateUiRenderScheduler.Instance);
        var baseline = new AudioLocationSnapshotState(DateTime.UtcNow, [], [], [], []);
        var snapshot = new FixedAudioSnapshot(baseline);
        var locations = new AudioLocationPresentationService(snapshot, new StartupAudioScanService());
        var mainWindow = new MainWindowViewModel(query, new FakeEditingService(new DiscEditorModel()),
            new FakeUserSettingsStore(), rowsLoader: loader, audioLocations: locations);
        mainWindow.Browser.SelectedView.GenreFilter.Should().BeNull();
        var options = LibraryViewCatalog.BuildViewOptions();
        var source = options.Single(option => option.GenreFilter == "Baroque" && option.Name == "index");
        var destination = options.Single(option => option.GenreFilter == "Classical" && option.Name == "index");
        var general = options.Single(option => option.CategoryName == "Music" && option.Name == "index");
        var token = TestContext.Current.CancellationToken;
        Task<LibraryRowsLoadResult> LoadAsync(LibraryViewOption view) =>
            loader.LoadRowsAsync(new LibraryRowsLoadRequest(view, string.Empty, () => true, token), _ => { });

        await LoadAsync(source);
        await LoadAsync(destination);
        await LoadAsync(general);
        query.StreamRowsCallCount.Should().Be(3);
        snapshot.Publish(baseline with
        {
            GenreMoves = [new AudioGenreMoveEvidence(1, 1, TrackGenre.Classical, [], true)]
        });

        await LoadAsync(source);
        await LoadAsync(general);
        query.StreamRowsCallCount.Should().Be(3);
        await LoadAsync(destination);
        query.StreamRowsCallCount.Should().Be(4);
    }

    [Fact]
    public async Task Canceling_a_rows_load_reaches_the_stream_and_publishes_no_rows()
    {
        var streamStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var queryService = new FakeQueryService([Row(1, 1, "Full row", "Composer")])
            .WithStreamRowsOverride((_, cancellationToken) =>
                WaitForRowsAsync(streamStarted, cancellationToken));
        var rowsLoader = new LibraryRowsLoader(queryService, ImmediateUiRenderScheduler.Instance);
        var view = LibraryViewCatalog.BuildViewOptions().Single(option =>
            option.CategoryName == "Music" && option.Name == "index");
        var updates = new List<LibraryRowsLoadUpdate>();
        using var cancellation = new CancellationTokenSource();

        var loadTask = rowsLoader.LoadRowsAsync(
            new LibraryRowsLoadRequest(view, string.Empty, () => true, cancellation.Token),
            updates.Add);
        await streamStarted.Task.WaitAsync(TestContext.Current.CancellationToken);
        cancellation.Cancel();

        var act = async () => await loadTask;
        await act.Should().ThrowAsync<OperationCanceledException>();
        updates.Should().ContainSingle(update => update.Kind == LibraryRowsLoadUpdateKind.ClearRows);
        updates.Should().NotContain(update =>
            update.Kind == LibraryRowsLoadUpdateKind.ReplaceRows
            || update.Kind == LibraryRowsLoadUpdateKind.AddRows);
        queryService.StreamRowsCallCount.Should().Be(1);
    }

    [Fact]
    public async Task Selecting_another_view_cancels_the_old_load_and_completes_the_new_view()
    {
        var firstStreamStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken firstStreamToken = default;
        var streamCall = 0;
        var queryService = new FakeQueryService([Row(2, 2, "Current row", "Current")])
            .WithStreamRowsOverride((_, cancellationToken) =>
            {
                if (Interlocked.Increment(ref streamCall) == 1)
                {
                    firstStreamToken = cancellationToken;
                    return WaitForRowsAsync(firstStreamStarted, cancellationToken);
                }

                return RowsAsync([Row(2, 2, "Current row", "Current")], cancellationToken);
            });
        var isBusy = false;
        var errors = new List<string>();
        async Task RunBusyAsync(Func<Task> action)
        {
            isBusy = true;

            try
            {
                await action();
            }
            finally
            {
                isBusy = false;
            }
        }

        var browser = CreateBrowser(
            queryService,
            canRunCommand: () => !isBusy,
            runBusyAsync: RunBusyAsync,
            setErrorMessage: errors.Add);
        var targetView = browser.ViewOptions.Single(option =>
            option.CategoryName == "Music: Baroque" && option.Name == "composer");

        var firstLoad = browser.LoadRowsAsync();
        await firstStreamStarted.Task.WaitAsync(TestContext.Current.CancellationToken);
        browser.SelectedView = targetView;
        await firstLoad;

        firstStreamToken.IsCancellationRequested.Should().BeTrue();
        browser.SelectedView.Should().Be(targetView);
        browser.LibraryRows.Should().ContainSingle(row => row.Title == "Current row");
        queryService.StreamRowsCallCount.Should().Be(2);
        errors.Should().BeEmpty();
    }

    [Fact]
    public async Task Search_load_only_publishes_matching_rows()
    {
        var searchRows = new[]
        {
            Row(2, 200, "Search Result", "Search Composer")
        };
        var queryService = new FakeQueryService([Row(1, 100, "Other track", "Other composer")])
            .WithSearchRows("bach", searchRows);
        var renderYieldCount = 0;
        var rowsLoader = new LibraryRowsLoader(
            queryService,
            new RecordingUiRenderScheduler(
                onRender: () => renderYieldCount++,
                onBackground: () => { }));
        var view = LibraryViewCatalog.BuildViewOptions().Single(option =>
            option.CategoryName == "Music"
            && option.Name == "index");
        var updates = new List<LibraryRowsLoadUpdate>();

        var result = await rowsLoader.LoadRowsAsync(
            new LibraryRowsLoadRequest(view, "bach", () => true),
            updates.Add);

        result.Should().Be(LibraryRowsLoadResult.Completed);
        queryService.StreamRowsCallCount.Should().Be(1);
        renderYieldCount.Should().Be(0);
        updates
            .Where(update => update.Kind is LibraryRowsLoadUpdateKind.ReplaceRows or LibraryRowsLoadUpdateKind.AddRows)
            .SelectMany(update => update.Rows)
            .Should()
            .Equal(searchRows);
    }

    [Fact]
    public async Task Scoped_load_filters_rows_and_count_by_catalog_disc_id()
    {
        var primeRow = Row(41, 9001, "Prime", "Composer");
        var incomingRow = Row(42, 9002, "Incoming", "Composer");
        var rows = new[] { primeRow, incomingRow };
        var snapshot = ScopeSnapshot(
            rows,
            [
                ScopeLocation("Music", primeRow.DiscId),
                ScopeLocation("Incoming", incomingRow.DiscId)
            ]);
        var queryService = new FakeQueryService(rows);
        var rowsLoader = new LibraryRowsLoader(
            queryService,
            ImmediateUiRenderScheduler.Instance,
            () => snapshot);
        var view = LibraryViewCatalog.BuildViewOptions().Single(option =>
            option.CategoryName == "Music" && option.Name == "index");
        var updates = new List<LibraryRowsLoadUpdate>();

        var result = await rowsLoader.LoadRowsAsync(
            new LibraryRowsLoadRequest(
                view,
                string.Empty,
                () => true,
                DataScope: LibraryDataScope.Prime),
            updates.Add);

        result.Should().Be(LibraryRowsLoadResult.Completed);
        updates
            .Where(update => update.Kind is LibraryRowsLoadUpdateKind.ReplaceRows or LibraryRowsLoadUpdateKind.AddRows)
            .SelectMany(update => update.Rows)
            .Should()
            .OnlyContain(row => row.DiscId == primeRow.DiscId);
        updates.Last(update => update.Kind == LibraryRowsLoadUpdateKind.Status)
            .Message.Should().Be("1 rows loaded");
    }

    [Fact]
    public async Task Rows_cache_is_partitioned_by_data_scope()
    {
        var primeRow = Row(1, 101, "Prime", "Composer");
        var incomingRow = Row(2, 102, "Incoming", "Composer");
        var rows = new[] { primeRow, incomingRow };
        var snapshot = ScopeSnapshot(
            rows,
            [
                ScopeLocation("Music", primeRow.DiscId),
                ScopeLocation("Incoming", incomingRow.DiscId)
            ]);
        var queryService = new FakeQueryService(rows);
        var rowsLoader = new LibraryRowsLoader(
            queryService,
            ImmediateUiRenderScheduler.Instance,
            () => snapshot);
        var view = LibraryViewCatalog.BuildViewOptions().Single(option =>
            option.CategoryName == "Music" && option.Name == "index");
        var allUpdates = new List<LibraryRowsLoadUpdate>();
        var primeUpdates = new List<LibraryRowsLoadUpdate>();

        await rowsLoader.LoadRowsAsync(
            new LibraryRowsLoadRequest(view, string.Empty, () => true),
            allUpdates.Add);
        await rowsLoader.LoadRowsAsync(
            new LibraryRowsLoadRequest(
                view,
                string.Empty,
                () => true,
                DataScope: LibraryDataScope.Prime),
            primeUpdates.Add);

        queryService.StreamRowsCallCount.Should().Be(2);
        allUpdates.SelectMany(update => update.Rows).Should().Contain(row => row.DiscId == incomingRow.DiscId);
        primeUpdates.SelectMany(update => update.Rows).Should().OnlyContain(row => row.DiscId == primeRow.DiscId);
    }

    [Fact]
    public async Task Limiting_tier_hides_only_rows_confidently_matched_in_another_tier()
    {
        var matchedElsewhere = Row(1, 101, "String Quartet in A major", "Haydn", "9.6");
        var uncertain = Row(1, 101, "Uncatalogued fragment", "Haydn") with { TrackId = 11 };
        var rows = new[] { matchedElsewhere, uncertain };
        var primeLocation = ScopeLocation("Music", matchedElsewhere.DiscId);
        var newLocation = ScopeLocation("Incoming", matchedElsewhere.DiscId);
        var snapshot = ScopeSnapshot(
            rows,
            [primeLocation, newLocation],
            [
                ScopeFile(
                    primeLocation,
                    "01 - String Quartet op.9,6 in A major Hob.III-24 - I Moderato.flac"),
                ScopeFile(newLocation, "01 - Different work.flac")
            ]);
        var rowsLoader = new LibraryRowsLoader(
            new FakeQueryService(rows),
            ImmediateUiRenderScheduler.Instance,
            () => snapshot);
        var view = LibraryViewCatalog.BuildViewOptions().Single(option =>
            option.CategoryName == "Music" && option.Name == "index");
        var newUpdates = new List<LibraryRowsLoadUpdate>();
        var allUpdates = new List<LibraryRowsLoadUpdate>();

        await rowsLoader.LoadRowsAsync(
            new LibraryRowsLoadRequest(
                view,
                string.Empty,
                () => true,
                DataScope: LibraryDataScope.New),
            newUpdates.Add);
        await rowsLoader.LoadRowsAsync(
            new LibraryRowsLoadRequest(view, string.Empty, () => true),
            allUpdates.Add);

        newUpdates.SelectMany(update => update.Rows).Should().ContainSingle().Which.Should().Be(uncertain);
        newUpdates.Last().Message.Should().Be("1 rows loaded");
        allUpdates.SelectMany(update => update.Rows).Should().BeEquivalentTo(rows);
    }

    [Fact]
    public async Task Limiting_tier_keeps_a_row_confidently_matched_in_both_tiers()
    {
        var row = Row(1, 101, "Sonata no. 7 in D major", "Beethoven", "10.3");
        var primeLocation = ScopeLocation("Music", row.DiscId);
        var newLocation = ScopeLocation("Incoming", row.DiscId);
        var snapshot = ScopeSnapshot(
            [row],
            [primeLocation, newLocation],
            [
                ScopeFile(primeLocation, "07 - Sonata no. 7 in D major op. 10.3 - I Presto.flac"),
                ScopeFile(newLocation, "01 Sonata no 7 in D major op 10.3.flac")
            ]);
        var updates = new List<LibraryRowsLoadUpdate>();
        var view = LibraryViewCatalog.BuildViewOptions().Single(option =>
            option.CategoryName == "Music" && option.Name == "index");

        await new LibraryRowsLoader(
                new FakeQueryService([row]),
                ImmediateUiRenderScheduler.Instance,
                () => snapshot)
            .LoadRowsAsync(
                new LibraryRowsLoadRequest(
                    view,
                    string.Empty,
                    () => true,
                    DataScope: LibraryDataScope.New),
                updates.Add);

        updates.SelectMany(update => update.Rows).Should().ContainSingle().Which.Should().Be(row);
    }

    [Fact]
    public async Task Background_preload_uses_the_same_track_confidence_filter_as_visible_loads()
    {
        var row = Row(1, 101, "String Quartet in A major", "Haydn", "9.6");
        var primeLocation = ScopeLocation("Music", row.DiscId);
        var newLocation = ScopeLocation("Incoming", row.DiscId);
        var snapshot = ScopeSnapshot(
            [row],
            [primeLocation, newLocation],
            [ScopeFile(primeLocation, "01 - String Quartet op.9,6 in A major Hob.III-24.flac")]);
        var queryService = new FakeQueryService([row]);
        var rowsLoader = new LibraryRowsLoader(
            queryService,
            ImmediateUiRenderScheduler.Instance,
            () => snapshot);
        var view = LibraryViewCatalog.BuildViewOptions().Single(option =>
            option.CategoryName == "Music" && option.Name == "index");
        var updates = new List<LibraryRowsLoadUpdate>();

        await rowsLoader.StartPreload([view], _ => { }, LibraryDataScope.New);
        await rowsLoader.LoadRowsAsync(
            new LibraryRowsLoadRequest(
                view,
                string.Empty,
                () => true,
                DataScope: LibraryDataScope.New),
            updates.Add);

        queryService.StreamRowsCallCount.Should().Be(0);
        updates.SelectMany(update => update.Rows).Should().BeEmpty();
        updates.Last().Message.Should().Be("0 rows loaded");
    }

    [Fact]
    public async Task Scoped_load_reports_filepath_loading_without_querying_or_caching_an_empty_snapshot()
    {
        var queryService = new FakeQueryService([Row(1, 101, "Prime", "Composer")]);
        var snapshot = AudioLocationSnapshotState.Empty;
        var rowsLoader = new LibraryRowsLoader(
            queryService,
            ImmediateUiRenderScheduler.Instance,
            () => snapshot);
        var view = LibraryViewCatalog.BuildViewOptions().Single(option =>
            option.CategoryName == "Music" && option.Name == "index");
        var pendingUpdates = new List<LibraryRowsLoadUpdate>();

        await rowsLoader.LoadRowsAsync(
            new LibraryRowsLoadRequest(
                view,
                string.Empty,
                () => true,
                DataScope: LibraryDataScope.Prime),
            pendingUpdates.Add);

        pendingUpdates.Last().Message.Should().Be("Loading filepath data in the background…");
        queryService.StreamRowsCallCount.Should().Be(0);
    }

    [Fact]
    public async Task First_scoped_index_matches_the_full_snapshot_and_detects_newly_eligible_discs()
    {
        var first = Row(1, 101, "Prime track", "Composer");
        var second = Row(2, 102, "Another track", "Composer");
        var rows = new[] { first, second };
        var snapshot = AudioLocationSnapshotState.Empty;
        var indexStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var indexRows = new TaskCompletionSource<MusicIndexRows?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var query = new FakeQueryService(rows)
        {
            LoadMusicIndex = (_, _, token) =>
            {
                indexStarted.SetResult();
                return indexRows.Task.WaitAsync(token);
            }
        };
        var loader = new LibraryRowsLoader(query, ImmediateUiRenderScheduler.Instance, () => snapshot);
        var view = LibraryViewCatalog.BuildViewOptions().Single(option => option.CategoryName == "Music" && option.Name == "index");
        var token = TestContext.Current.CancellationToken;
        var request = new LibraryRowsLoadRequest(view, string.Empty, () => true, token, LibraryDataScope.Prime);
        var updates = new List<LibraryRowsLoadUpdate>();
        var load = loader.LoadRowsAsync(request, updates.Add);
        await indexStarted.Task.WaitAsync(token);
        updates.SelectMany(update => update.Rows).Should().BeEmpty();

        snapshot = ScopeSnapshot(rows, [ScopeLocation("Music", first.DiscId)]);
        var sameMembership = loader.HasScopeMembershipChangedAsync(LibraryDataScope.Prime, token);
        sameMembership.IsCompleted.Should().BeFalse();
        indexRows.SetResult(new MusicIndexRows([first], null));
        await load;
        (await sameMembership).Should().BeFalse();
        updates.Where(update => update.Kind == LibraryRowsLoadUpdateKind.ReplaceRows)
            .Should().ContainSingle().Which.Rows.Should().Equal(first);
        query.StreamRowsCallCount.Should().Be(0);

        snapshot = ScopeSnapshot(rows, [ScopeLocation("Music", first.DiscId), ScopeLocation("Music", second.DiscId)]);
        (await loader.HasScopeMembershipChangedAsync(LibraryDataScope.Prime, token)).Should().BeTrue();
        updates.Clear();
        await loader.LoadRowsAsync(request, updates.Add);
        updates.SelectMany(update => update.Rows).Should().Equal(first, second);
    }

    [Fact]
    public async Task View_selected_after_the_early_index_is_loaded_when_the_full_snapshot_arrives()
    {
        var row = Row(1, 101, "Prime track", "Composer");
        var snapshot = AudioLocationSnapshotState.Empty;
        var query = new FakeQueryService([row])
        {
            LoadMusicIndex = (_, _, _) => Task.FromResult<MusicIndexRows?>(new MusicIndexRows([row], null))
        };
        var loader = new LibraryRowsLoader(query, ImmediateUiRenderScheduler.Instance, () => snapshot);
        var views = LibraryViewCatalog.BuildViewOptions();
        var index = views.Single(option => option.CategoryName == "Music" && option.Name == "index");
        var genreIndex = views.First(option => option.GenreFilter is not null && option.Name == "index");
        var request = new LibraryRowsLoadRequest(index, string.Empty, () => true, DataScope: LibraryDataScope.Prime);
        await loader.LoadRowsAsync(request, _ => { });
        var updates = new List<LibraryRowsLoadUpdate>();
        await loader.LoadRowsAsync(request with { View = genreIndex }, updates.Add);
        updates.SelectMany(update => update.Rows).Should().BeEmpty();

        snapshot = ScopeSnapshot([row], [ScopeLocation("Music", row.DiscId)]);
        (await loader.HasScopeMembershipChangedAsync(LibraryDataScope.Prime, TestContext.Current.CancellationToken))
            .Should().BeTrue();
    }

    [Fact]
    public async Task Saved_index_order_survives_cache_reuse_and_header_sorting_keeps_the_groups()
    {
        var first = Row(1, 101, "Sonata no. 2", "101: Sonatas") with { Subcategory = "Bach" };
        var second = first with { TrackId = 11, Title = "Sonata no. 10" };
        var other = first with { TrackId = 12, Subcategory = "Haydn", Title = "Sonata no. 1" };
        var lowerDisc = Row(2, 78, "Partita", "78: Partitas") with { Subcategory = "Bach" };
        var ordered = new[] { lowerDisc, first, second, other };
        var indexReadCount = 0;
        var query = new FakeQueryService([lowerDisc, second, first, other])
        {
            LoadMusicIndex = (_, culture, _) =>
            {
                indexReadCount++;
                return Task.FromResult<MusicIndexRows?>(new MusicIndexRows(ordered, MusicIndexDisplayOrder.CreateVersion(culture!)));
            }
        };
        var browser = CreateBrowser(query);
        await browser.LoadRowsAsync();
        await browser.LoadRowsAsync();
        indexReadCount.Should().Be(1);

        var view = (ListCollectionView)browser.LibraryRowsView;
        view.IsDataInGroupOrder.Should().BeTrue();
        view.SortDescriptions.Should().BeEmpty();
        view.Groups!.Cast<CollectionViewGroup>().Select(group => group.Name).Should().Equal(lowerDisc.Category, first.Category);
        browser.LibraryRowsView.Cast<LibraryViewRow>().Should().Equal(ordered);

        browser.SortRowsByColumn(nameof(LibraryViewRow.Title)).Should().Be(ListSortDirection.Descending);
        view.IsDataInGroupOrder.Should().BeFalse();
        view.Groups!.Cast<CollectionViewGroup>().Select(group => group.Name).Should().Equal(lowerDisc.Category, first.Category);
        browser.LibraryRowsView.Cast<LibraryViewRow>().Should().Equal(lowerDisc, second, first, other);

        browser.SortRowsByColumn(nameof(LibraryViewRow.Title)).Should().Be(ListSortDirection.Ascending);
        view.IsDataInGroupOrder.Should().BeTrue();
        browser.LibraryRowsView.Cast<LibraryViewRow>().Should().Equal(ordered);
    }

    [Fact]
    public async Task Switching_from_a_limiting_tier_to_all_restores_the_exact_catalog_row_and_view()
    {
        var first = Row(1, 101, "First", "Composer");
        var selected = Row(2, 102, "Selected", "Composer");
        var allOnly = Row(3, 103, "All only", "Composer");
        var rows = new[] { first, selected, allOnly };
        var snapshot = ScopeSnapshot(
            rows,
            [
                ScopeLocation("Music", first.DiscId),
                ScopeLocation("Music", selected.DiscId)
            ]);
        var browser = new LibraryBrowserViewModel(
            new LibraryRowsLoader(
                new FakeQueryService(rows),
                ImmediateUiRenderScheduler.Instance,
                () => snapshot),
            new FakeUserSettingsStore(),
            async action => await action(),
            () => true,
            _ => { },
            _ => { },
            LibraryDataScope.Prime);
        await browser.LoadRowsAsync();
        var selectedView = browser.SelectedView;
        browser.SelectedRow = browser.LibraryRows.Single(row => row.DiscId == selected.DiscId);
        LibraryViewRow? restored = null;
        browser.SelectedRowRestored += (_, row) => restored = row;

        await browser.SetDataScopeAsync(LibraryDataScope.All);

        browser.SelectedView.Should().BeSameAs(selectedView);
        browser.SelectedRow.Should().NotBeNull();
        browser.SelectedRow!.DiscId.Should().Be(selected.DiscId);
        browser.SelectedRow.TrackId.Should().Be(selected.TrackId);
        restored.Should().BeSameAs(browser.SelectedRow);
    }

    [Fact]
    public async Task Switching_to_a_tier_without_the_selected_disc_clears_selection_and_requests_the_top()
    {
        var rows = Enumerable.Range(1, 5)
            .Select(index => Row(index, 100 + index, $"Row {index}", "Composer"))
            .ToArray();
        var snapshot = ScopeSnapshot(
            rows,
            [
                ScopeLocation("Music", rows[0].DiscId),
                ScopeLocation("Music", rows[4].DiscId)
            ]);
        var statusMessages = new List<string>();
        var browser = new LibraryBrowserViewModel(
            new LibraryRowsLoader(
                new FakeQueryService(rows),
                ImmediateUiRenderScheduler.Instance,
                () => snapshot),
            new FakeUserSettingsStore(),
            async action => await action(),
            () => true,
            statusMessages.Add,
            _ => { });
        await browser.LoadRowsAsync();
        var selectedView = browser.SelectedView;
        browser.SelectedRow = browser.LibraryRowsView.Cast<LibraryViewRow>().ElementAt(3);
        LibraryViewRow? restored = null;
        var viewportResetRequested = false;
        browser.SelectedRowRestored += (_, row) => restored = row;
        browser.RowsViewportResetRequested += (_, _) => viewportResetRequested = true;

        await browser.SetDataScopeAsync(LibraryDataScope.Prime);

        browser.SelectedView.Should().BeSameAs(selectedView);
        browser.LibraryRows.Should().HaveCount(2);
        browser.SelectedRow.Should().BeNull();
        restored.Should().BeNull();
        viewportResetRequested.Should().BeTrue();
        statusMessages.Last().Should().Be(
            "The selected entry is not present in PRIME; showing the top of the view.");
    }

    [Fact]
    public async Task Switching_to_a_tier_with_the_disc_but_without_the_track_selects_the_first_disc_entry()
    {
        var firstDiscEntry = Row(2, 201, "First disc entry", "Composer");
        var secondDiscEntry = Row(2, 202, "Second disc entry", "Composer");
        var rows = new[] { firstDiscEntry, secondDiscEntry };
        var snapshot = ScopeSnapshot(rows, [ScopeLocation("Music", firstDiscEntry.DiscId)]);
        var browser = new LibraryBrowserViewModel(
            new LibraryRowsLoader(
                new FakeQueryService(rows),
                ImmediateUiRenderScheduler.Instance,
                () => snapshot),
            new FakeUserSettingsStore(),
            async action => await action(),
            () => true,
            _ => { },
            _ => { });
        await browser.LoadRowsAsync();
        browser.SelectedRow = Row(2, 299, "Missing track", "Composer");
        LibraryViewRow? restored = null;
        var viewportResetRequested = false;
        browser.SelectedRowRestored += (_, row) => restored = row;
        browser.RowsViewportResetRequested += (_, _) => viewportResetRequested = true;

        await browser.SetDataScopeAsync(LibraryDataScope.Prime);

        browser.SelectedRow.Should().BeSameAs(firstDiscEntry);
        restored.Should().BeSameAs(firstDiscEntry);
        viewportResetRequested.Should().BeFalse();
    }

    [Fact]
    public async Task Switching_tiers_selects_the_first_disc_entry_when_confidence_filter_hides_the_exact_track()
    {
        var firstDiscEntry = Row(2, 201, "Uncatalogued fragment", "Haydn") with { TrackId = 201 };
        var hiddenExactTrack = Row(2, 201, "String Quartet in A major", "Haydn", "9.6") with { TrackId = 202 };
        var rows = new[] { firstDiscEntry, hiddenExactTrack };
        var primeLocation = ScopeLocation("Music", firstDiscEntry.DiscId);
        var newLocation = ScopeLocation("Incoming", firstDiscEntry.DiscId);
        var snapshot = ScopeSnapshot(
            rows,
            [primeLocation, newLocation],
            [ScopeFile(primeLocation, "01 - String Quartet op.9,6 in A major Hob.III-24.flac")]);
        var browser = new LibraryBrowserViewModel(
            new LibraryRowsLoader(
                new FakeQueryService(rows),
                ImmediateUiRenderScheduler.Instance,
                () => snapshot),
            new FakeUserSettingsStore(),
            async action => await action(),
            () => true,
            _ => { },
            _ => { });
        await browser.LoadRowsAsync();
        browser.SelectedRow = hiddenExactTrack;
        LibraryViewRow? restored = null;
        browser.SelectedRowRestored += (_, row) => restored = row;

        await browser.SetDataScopeAsync(LibraryDataScope.New);

        browser.LibraryRows.Should().ContainSingle().Which.Should().Be(firstDiscEntry);
        browser.SelectedRow.Should().BeSameAs(firstDiscEntry);
        restored.Should().BeSameAs(firstDiscEntry);
    }

    [Fact]
    public async Task Switching_to_an_empty_tier_clears_the_catalog_selection()
    {
        var rows = Enumerable.Range(1, 3)
            .Select(index => Row(index, 100 + index, $"Row {index}", "Composer"))
            .ToArray();
        var snapshot = ScopeSnapshot(
            rows,
            rows.Select(row => ScopeLocation("Music", row.DiscId)).ToArray());
        var browser = new LibraryBrowserViewModel(
            new LibraryRowsLoader(
                new FakeQueryService(rows),
                ImmediateUiRenderScheduler.Instance,
                () => snapshot),
            new FakeUserSettingsStore(),
            async action => await action(),
            () => true,
            _ => { },
            _ => { });
        await browser.LoadRowsAsync();
        browser.SelectedRow = browser.LibraryRows[1];

        await browser.SetDataScopeAsync(LibraryDataScope.New);

        browser.LibraryRows.Should().BeEmpty();
        browser.SelectedRow.Should().BeNull();
    }

    [Fact]
    public async Task Changing_data_scope_cancels_an_older_load_and_only_publishes_the_new_scope()
    {
        var primeRow = Row(1, 101, "Prime", "Composer");
        var incomingRow = Row(2, 102, "Incoming", "Composer");
        var rows = new[] { primeRow, incomingRow };
        var snapshot = ScopeSnapshot(
            rows,
            [
                ScopeLocation("Music", primeRow.DiscId),
                ScopeLocation("Incoming", incomingRow.DiscId)
            ]);
        var firstStreamStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken firstStreamToken = default;
        var streamCall = 0;
        var queryService = new FakeQueryService(rows)
            .WithStreamRowsOverride((_, cancellationToken) =>
            {
                if (Interlocked.Increment(ref streamCall) == 1)
                {
                    firstStreamToken = cancellationToken;
                    return WaitForRowsAsync(firstStreamStarted, cancellationToken);
                }

                return RowsAsync(rows, cancellationToken);
            });
        var browser = new LibraryBrowserViewModel(
            new LibraryRowsLoader(
                queryService,
                ImmediateUiRenderScheduler.Instance,
                () => snapshot),
            new FakeUserSettingsStore(),
            async action => await action(),
            () => true,
            _ => { },
            _ => { });

        var oldLoad = browser.LoadRowsAsync();
        await firstStreamStarted.Task.WaitAsync(TestContext.Current.CancellationToken);
        await browser.SetDataScopeAsync(LibraryDataScope.Prime);
        await oldLoad;

        firstStreamToken.IsCancellationRequested.Should().BeTrue();
        browser.DataScope.Should().Be(LibraryDataScope.Prime);
        browser.LibraryRows.Should().ContainSingle(row => row.DiscId == primeRow.DiscId);
        browser.LibraryRows.Should().NotContain(row => row.DiscId == incomingRow.DiscId);
    }

    [Fact]
    public async Task Unchanged_scope_membership_does_not_reload_visible_rows()
    {
        var primeRow = Row(1, 101, "Prime", "Composer");
        var incomingRow = Row(2, 102, "Incoming", "Composer");
        var rows = new[] { primeRow, incomingRow };
        var snapshot = ScopeSnapshot(rows, [ScopeLocation("Music", primeRow.DiscId)]);
        var queryService = new FakeQueryService(rows);
        var rowsLoader = new LibraryRowsLoader(
            queryService,
            ImmediateUiRenderScheduler.Instance,
            () => snapshot);
        var browser = new LibraryBrowserViewModel(
            rowsLoader,
            new FakeUserSettingsStore(),
            async action => await action(),
            () => true,
            _ => { },
            _ => { },
            LibraryDataScope.Prime);

        await browser.LoadRowsAsync();
        var visibleRows = browser.LibraryRows;

        await browser.RefreshDataScopeMembershipAsync();

        queryService.StreamRowsCallCount.Should().Be(1);
        browser.LibraryRows.Should().BeSameAs(visibleRows);
        browser.LibraryRows.Should().ContainSingle()
            .Which.Should().Be(primeRow);
    }

    [Fact]
    public async Task Unchanged_scope_notification_does_not_cancel_an_in_flight_load()
    {
        var primeRow = Row(1, 101, "Prime", "Composer");
        var snapshot = ScopeSnapshot([primeRow], [ScopeLocation("Music", primeRow.DiscId)]);
        var streamStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseStream = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken streamToken = default;
        var queryService = new FakeQueryService([primeRow])
            .WithStreamRowsOverride((_, cancellationToken) =>
            {
                streamToken = cancellationToken;
                return WaitThenReturnRowsAsync(
                    streamStarted,
                    releaseStream,
                    [primeRow],
                    cancellationToken);
            });
        var browser = new LibraryBrowserViewModel(
            new LibraryRowsLoader(
                queryService,
                ImmediateUiRenderScheduler.Instance,
                () => snapshot),
            new FakeUserSettingsStore(),
            async action => await action(),
            () => true,
            _ => { },
            _ => { },
            LibraryDataScope.Prime);

        var load = browser.LoadRowsAsync();
        await streamStarted.Task.WaitAsync(TestContext.Current.CancellationToken);

        try
        {
            await browser.RefreshDataScopeMembershipAsync();

            streamToken.IsCancellationRequested.Should().BeFalse();
            queryService.StreamRowsCallCount.Should().Be(1);
        }
        finally
        {
            releaseStream.TrySetResult();
        }

        await load;
        browser.LibraryRows.Should().ContainSingle()
            .Which.Should().Be(primeRow);
    }

    [Fact]
    public async Task New_scope_snapshot_waits_for_an_in_flight_load_before_rechecking_unchanged_membership()
    {
        var row = Row(1, 101, "Prime", "Composer");
        var snapshot = ScopeSnapshot([row], [ScopeLocation("Music", row.DiscId)]);
        var streamStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseStream = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken firstStreamToken = default;
        var queryService = new FakeQueryService([row])
            .WithStreamRowsOverride((_, cancellationToken) =>
            {
                firstStreamToken = cancellationToken;
                return WaitThenReturnRowsAsync(
                    streamStarted,
                    releaseStream,
                    [row],
                    cancellationToken);
            });
        var browser = new LibraryBrowserViewModel(
            new LibraryRowsLoader(
                queryService,
                ImmediateUiRenderScheduler.Instance,
                () => snapshot),
            new FakeUserSettingsStore(),
            async action => await action(),
            () => true,
            _ => { },
            _ => { },
            LibraryDataScope.Prime);

        var firstLoad = browser.LoadRowsAsync();
        await streamStarted.Task.WaitAsync(TestContext.Current.CancellationToken);

        snapshot = ScopeSnapshot([row], [ScopeLocation("Music", row.DiscId)]);
        var refresh = browser.RefreshDataScopeMembershipAsync();

        await Task.Yield();
        refresh.IsCompleted.Should().BeFalse();
        firstStreamToken.IsCancellationRequested.Should().BeFalse();

        releaseStream.TrySetResult();
        await firstLoad;
        await refresh;

        firstStreamToken.IsCancellationRequested.Should().BeFalse();
        queryService.StreamRowsCallCount.Should().Be(1);
        browser.LibraryRows.Should().ContainSingle().Which.Should().Be(row);
    }

    [Fact]
    public async Task Changed_scope_snapshot_keeps_existing_rows_until_replacement_is_ready()
    {
        var firstPrimeRow = Row(1, 101, "First prime", "Composer");
        var secondPrimeRow = Row(2, 102, "Second prime", "Composer");
        var rows = new[] { firstPrimeRow, secondPrimeRow };
        var snapshot = ScopeSnapshot(rows, [ScopeLocation("Music", firstPrimeRow.DiscId)]);
        var firstStreamStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirstStream = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondStreamStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseSecondStream = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var streamCall = 0;
        var queryService = new FakeQueryService(rows)
            .WithStreamRowsOverride((_, cancellationToken) =>
            {
                return Interlocked.Increment(ref streamCall) == 1
                    ? WaitThenReturnRowsAsync(
                        firstStreamStarted,
                        releaseFirstStream,
                        rows,
                        cancellationToken)
                    : WaitThenReturnRowsAsync(
                        secondStreamStarted,
                        releaseSecondStream,
                        rows,
                        cancellationToken);
            });
        var browser = new LibraryBrowserViewModel(
            new LibraryRowsLoader(
                queryService,
                ImmediateUiRenderScheduler.Instance,
                () => snapshot),
            new FakeUserSettingsStore(),
            async action => await action(),
            () => true,
            _ => { },
            _ => { },
            LibraryDataScope.Prime);

        var firstLoad = browser.LoadRowsAsync();
        await firstStreamStarted.Task.WaitAsync(TestContext.Current.CancellationToken);
        snapshot = ScopeSnapshot(rows, [ScopeLocation("Music", secondPrimeRow.DiscId)]);
        var refresh = browser.RefreshDataScopeMembershipAsync();

        releaseFirstStream.TrySetResult();
        await firstLoad;
        await secondStreamStarted.Task.WaitAsync(TestContext.Current.CancellationToken);

        browser.LibraryRows.Should().ContainSingle().Which.Should().Be(firstPrimeRow);

        releaseSecondStream.TrySetResult();
        await refresh;
        browser.LibraryRows.Should().ContainSingle().Which.Should().Be(secondPrimeRow);
    }

    [Fact]
    public async Task Changed_scope_membership_reloads_visible_rows()
    {
        var firstPrimeRow = Row(1, 101, "First prime", "Composer");
        var secondPrimeRow = Row(2, 102, "Second prime", "Composer");
        var rows = new[] { firstPrimeRow, secondPrimeRow };
        var snapshot = ScopeSnapshot(rows, [ScopeLocation("Music", firstPrimeRow.DiscId)]);
        var queryService = new FakeQueryService(rows);
        var rowsLoader = new LibraryRowsLoader(
            queryService,
            ImmediateUiRenderScheduler.Instance,
            () => snapshot);
        var browser = new LibraryBrowserViewModel(
            rowsLoader,
            new FakeUserSettingsStore(),
            async action => await action(),
            () => true,
            _ => { },
            _ => { },
            LibraryDataScope.Prime);
        await browser.LoadRowsAsync();

        snapshot = ScopeSnapshot(rows, [ScopeLocation("Music", secondPrimeRow.DiscId)]);
        await browser.RefreshDataScopeMembershipAsync();

        queryService.StreamRowsCallCount.Should().Be(2);
        browser.LibraryRows.Should().ContainSingle()
            .Which.Should().Be(secondPrimeRow);
    }

    [Fact]
    public async Task Changed_track_confidence_reloads_rows_when_disc_membership_is_unchanged()
    {
        var row = Row(1, 101, "String Quartet in A major", "Haydn", "9.6");
        var primeLocation = ScopeLocation("Music", row.DiscId);
        var newLocation = ScopeLocation("Incoming", row.DiscId);
        var locations = new[] { primeLocation, newLocation };
        var snapshot = ScopeSnapshot(
            [row],
            locations,
            [ScopeFile(primeLocation, "01 - String Quartet op.9,6 in A major Hob.III-24.flac")]);
        var queryService = new FakeQueryService([row]);
        var rowsLoader = new LibraryRowsLoader(
            queryService,
            ImmediateUiRenderScheduler.Instance,
            () => snapshot);
        var browser = new LibraryBrowserViewModel(
            rowsLoader,
            new FakeUserSettingsStore(),
            async action => await action(),
            () => true,
            _ => { },
            _ => { },
            LibraryDataScope.New);
        await browser.LoadRowsAsync();
        browser.LibraryRows.Should().BeEmpty();

        snapshot = ScopeSnapshot(
            [row],
            locations,
            [ScopeFile(newLocation, "01 - String Quartet op.9,6 in A major Hob.III-24.flac")]);
        await browser.RefreshDataScopeMembershipAsync();

        queryService.StreamRowsCallCount.Should().Be(2);
        browser.LibraryRows.Should().ContainSingle().Which.Should().Be(row);
    }

    [Fact]
    public async Task Track_confidence_change_outside_requested_view_does_not_reload_visible_rows()
    {
        var currentRow = Row(1, 101, "Current work", "Composer");
        var unrelatedRow = Row(2, 102, "Unrelated work", "Other composer");
        var currentPrime = ScopeLocation("Music", currentRow.DiscId);
        var unrelatedPrime = ScopeLocation("Music", unrelatedRow.DiscId);
        var unrelatedNew = ScopeLocation("Incoming", unrelatedRow.DiscId);
        var locations = new[] { currentPrime, unrelatedPrime, unrelatedNew };
        var snapshot = ScopeSnapshot(
            [currentRow, unrelatedRow],
            locations,
            [
                ScopeFile(currentPrime, "01 - Current work.flac"),
                ScopeFile(unrelatedPrime, "01 - Unrelated work.flac")
            ]);
        var queryService = new FakeQueryService([currentRow]);
        var rowsLoader = new LibraryRowsLoader(
            queryService,
            ImmediateUiRenderScheduler.Instance,
            () => snapshot);
        var browser = new LibraryBrowserViewModel(
            rowsLoader,
            new FakeUserSettingsStore(),
            async action => await action(),
            () => true,
            _ => { },
            _ => { },
            LibraryDataScope.Prime);
        await browser.LoadRowsAsync();
        var visibleRows = browser.LibraryRows;

        snapshot = ScopeSnapshot(
            [currentRow, unrelatedRow],
            locations,
            [
                ScopeFile(currentPrime, "01 - Current work.flac"),
                ScopeFile(unrelatedNew, "01 - Unrelated work.flac")
            ]);
        await browser.RefreshDataScopeMembershipAsync();

        queryService.StreamRowsCallCount.Should().Be(1);
        browser.LibraryRows.Should().BeSameAs(visibleRows);
        browser.LibraryRows.Should().ContainSingle().Which.Should().Be(currentRow);
    }

    [Fact]
    public async Task Cached_hidden_row_membership_detects_row_becoming_visible()
    {
        var row = Row(1, 101, "String Quartet in A major", "Haydn", "9.6");
        var primeLocation = ScopeLocation("Music", row.DiscId);
        var newLocation = ScopeLocation("Incoming", row.DiscId);
        var locations = new[] { primeLocation, newLocation };
        var snapshot = ScopeSnapshot(
            [row],
            locations,
            [ScopeFile(primeLocation, "01 - String Quartet op.9,6 in A major Hob.III-24.flac")]);
        var queryService = new FakeQueryService([row]);
        var rowsLoader = new LibraryRowsLoader(
            queryService,
            ImmediateUiRenderScheduler.Instance,
            () => snapshot);
        var browser = new LibraryBrowserViewModel(
            rowsLoader,
            new FakeUserSettingsStore(),
            async action => await action(),
            () => true,
            _ => { },
            _ => { },
            LibraryDataScope.New);

        await browser.LoadRowsAsync();
        await browser.LoadRowsAsync();
        browser.LibraryRows.Should().BeEmpty();
        queryService.StreamRowsCallCount.Should().Be(1);

        snapshot = ScopeSnapshot(
            [row],
            locations,
            [ScopeFile(newLocation, "01 - String Quartet op.9,6 in A major Hob.III-24.flac")]);
        await browser.RefreshDataScopeMembershipAsync();

        queryService.StreamRowsCallCount.Should().Be(2);
        browser.LibraryRows.Should().ContainSingle().Which.Should().Be(row);
    }

    [Fact]
    public async Task Background_preload_does_not_establish_visible_scope_membership()
    {
        var primeRow = Row(1, 101, "Prime", "Composer");
        var snapshot = ScopeSnapshot([primeRow], [ScopeLocation("Music", primeRow.DiscId)]);
        var queryService = new FakeQueryService([primeRow]);
        var rowsLoader = new LibraryRowsLoader(
            queryService,
            ImmediateUiRenderScheduler.Instance,
            () => snapshot);
        var view = LibraryViewCatalog.BuildViewOptions().Single(option =>
            option.CategoryName == "Music"
            && option.Name == "index");

        await rowsLoader.StartPreload([view], _ => { }, LibraryDataScope.Prime);

        (await rowsLoader.HasScopeMembershipChangedAsync(
            LibraryDataScope.Prime,
            TestContext.Current.CancellationToken)).Should().BeTrue(
            "only a visible load request may establish the membership used to suppress a redraw");
    }

    [Fact]
    public async Task Invalidate_prevents_in_flight_preload_from_repopulating_rows_cache()
    {
        var staleRows = new[] { Row(1, 100, "Stale cached row", "Old") };
        var freshRows = new[] { Row(2, 200, "Fresh streamed row", "New") };
        var preloadStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releasePreload = new TaskCompletionSource();
        var preloadReturnedRows = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var queryService = new FakeQueryService(freshRows)
            .WithSearchRowsOverride(async (_, _) =>
            {
                preloadStarted.TrySetResult();
                await releasePreload.Task.WaitAsync(TestContext.Current.CancellationToken);
                preloadReturnedRows.TrySetResult();
                return staleRows;
            });
        var rowsLoader = new LibraryRowsLoader(queryService, ImmediateUiRenderScheduler.Instance);
        var view = LibraryViewCatalog.BuildViewOptions().Single(option =>
            option.CategoryName == "Music"
            && option.Name == "index");
        var updates = new List<LibraryRowsLoadUpdate>();

        var preload = rowsLoader.StartPreload(new[] { view }, _ => { });
        await preloadStarted.Task.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);

        rowsLoader.Invalidate();
        releasePreload.TrySetResult();
        await preloadReturnedRows.Task.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
        await preload;

        var result = await rowsLoader.LoadRowsAsync(
            new LibraryRowsLoadRequest(view, string.Empty, () => true),
            updates.Add);

        result.Should().Be(LibraryRowsLoadResult.Completed);
        queryService.StreamRowsCallCount.Should().Be(1);
        updates
            .Where(update => update.Kind is LibraryRowsLoadUpdateKind.ReplaceRows or LibraryRowsLoadUpdateKind.AddRows)
            .SelectMany(update => update.Rows)
            .Should()
            .ContainSingle(row => row.Title == "Fresh streamed row");
    }

    private static LibraryBrowserViewModel CreateBrowser(
        ICadenzaQueryService queryService,
        Func<bool>? canRunCommand = null,
        Action<string>? setStatusMessage = null,
        IUiRenderScheduler? uiRenderScheduler = null,
        Func<Func<Task>, Task>? runBusyAsync = null,
        Action<string>? setErrorMessage = null)
    {
        var rowsLoader = new LibraryRowsLoader(
            queryService,
            uiRenderScheduler ?? ImmediateUiRenderScheduler.Instance);

        return new LibraryBrowserViewModel(
            rowsLoader,
            new FakeUserSettingsStore(),
            runBusyAsync ?? (async action => await action()),
            canRunCommand ?? (() => true),
            setStatusMessage ?? (_ => { }),
            setErrorMessage ?? (_ => { }));
    }

    private static AudioLocationSnapshotState ScopeSnapshot(
        IReadOnlyCollection<LibraryViewRow> rows,
        IReadOnlyCollection<AudioDiscLocationObservation> locations,
        IReadOnlyCollection<AudioFileLocationObservation>? files = null) =>
        new(
            DateTime.UtcNow,
            [
                new AudioStorageRoot(
                    "Music",
                    "MUSIC",
                    @"F:\MUSIC",
                    AudioStorageRootRole.Curated,
                    0),
                new AudioStorageRoot(
                    "Incoming",
                    "INCOMING",
                    @"F:\CD-RIP",
                    AudioStorageRootRole.Staging,
                    2)
            ],
            rows.Select(row => new AudioCatalogTrack(
                    row.DiscId,
                    row.DiscIndex,
                    row.DiscTitle,
                    row.TrackId ?? row.DiscId * 10,
                    1,
                    row.Title,
                    row.Genre ?? "Classical",
                    Composer: row.Category,
                    PerformedBy: row.PerformedBy,
                    Opus: row.Opus))
                .ToArray(),
            locations,
            files ?? []);

    private static FakeUserSettingsStore ScopeSettings(LibraryDataScope scope)
    {
        var state = new StoredUiState();
        LibraryDataScopeSettings.Store(state, scope);
        return new FakeUserSettingsStore(state);
    }

    private static AudioDiscLocationObservation ScopeLocation(string rootKey, int catalogDiscId) =>
        new(
            rootKey,
            $"Disc {catalogDiscId}",
            catalogDiscId,
            null,
            AudioFolderNamingFormat.TrailingHash,
            AudioLocationStatus.Known,
            catalogDiscId,
            DateTime.UtcNow,
            DateTime.UtcNow);

    private static AudioFileLocationObservation ScopeFile(
        AudioDiscLocationObservation location,
        string relativeFilePath,
        int physicalTrackIndex = 1) =>
        new(
            location,
            relativeFilePath,
            physicalTrackIndex,
            AudioLocationStatus.Known,
            DateTime.UtcNow,
            DateTime.UtcNow);

    private static LibraryViewRow Row(
        int discId,
        int discIndex,
        string title,
        string category,
        string? opus = null,
        string? conductor = null)
    {
        return new LibraryViewRow(
            discId,
            discId * 10,
            discIndex,
            title,
            category,
            null,
            title,
            opus,
            conductor,
            null,
            null,
            "baroque");
    }

    private static Disc ModernDisc(
        int discId,
        int discIndex,
        string discTitle,
        string? composer,
        string? performedBy)
    {
        var disc = new Disc
        {
            Id = discId,
            DiscIndex = discIndex,
            Title = discTitle
        };
        disc.Tracks.Add(new Track
        {
            Id = discId + 1,
            DiscId = discId,
            Genre = TrackGenre.HeavyMetal,
            Composer = composer ?? string.Empty,
            Title = $"{discTitle} Track",
            PerformedBy = performedBy
        });
        return disc;
    }

    private static IReadOnlyCollection<Disc> CreateCatalog()
    {
        var bach = new Disc
        {
            Id = 1,
            DiscIndex = 100,
            Title = "Bach Works",
            Label = "Archiv",
            FiledUnder = "Bach"
        };
        bach.Tracks.Add(new Track
        {
            Id = 11,
            DiscId = bach.Id,
            Genre = TrackGenre.Baroque,
            Composer = "Johann Sebastian Bach",
            Title = "Brandenburg Concerto"
        });
        bach.Tracks.Add(new Track
        {
            Id = 12,
            DiscId = bach.Id,
            Genre = TrackGenre.Classical,
            Composer = "Wolfgang Amadeus Mozart",
            Title = "Piano Sonata"
        });

        var blueAlbum = new Disc
        {
            Id = 2,
            DiscIndex = 200,
            Title = "Blue Album",
            Label = "Example Records"
        };
        blueAlbum.Tracks.Add(new Track
        {
            Id = 21,
            DiscId = blueAlbum.Id,
            Genre = TrackGenre.Modern,
            Title = "Blue Song",
            PerformedBy = "The Example Band"
        });

        return new[] { bach, blueAlbum };
    }

    private static AudioLocationPresentationService CreateAudioPresentationService(
        IAudioLocationSnapshot snapshot) =>
        new(
            snapshot,
            new StartupAudioScanService());

    private static IReadOnlyCollection<Disc> CreateNeoclassicalCatalog()
    {
        var disc = new Disc
        {
            Id = 3,
            DiscIndex = 300,
            Title = "Neoclassical Works"
        };
        disc.Tracks.Add(new Track
        {
            Id = 31,
            DiscId = disc.Id,
            Genre = TrackGenre.Neoclassical,
            Composer = "Example Composer",
            Title = "First Piece"
        });
        disc.Tracks.Add(new Track
        {
            Id = 32,
            DiscId = disc.Id,
            Genre = TrackGenre.Neoclassical,
            Composer = "Example Composer",
            Title = "Second Piece"
        });

        return new[] { disc };
    }

    private static IReadOnlyCollection<Disc> CreateSearchFieldCatalog()
    {
        var disc = new Disc
        {
            Id = 990001,
            DiscIndex = 770,
            Title = "Visible Disc",
            Label = "Linn",
            Quality = DiscQuality.Good,
            FiledUnder = "filed-token",
            NotesMarkdown = "disc-note-token"
        };
        disc.Tracks.Add(new Track
        {
            Id = 990002,
            DiscId = disc.Id,
            Genre = TrackGenre.Classical,
            Composer = "Johann Sebastian Bach",
            Opus = "BWV999",
            Title = "Cello Suite",
            Conductor = "Gardiner",
            Orchestra = "English Baroque Soloists",
            PerformedBy = "performed-token",
            NotesMarkdown = "track-note-token"
        });

        return new[] { disc };
    }

    private static Task WaitUntilAsync(Func<bool> condition) =>
        TestWait.UntilAsync(condition, timeout: TimeSpan.FromSeconds(2));

    private static async Task<IReadOnlyCollection<LibraryViewRow>> ToArrayAsync(
        IAsyncEnumerable<LibraryViewRow> rows)
    {
        var result = new List<LibraryViewRow>();

        await foreach (var row in rows)
        {
            result.Add(row);
        }

        return result.ToArray();
    }

    // Serves controlled detached catalog aggregates and tracks full-read attempts for cache assertions.
    private sealed class FakeDiscReader : IDiscReader
    {
        private readonly IReadOnlyCollection<Disc> discs;
        private int getDiscsWithTracksFailuresRemaining;

        public FakeDiscReader(IReadOnlyCollection<Disc> discs)
        {
            this.discs = discs;
        }

        public int GetDiscsWithTracksCallCount { get; private set; }

        public FakeDiscReader FailNextGetDiscsWithTracks()
        {
            getDiscsWithTracksFailuresRemaining++;
            return this;
        }

        public Task<bool> HasAnyAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(discs.Count > 0);
        }

        public Task<IReadOnlyCollection<Disc>> GetDiscsWithTracksAsync(
            string? genreFilter,
            CancellationToken cancellationToken = default)
        {
            GetDiscsWithTracksCallCount++;

            if (getDiscsWithTracksFailuresRemaining > 0)
            {
                getDiscsWithTracksFailuresRemaining--;
                return Task.FromException<IReadOnlyCollection<Disc>>(
                    new InvalidOperationException("Transient catalog load failure."));
            }

            return Task.FromResult(discs);
        }

        public Task<Disc?> GetDiscWithTracksByIdAsync(
            int discId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(discs.SingleOrDefault(disc => disc.Id == discId));
        }
    }

    // Provides lean Music index rows and counts when the query uses that source.
    private sealed class FakeLibraryViewRowSource : ILibraryViewRowSource
    {
        private readonly IReadOnlyCollection<CatalogTrackRow> streamRows;

        public FakeLibraryViewRowSource(IReadOnlyCollection<CatalogTrackRow> rows)
        {
            streamRows = rows;
        }

        public int StreamCallCount { get; private set; }

        public async IAsyncEnumerable<CatalogTrackRow> StreamIndexTrackRowsAsync(
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            StreamCallCount++;

            foreach (var row in streamRows)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return row;
            }

            await Task.CompletedTask;
        }
    }

    // Records when row publication yields so browser tests can verify UI scheduling order.
    private sealed class RecordingUiRenderScheduler : IUiRenderScheduler
    {
        private readonly Action onRender;
        private readonly Action onBackground;

        public RecordingUiRenderScheduler(Action onRender, Action onBackground)
        {
            this.onRender = onRender;
            this.onBackground = onBackground;
        }

        public Task YieldForRenderAsync()
        {
            onRender();
            return Task.CompletedTask;
        }

        public Task YieldForBackgroundAsync()
        {
            onBackground();
            return Task.CompletedTask;
        }
    }

    private static async IAsyncEnumerable<LibraryViewRow> WaitForRowsAsync(
        TaskCompletionSource started,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        started.TrySetResult();
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        yield break;
    }

    private static async IAsyncEnumerable<LibraryViewRow> RowsAsync(
        IEnumerable<LibraryViewRow> rows,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        foreach (var row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return row;
        }

        await Task.CompletedTask;
    }

    private static async IAsyncEnumerable<LibraryViewRow> WaitThenReturnRowsAsync(
        TaskCompletionSource started,
        TaskCompletionSource release,
        IEnumerable<LibraryViewRow> rows,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        started.TrySetResult();
        await release.Task.WaitAsync(cancellationToken);

        foreach (var row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return row;
        }
    }

    // Supplies configurable queries, rows, and deferred completion points for browser and startup tests.
    private sealed class FakeQueryService : ICadenzaQueryService
    {
        private readonly IReadOnlyCollection<LibraryViewRow> defaultRows;
        private readonly Dictionary<string, IReadOnlyCollection<LibraryViewRow>> rowsBySearch = new(StringComparer.OrdinalIgnoreCase);
        private Func<string?, CancellationToken, Task<IReadOnlyCollection<LibraryViewRow>>>? searchRowsOverride;
        private Func<string?, CancellationToken, IAsyncEnumerable<LibraryViewRow>>? streamRowsOverride;

        public FakeQueryService(IReadOnlyCollection<LibraryViewRow> defaultRows)
        {
            this.defaultRows = defaultRows;
        }

        public Action<string?>? BeforeStreamRows { get; set; }

        public Func<LibraryDataScope, CultureInfo?, CancellationToken, Task<MusicIndexRows?>>? LoadMusicIndex { get; init; }

        public int StreamRowsCallCount { get; private set; }

        public int PreloadCatalogCallCount { get; private set; }

        public FakeQueryService WithSearchRows(string searchText, IEnumerable<LibraryViewRow> rows)
        {
            rowsBySearch[searchText] = rows.ToArray();
            return this;
        }

        public FakeQueryService WithSearchRowsOverride(
            Func<string?, CancellationToken, Task<IReadOnlyCollection<LibraryViewRow>>> searchRows)
        {
            searchRowsOverride = searchRows;
            return this;
        }

        public FakeQueryService WithStreamRowsOverride(
            Func<string?, CancellationToken, IAsyncEnumerable<LibraryViewRow>> streamRows)
        {
            streamRowsOverride = streamRows;
            return this;
        }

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
            if (searchRowsOverride is not null)
            {
                return searchRowsOverride(searchText, cancellationToken);
            }

            return Task.FromResult(GetRows(searchText));
        }

        public async IAsyncEnumerable<LibraryViewRow> StreamRowsAsync(
            string? searchText,
            LibraryViewMode viewMode,
            string viewName,
            string? genreFilter,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            StreamRowsCallCount++;
            BeforeStreamRows?.Invoke(searchText);

            if (streamRowsOverride is not null)
            {
                await foreach (var row in streamRowsOverride(searchText, cancellationToken)
                    .WithCancellation(cancellationToken))
                {
                    yield return row;
                }

                yield break;
            }

            foreach (var row in GetRows(searchText))
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return row;
            }

            await Task.CompletedTask;
        }

        public Task PreloadCatalogAsync(CancellationToken cancellationToken = default)
        {
            PreloadCatalogCallCount++;
            return Task.CompletedTask;
        }

        public Task<MusicIndexRows?> TryLoadMusicIndexAsync(
            string? searchText, LibraryViewMode viewMode, string viewName, string? genreFilter,
            LibraryDataScope scope, CultureInfo? orderCulture, CancellationToken cancellationToken = default) =>
            viewName == "index" && genreFilter is null && string.IsNullOrWhiteSpace(searchText) && LoadMusicIndex is not null
                ? LoadMusicIndex(scope, orderCulture, cancellationToken)
                : Task.FromResult<MusicIndexRows?>(null);

        public void InvalidateCatalog()
        {
        }

        private IReadOnlyCollection<LibraryViewRow> GetRows(string? searchText)
        {
            return !string.IsNullOrWhiteSpace(searchText)
                && rowsBySearch.TryGetValue(searchText.Trim(), out var rows)
                    ? rows
                    : defaultRows;
        }
    }

    // Provides fixture drafts that let the browser invoke editor workflows without touching persistence.
    private sealed class FakeEditingService : ICadenzaEditingService
    {
        public FakeEditingService(DiscEditorModel disc)
        {
            Disc = disc;
        }

        public DiscEditorModel Disc { get; }

        public Task<DiscEditorModel?> GetDiscForEditingAsync(
            int discId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult<DiscEditorModel?>(Disc.Id == discId ? Disc : null);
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
            return Task.FromResult(new SavedTrackIdentity(discId, track.Id));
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
            return Task.FromResult(new SavedTrackIdentity(discId, track.Id));
        }

        public Task<SavedTrackIdentity> UpdateDiscAndTrackAsync(
            DiscEditorModel disc,
            TrackEditorModel track,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new SavedTrackIdentity(disc.Id, track.Id));
        }

        public Task<TrackSelectionEditResult> UpdateTrackSelectionAsync(
            TrackSelectionEditModel edit,
            CancellationToken cancellationToken = default)
        {
            var firstTrackId = edit.TrackIds.FirstOrDefault();
            return Task.FromResult(new TrackSelectionEditResult(
                edit.TrackIds.Count,
                firstTrackId == 0 ? null : Disc.Id,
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
    }

    // Records snapshot refresh and its prerequisite condition during restored-view startup.
    private sealed class StartupAudioSnapshot : IAudioLocationSnapshot
    {
        private readonly Func<bool> priorityCondition;

        public StartupAudioSnapshot(Func<bool> priorityCondition)
        {
            this.priorityCondition = priorityCondition;
            Current = new AudioLocationSnapshotState(
                DateTime.UtcNow,
                [
                    new AudioStorageRoot(
                        "NeoclassicalMusic",
                        "MUSIC",
                        @"F:\MUSIC\NEOCLASSICAL",
                        AudioStorageRootRole.Curated,
                        0)
                ],
                [],
                [],
                []);
        }

        public AudioLocationSnapshotState Current { get; private set; }
        public int RefreshCount { get; private set; }
        public bool PriorityConditionWasTrue { get; private set; }
        public event EventHandler<AudioLocationSnapshotPublishedEventArgs>? Published;

        public Task RefreshAsync(CancellationToken cancellationToken = default)
        {
            RefreshCount++;
            PriorityConditionWasTrue = priorityCondition();
            Current = Current with { Version = Current.Version + 1 };
            Published?.Invoke(this, new AudioLocationSnapshotPublishedEventArgs(Current));
            return Task.CompletedTask;
        }
    }

    // Pauses one snapshot load so tests can verify which browse actions remain usable while it is pending.
    private sealed class BlockingAudioSnapshot : IAudioLocationSnapshot
    {
        private readonly TaskCompletionSource started =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource release =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public BlockingAudioSnapshot()
        {
            var location = new AudioDiscLocationObservation(
                "NeoclassicalMusic",
                @"Test\Test disc #0001",
                1,
                null,
                AudioFolderNamingFormat.TrailingHash,
                AudioLocationStatus.Known,
                1,
                DateTime.UtcNow,
                DateTime.UtcNow);
            Current = new AudioLocationSnapshotState(
                DateTime.UtcNow,
                [
                    new AudioStorageRoot(
                        "NeoclassicalMusic",
                        "MUSIC",
                        @"F:\MUSIC\NEOCLASSICAL",
                        AudioStorageRootRole.Curated,
                        0)
                ],
                [],
                [location],
                [
                    new AudioFileLocationObservation(
                        location,
                        "01 - Test.flac",
                        1,
                        AudioLocationStatus.Known,
                        DateTime.UtcNow,
                        DateTime.UtcNow)
                ]);
        }

        public AudioLocationSnapshotState Current { get; private set; }
        public Task Started => started.Task;
        public event EventHandler<AudioLocationSnapshotPublishedEventArgs>? Published;

        public async Task RefreshAsync(CancellationToken cancellationToken = default)
        {
            started.TrySetResult();
            await release.Task.WaitAsync(cancellationToken);
            Current = Current with { Version = Current.Version + 1 };
            Published?.Invoke(this, new AudioLocationSnapshotPublishedEventArgs(Current));
        }

        // Lets the waiting snapshot refresh finish after the test has observed the pending state.
        public void Release() => release.TrySetResult();
    }

    // Supplies replaceable committed snapshots for checking scope membership and persistent errors.
    private sealed class FixedAudioSnapshot : IAudioLocationSnapshot
    {
        private readonly AudioLocationSnapshotState? firstRefresh;
        private int refreshCount;

        public FixedAudioSnapshot(AudioLocationSnapshotState current, AudioLocationSnapshotState? firstRefresh = null)
        {
            Current = current;
            this.firstRefresh = firstRefresh;
        }

        public AudioLocationSnapshotState Current { get; private set; }
        public int RefreshCount => Volatile.Read(ref refreshCount);
        public event EventHandler<AudioLocationSnapshotPublishedEventArgs>? Published;

        public Task RefreshAsync(CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref refreshCount);
            Publish(Current.Version == 0 ? firstRefresh ?? Current : Current);
            return Task.CompletedTask;
        }

        public void Publish(AudioLocationSnapshotState state)
        {
            Current = state with { Version = Current.Version + 1 };
            Published?.Invoke(this, new AudioLocationSnapshotPublishedEventArgs(Current));
        }
    }

    // Captures physical file targets requested by catalog playback.
    private sealed class RecordingAudioPlayer : IExternalAudioPlayerService
    {
        public List<string> Files { get; } = [];

        public Task<AudioPlaybackResult> PlayFileAsync(
            string filePath,
            CancellationToken cancellationToken = default)
        {
            Files.Add(filePath);
            return Task.FromResult(AudioPlaybackResult.Success("Handed the physical file to Windows"));
        }
    }

    // Captures the selected physical location requested by file-manager actions.
    private sealed class RecordingPathRevealService : IPathRevealService
    {
        public List<PathRevealTarget> Targets { get; } = [];

        public Task<PathRevealResult> RevealAsync(
            PathRevealTarget target,
            CancellationToken cancellationToken = default)
        {
            Targets.Add(target);
            return Task.FromResult(PathRevealResult.Success("Opened the disc folder"));
        }
    }

    // Offers the startup reporting path a deterministic scan result without filesystem work.
    private sealed class StartupAudioScanService : IAudioLocationScanService
    {
        public Task<AudioLocationScanResult> ScanAsync(
            AudioLocationScanRequest request,
            CancellationToken cancellationToken = default,
            IProgress<AudioLocationScanProgress>? progress = null,
            AudioLocationSnapshotRefreshMode snapshotRefreshMode =
                AudioLocationSnapshotRefreshMode.AfterScan,
            bool waitForAvailability = false) =>
            Task.FromResult(new AudioLocationScanResult(
                request.RootKey,
                DateTime.UtcNow,
                DateTime.UtcNow,
                true,
                [],
                [],
                []));
    }

    // Carries chosen fixture preferences for initial view and tier restoration.
    // Supplies the committed management result independently of the filepath publication pipeline.
    private sealed class SavedGenreManagementActions(Func<GenreManagementResult> readResult) : IGenreManagementActions
    {
        public Task<GenreManagementResult?> ShowManageGenresAsync() => Task.FromResult<GenreManagementResult?>(readResult());
    }

    private sealed class FakeUserSettingsStore : IUserSettingsStore
    {
        private readonly StoredUiState? state;

        public FakeUserSettingsStore(StoredUiState? state = null)
        {
            this.state = state;
        }

        public Dictionary<string, Dictionary<string, DataGridLength>> LoadColumnWidths()
        {
            return new Dictionary<string, Dictionary<string, DataGridLength>>();
        }

        public void SaveColumnWidths(Dictionary<string, Dictionary<string, DataGridLength>> columnWidths)
        {
        }

        public StoredUiState? LoadUiState()
        {
            return state;
        }

        public void SaveUiState(StoredUiState state)
        {
        }
    }
}
