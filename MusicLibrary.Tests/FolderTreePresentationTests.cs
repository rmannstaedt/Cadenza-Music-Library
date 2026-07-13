using FluentAssertions;
using System.Windows.Controls;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;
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
    public void Workspace_projects_root_and_unknown_rows_without_scanning_and_preserves_pane_on_detach()
    {
        var fixture = CreateFixture();
        var workspace = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);

        workspace.AllPanes.Select(pane => pane.Header)
            .Should().Equal("CD-RIP", "MUSIC", "LESS GOOD", "Unknown");
        workspace.AllPanes.Single(pane => pane.Header == "MUSIC").Rows
            .Should().ContainSingle(row => row.TrackId == 1001 && row.Status == "known");
        workspace.AllPanes.Single(pane => pane.IsUnknown).Rows
            .Should().ContainSingle(row => row.TrackId == 1002 && row.Status == "unknown");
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
            .Should().Equal("CD-RIP", "MUSIC", "LESS GOOD", "Unknown");
        workspace.SelectedPane.Should().BeSameAs(musicPane);
    }

    [Fact]
    public void Display_resolution_uses_preferred_pair_but_preserves_occurrence_context_and_conflict_warning()
    {
        var fixture = CreateFixture(includeConflict: true);
        var locations = fixture.Snapshot.Current.TrackLocations
            .Where(location => location.CatalogTrackId == 1001)
            .ToArray();

        var preferred = fixture.Service.ResolveDisplayPair([1001]);
        var occurrence = fixture.Service.ResolveDisplayPair([1001], locations.Single(location => !location.IsPreferred));

        preferred.DiscFilePath.Should().Be(@"F:\MUSIC\NEOCLASSICAL\First #0100");
        preferred.TrackSubpath.Should().Be("01 - First.flac");
        preferred.HasConflict.Should().BeTrue();
        occurrence.DiscFilePath.Should().Be(@"F:\CD-RIP\NEOCLASSICAL\0100 First");
        occurrence.HasConflict.Should().BeTrue();
        fixture.ScanService.ScanCount.Should().Be(0);
    }

    [Fact]
    public async Task Explicit_refresh_command_scans_only_when_invoked()
    {
        var fixture = CreateFixture();
        var workspace = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);
        var pane = workspace.AllPanes.Single(candidate => candidate.Header == "MUSIC");

        fixture.ScanService.ScanCount.Should().Be(0);
        pane.RefreshCurrentTabCommand.Execute(null);
        await WaitUntilAsync(() => !pane.IsRefreshing);

        fixture.ScanService.ScanCount.Should().Be(1);
        fixture.ScanService.Requests.Should().ContainSingle(request =>
            request.RootKey == "NeoclassicalMusic"
            && request.Scope == AudioLocationScanScope.Root);
    }

    [Fact]
    public async Task Successful_shared_refresh_reprojects_every_visible_folder_tree_pane()
    {
        var fixture = CreateFixture();
        var workspace = new FolderTreeWorkspaceViewModel(fixture.Service, fixture.Settings);
        var original = fixture.Snapshot.Current.TrackLocations.Single();
        fixture.Snapshot.Current = fixture.Snapshot.Current with
        {
            TrackLocations =
            [
                original with { RelativeFilePath = "01 - Renamed.flac" }
            ]
        };

        await fixture.Service.RefreshAsync(
            fixture.Snapshot.Current.CatalogTracks.Where(track => track.TrackId == 1001).ToArray(),
            ["NeoclassicalMusic"],
            AudioLocationScanScope.Selected,
            cancellationToken: TestContext.Current.CancellationToken);

        workspace.AllPanes.Single(pane => pane.Header == "MUSIC").Rows
            .Should().ContainSingle(row => row.FilePath == "01 - Renamed.flac");
    }

    private static Fixture CreateFixture(bool includeConflict = false)
    {
        var roots = new[]
        {
            new AudioStorageRoot("NeoclassicalCdRip", "CD-RIP", @"F:\CD-RIP\NEOCLASSICAL", AudioStorageRootRole.Staging, 2),
            new AudioStorageRoot("NeoclassicalMusic", "MUSIC", @"F:\MUSIC\NEOCLASSICAL", AudioStorageRootRole.Curated, 0),
            new AudioStorageRoot("NeoclassicalMusicLessGood", "LESS GOOD", @"F:\MUSIC - LESS GOOD\NEOCLASSICAL", AudioStorageRootRole.Secondary, 1)
        };
        var catalogTracks = new[]
        {
            new AudioCatalogTrack(10, 100, "First disc", 1001, 1, "First track", "Neoclassical"),
            new AudioCatalogTrack(20, 200, "Unknown disc", 1002, 1, "Unknown track", "Neoclassical")
        };
        var musicDisc = new AudioDiscLocationObservation(
            "NeoclassicalMusic", "First #0100", 100, null,
            AudioFolderNamingFormat.TrailingHash, AudioLocationStatus.Known, 10,
            DateTime.UtcNow, DateTime.UtcNow);
        var trackLocations = new List<AudioTrackLocationObservation>
        {
            new(
                musicDisc,
                "01 - First.flac",
                1,
                includeConflict ? AudioLocationStatus.Conflict : AudioLocationStatus.Known,
                1001,
                true,
                DateTime.UtcNow,
                DateTime.UtcNow)
        };
        var discLocations = new List<AudioDiscLocationObservation> { musicDisc };

        if (includeConflict)
        {
            var stagingDisc = new AudioDiscLocationObservation(
                "NeoclassicalCdRip", "0100 First", 100, null,
                AudioFolderNamingFormat.Leading, AudioLocationStatus.Known, 10,
                DateTime.UtcNow, DateTime.UtcNow);
            discLocations.Add(stagingDisc);
            trackLocations.Add(new AudioTrackLocationObservation(
                stagingDisc, "01 - First.flac", 1, AudioLocationStatus.Conflict,
                1001, false, DateTime.UtcNow, DateTime.UtcNow));
        }

        var state = new AudioLocationSnapshotState(
            DateTime.UtcNow,
            roots,
            catalogTracks,
            discLocations,
            trackLocations);
        var snapshot = new FakeSnapshot(state);
        var scanService = new FakeScanService();
        var repository = new FakeRepository(snapshot);
        var service = new AudioLocationPresentationService(
            snapshot,
            scanService,
            repository,
            new FakePreferencePrompt());
        return new Fixture(service, snapshot, scanService, new FakeUserSettingsStore());
    }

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
        public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakeScanService : IAudioLocationScanService
    {
        public int ScanCount { get; private set; }
        public List<AudioLocationScanRequest> Requests { get; } = [];

        public Task<AudioLocationScanResult> ScanAsync(
            AudioLocationScanRequest request,
            CancellationToken cancellationToken = default,
            IProgress<AudioLocationScanProgress>? progress = null)
        {
            ScanCount++;
            Requests.Add(request);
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

        public Task SetPreferredTrackLocationAsync(
            int trackId,
            string rootKey,
            string discRelativeFolderPath,
            string relativeFilePath,
            CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakePreferencePrompt : IAudioLocationPreferencePrompt
    {
        public Task<AudioTrackLocationObservation?> SelectPreferredAsync(
            AudioCatalogTrack track,
            IReadOnlyCollection<AudioTrackLocationObservation> candidates,
            CancellationToken cancellationToken = default) => Task.FromResult<AudioTrackLocationObservation?>(null);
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
