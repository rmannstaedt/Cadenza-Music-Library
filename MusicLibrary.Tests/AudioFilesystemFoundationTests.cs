using FluentAssertions;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Application.Services;
using MusicLibrary.Infrastructure.Filesystem;

namespace MusicLibrary.Tests;

public sealed class AudioTrackFileNameParserTests
{
    private readonly AudioTrackFileNameParser parser = new();

    [Theory]
    [InlineData("01 - First movement.flac", 1)]
    [InlineData("123 - Þú ert jörðin.FLAC", 123)]
    public void Parses_anchored_track_prefix(string fileName, int expected)
    {
        parser.TryParseTrackIndex(fileName, out var actual).Should().BeTrue();
        actual.Should().Be(expected);
    }

    [Theory]
    [InlineData("1 - title.flac")]
    [InlineData("01-title.flac")]
    [InlineData("notes 01 - title.flac")]
    [InlineData("01 - title.mp3")]
    public void Rejects_non_contract_names(string fileName)
    {
        parser.TryParseTrackIndex(fileName, out _).Should().BeFalse();
    }
}

public sealed class WindowsAudioFilesystemReaderTests
{
    [Fact]
    public async Task Root_scan_finds_mixed_folder_formats_and_uses_nearest_disc_ancestor()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var rootPath = CreateTemporaryDirectory();

        try
        {
            var leading = Directory.CreateDirectory(Path.Combine(rootPath, "0106a Dvořák collection"));
            var nested = Directory.CreateDirectory(Path.Combine(
                leading.FullName,
                "disc 2",
                "Incidental music #0207"));
            var leadingTrack = Path.Combine(leading.FullName, "01 - Quartet.flac");
            var nestedTrack = Path.Combine(nested.FullName, "02 - Suite.flac");
            await File.WriteAllTextAsync(leadingTrack, "leading", cancellationToken);
            await File.WriteAllTextAsync(nestedTrack, "nested", cancellationToken);

            var result = await CreateReader().ScanAsync(
                CreateRoot(rootPath),
                new AudioLocationScanRequest("test", AudioLocationScanScope.Root, []),
                cancellationToken);

            result.RootEnumerationSucceeded.Should().BeTrue();
            result.DiscLocations.Select(location => location.ObservedDiscIndex)
                .Should().BeEquivalentTo([106, 207]);
            result.TrackLocations.Should().ContainSingle(location =>
                location.ObservedTrackIndex == 1
                && location.DiscLocation.ObservedDiscIndex == 106);
            result.TrackLocations.Should().ContainSingle(location =>
                location.ObservedTrackIndex == 2
                && location.DiscLocation.ObservedDiscIndex == 207);
            (await File.ReadAllTextAsync(leadingTrack, cancellationToken)).Should().Be("leading");
            (await File.ReadAllTextAsync(nestedTrack, cancellationToken)).Should().Be("nested");
        }
        finally
        {
            Directory.Delete(rootPath, recursive: true);
        }
    }

    [Fact]
    public async Task Selected_scan_returns_only_requested_track_identity()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var rootPath = CreateTemporaryDirectory();

        try
        {
            var disc = Directory.CreateDirectory(Path.Combine(rootPath, "Unicode title #0042b"));
            await File.WriteAllTextAsync(
                Path.Combine(disc.FullName, "01 - First.flac"), "1", cancellationToken);
            await File.WriteAllTextAsync(
                Path.Combine(disc.FullName, "02 - Second.flac"), "2", cancellationToken);

            var result = await CreateReader().ScanAsync(
                CreateRoot(rootPath),
                new AudioLocationScanRequest(
                    "test",
                    AudioLocationScanScope.Selected,
                    [new AudioCatalogTrackIdentity(7, 42, 8, 2)]),
                cancellationToken);

            result.TrackLocations.Should().ContainSingle()
                .Which.ObservedTrackIndex.Should().Be(2);
        }
        finally
        {
            Directory.Delete(rootPath, recursive: true);
        }
    }

    [Fact]
    public async Task Duplicate_track_indexes_are_reported_as_ambiguous()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var rootPath = CreateTemporaryDirectory();

        try
        {
            var disc = Directory.CreateDirectory(Path.Combine(rootPath, "0012 Duplicate tracks"));
            await File.WriteAllTextAsync(
                Path.Combine(disc.FullName, "01 - First.flac"), "1", cancellationToken);
            await File.WriteAllTextAsync(
                Path.Combine(disc.FullName, "01 - Alternate.flac"), "2", cancellationToken);

            var result = await CreateReader().ScanAsync(
                CreateRoot(rootPath),
                new AudioLocationScanRequest("test", AudioLocationScanScope.Root, []),
                cancellationToken);

            result.TrackLocations.Should().OnlyContain(
                location => location.Status == AudioLocationStatus.Ambiguous);
            result.Issues.Should().ContainSingle(issue => issue.Code == "ambiguous-track-index");
        }
        finally
        {
            Directory.Delete(rootPath, recursive: true);
        }
    }

    [Fact]
    public async Task Missing_root_is_reported_without_throwing()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var rootPath = Path.Combine(Path.GetTempPath(), $"MusicLibrary-Missing-{Guid.NewGuid():N}");

        var result = await CreateReader().ScanAsync(
            CreateRoot(rootPath),
            new AudioLocationScanRequest("test", AudioLocationScanScope.Root, []),
            cancellationToken);

        result.RootEnumerationSucceeded.Should().BeFalse();
        result.Issues.Should().ContainSingle(issue =>
            issue.Status == AudioLocationStatus.UnavailableRoot);
    }

    private static WindowsAudioFilesystemReader CreateReader() =>
        new(new AudioFolderNameParser(), new AudioTrackFileNameParser());

    private static AudioStorageRoot CreateRoot(string path) =>
        new("test", "Test", path, AudioStorageRootRole.Curated, 0);

    private static string CreateTemporaryDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), $"MusicLibrary-AudioScan-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }
}

public sealed class AudioLocationSnapshotTests
{
    [Fact]
    public async Task Refresh_replaces_the_complete_snapshot_after_repository_load()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var first = CreateState("first");
        var second = CreateState("second");
        var repository = new FakeAudioFileLocationRepository(first, second);
        var snapshot = new AudioLocationSnapshot(repository);

        snapshot.Current.Should().BeSameAs(AudioLocationSnapshotState.Empty);

        await snapshot.RefreshAsync(cancellationToken);
        snapshot.Current.Should().BeSameAs(first);

        await snapshot.RefreshAsync(cancellationToken);
        snapshot.Current.Should().BeSameAs(second);
        repository.LoadCount.Should().Be(2);
    }

    [Fact]
    public async Task Scan_service_reconciles_then_refreshes_the_shared_snapshot()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var initial = CreateState("test");
        var refreshed = CreateState("refreshed");
        var repository = new FakeAudioFileLocationRepository(initial, refreshed);
        var snapshot = new AudioLocationSnapshot(repository);
        await snapshot.RefreshAsync(cancellationToken);
        var expected = new AudioLocationScanResult(
            "test",
            DateTime.UtcNow,
            DateTime.UtcNow,
            true,
            [],
            [],
            []);
        var reader = new FakeAudioFilesystemReader(expected);
        var service = new AudioLocationScanService(reader, repository, snapshot);
        var request = new AudioLocationScanRequest("test", AudioLocationScanScope.Root, []);

        var actual = await service.ScanAsync(request, cancellationToken);

        actual.Should().BeSameAs(expected);
        repository.ReconciledRequest.Should().BeSameAs(request);
        snapshot.Current.Should().BeSameAs(refreshed);
    }

    [Fact]
    public async Task Failed_refresh_keeps_the_last_committed_snapshot_visible()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var committed = CreateState("committed");
        var repository = new FakeAudioFileLocationRepository(committed);
        var snapshot = new AudioLocationSnapshot(repository);
        await snapshot.RefreshAsync(cancellationToken);
        repository.FailNextLoad = true;

        var action = () => snapshot.RefreshAsync(cancellationToken);

        await action.Should().ThrowAsync<InvalidOperationException>();
        snapshot.Current.Should().BeSameAs(committed);
    }

    private static AudioLocationSnapshotState CreateState(string key) =>
        new(
            DateTime.UtcNow,
            [new AudioStorageRoot(key, key, @"C:\Audio", AudioStorageRootRole.Curated, 0)],
            [],
            [],
            []);

    private sealed class FakeAudioFileLocationRepository : IAudioFileLocationRepository
    {
        private readonly Queue<AudioLocationSnapshotState> states;

        public FakeAudioFileLocationRepository(params AudioLocationSnapshotState[] states)
        {
            this.states = new Queue<AudioLocationSnapshotState>(states);
        }

        public int LoadCount { get; private set; }
        public AudioLocationScanRequest? ReconciledRequest { get; private set; }
        public bool FailNextLoad { get; set; }

        public Task<AudioLocationSnapshotState> LoadSnapshotAsync(
            CancellationToken cancellationToken = default)
        {
            LoadCount++;
            if (FailNextLoad)
            {
                FailNextLoad = false;
                throw new InvalidOperationException("load failed");
            }

            return Task.FromResult(states.Dequeue());
        }

        public Task ReconcileScanAsync(
            AudioLocationScanRequest request,
            AudioLocationScanResult result,
            CancellationToken cancellationToken = default)
        {
            ReconciledRequest = request;
            return Task.CompletedTask;
        }

        public Task SetPreferredTrackLocationAsync(
            int trackId,
            string rootKey,
            string discRelativeFolderPath,
            string relativeFilePath,
            CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakeAudioFilesystemReader : IAudioFilesystemReader
    {
        private readonly AudioLocationScanResult result;

        public FakeAudioFilesystemReader(AudioLocationScanResult result)
        {
            this.result = result;
        }

        public Task<AudioLocationScanResult> ScanAsync(
            AudioStorageRoot root,
            AudioLocationScanRequest request,
            CancellationToken cancellationToken = default,
            IProgress<AudioLocationScanProgress>? progress = null) => Task.FromResult(result);
    }
}
