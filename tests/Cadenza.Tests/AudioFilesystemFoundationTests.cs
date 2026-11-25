using FluentAssertions;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Services;
using Cadenza.Infrastructure.Filesystem;

namespace Cadenza.Tests;

// Checks that supported filename prefixes produce the physical index used by the scanner.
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

// Proves scan scope and file-to-folder ownership against real temporary Windows directories.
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
            result.AudioFileLocations.Should().ContainSingle(location =>
                location.PhysicalTrackIndex == 1
                && location.DiscLocation.ObservedDiscIndex == 106);
            result.AudioFileLocations.Should().ContainSingle(location =>
                location.PhysicalTrackIndex == 2
                && location.DiscLocation.ObservedDiscIndex == 207);
            (await File.ReadAllTextAsync(leadingTrack, cancellationToken)).Should().Be("leading");
            (await File.ReadAllTextAsync(nestedTrack, cancellationToken)).Should().Be("nested");
        }
        finally
        {
            Directory.Delete(rootPath, recursive: true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Selected_scan_returns_files_for_requested_discs_through_nested_folders(bool includeNestedDisc)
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
            var nested = Directory.CreateDirectory(Path.Combine(disc.FullName, "0043 Another disc"));
            await File.WriteAllTextAsync(
                Path.Combine(nested.FullName, "03 - Nested.flac"), "3", cancellationToken);

            var selected = new List<AudioCatalogDiscIdentity> { new(7, 42) };
            if (includeNestedDisc)
            {
                selected.Add(new AudioCatalogDiscIdentity(8, 43));
            }

            var result = await CreateReader().ScanAsync(
                CreateRoot(rootPath),
                new AudioLocationScanRequest(
                    "test",
                    AudioLocationScanScope.Selected,
                    selected),
                cancellationToken);

            result.AudioFileLocations.Select(location => (location.DiscLocation.ObservedDiscIndex, location.PhysicalTrackIndex))
                .Should().BeEquivalentTo(includeNestedDisc
                    ? new (int, int?)[] { (42, 1), (42, 2), (43, 3) }
                    : [(42, 1), (42, 2)]);
        }
        finally
        {
            Directory.Delete(rootPath, recursive: true);
        }
    }

    [Fact]
    public async Task Duplicate_physical_track_indexes_are_retained_as_distinct_disc_files()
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

            result.AudioFileLocations.Should().HaveCount(2)
                .And.OnlyContain(location =>
                    location.PhysicalTrackIndex == 1
                    && location.Status == AudioLocationStatus.Known);
            result.Issues.Should().BeEmpty();
        }
        finally
        {
            Directory.Delete(rootPath, recursive: true);
        }
    }

    [Fact]
    public async Task Unnumbered_flac_is_retained_as_part_of_the_disc_inventory()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var rootPath = CreateTemporaryDirectory();

        try
        {
            var disc = Directory.CreateDirectory(Path.Combine(rootPath, "0012 Unnumbered track"));
            await File.WriteAllTextAsync(
                Path.Combine(disc.FullName, "Prelude.flac"), "audio", cancellationToken);

            var result = await CreateReader().ScanAsync(
                CreateRoot(rootPath),
                new AudioLocationScanRequest("test", AudioLocationScanScope.Root, []),
                cancellationToken);

            var location = result.AudioFileLocations.Should().ContainSingle().Which;
            location.PhysicalTrackIndex.Should().BeNull();
            location.RelativeFilePath.Should().Be("Prelude.flac");
            location.Status.Should().Be(AudioLocationStatus.Known);
        }
        finally
        {
            Directory.Delete(rootPath, recursive: true);
        }
    }

    [Fact]
    public async Task Source_named_incoming_uses_normal_discovery_and_respects_nested_ownership()
    {
        var token = TestContext.Current.CancellationToken;
        var storage = new DirectoryInfo(CreateTemporaryDirectory());
        try
        {
            var incoming = storage.CreateSubdirectory("-incoming-");
            var numbered = incoming.CreateSubdirectory("0012 Normal disc");
            var ambiguous = numbered.CreateSubdirectory("0013 Ambiguous #0014");
            var child = incoming.CreateSubdirectory("Owned separately");
            await File.WriteAllTextAsync(Path.Combine(incoming.FullName, "Loose.FLAC"), "", token);
            await File.WriteAllTextAsync(Path.Combine(numbered.FullName, "Prelude.flac"), "", token);
            await File.WriteAllTextAsync(Path.Combine(ambiguous.FullName, "Ambiguous.flac"), "", token);
            await File.WriteAllTextAsync(Path.Combine(child.FullName, "Other source.flac"), "", token);
            var root = CreateRoot(incoming.FullName) with { NestedSourcePaths = [child.FullName] };

            var reader = CreateReader();
            var full = await reader.ScanAsync(root, new AudioLocationScanRequest(root.Key, AudioLocationScanScope.Root, []), token);
            full.RootEnumerationSucceeded.Should().BeTrue();
            full.AudioFileLocations.Should().ContainSingle(file =>
                file.DiscLocation.ObservedDiscIndex == 12 && file.RelativeFilePath == "Prelude.flac");
            full.LooseAudioFilePaths.Should().BeEquivalentTo(
                "Loose.FLAC", @"0012 Normal disc\0013 Ambiguous #0014\Ambiguous.flac");
            full.Issues.Should().ContainSingle(issue => issue.Code == "ambiguous-folder-identity");

            var selected = await reader.ScanAsync(root,
                new AudioLocationScanRequest(root.Key, AudioLocationScanScope.Selected, [new AudioCatalogDiscIdentity(1, 12)]), token);
            selected.AudioFileLocations.Should().ContainSingle(file => file.RelativeFilePath == "Prelude.flac");
            selected.LooseAudioFilePaths.Should().BeEmpty();
        }
        finally
        {
            storage.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Missing_category_directory_under_available_storage_is_an_empty_success()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var storagePath = CreateTemporaryDirectory();
        var rootPath = Path.Combine(storagePath, "NEOCLASSICAL");

        try
        {
            var result = await CreateReader().ScanAsync(
                CreateRoot(rootPath) with { LegacyFolderName = "NEOCLASSICAL" },
                new AudioLocationScanRequest("test", AudioLocationScanScope.Root, []),
                cancellationToken);

            result.RootEnumerationSucceeded.Should().BeTrue();
            result.DiscLocations.Should().BeEmpty();
            result.AudioFileLocations.Should().BeEmpty();
            result.Issues.Should().BeEmpty();
            Directory.Exists(rootPath).Should().BeFalse("scanning remains read-only");

            var explicitSource = await CreateReader().ScanAsync(
                CreateRoot(rootPath), new AudioLocationScanRequest("test", AudioLocationScanScope.Root, []), cancellationToken);
            explicitSource.RootEnumerationSucceeded.Should().BeFalse();
            explicitSource.Issues.Should().ContainSingle(issue => issue.Status == AudioLocationStatus.UnavailableRoot);
        }
        finally
        {
            Directory.Delete(storagePath, recursive: true);
        }
    }

    [Fact]
    public async Task Missing_storage_location_is_reported_without_throwing()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var missingStoragePath = Path.Combine(
            Path.GetTempPath(),
            $"Cadenza-Missing-{Guid.NewGuid():N}");
        var rootPath = Path.Combine(missingStoragePath, "NEOCLASSICAL");

        var result = await CreateReader().ScanAsync(
            CreateRoot(rootPath),
            new AudioLocationScanRequest("test", AudioLocationScanScope.Root, []),
            cancellationToken);

        result.RootEnumerationSucceeded.Should().BeFalse();
        result.Issues.Should().ContainSingle(issue =>
            issue.Status == AudioLocationStatus.UnavailableRoot);
        Directory.Exists(missingStoragePath).Should().BeFalse("scanning remains read-only");
    }

    private static WindowsAudioFilesystemReader CreateReader() =>
        new(new AudioFolderNameParser(), new AudioTrackFileNameParser());

    private static AudioStorageRoot CreateRoot(string path) =>
        new("test", "Test", path, AudioStorageRootRole.Curated, 0);

    private static string CreateTemporaryDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), $"Cadenza-AudioScan-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }
}

// Checks that scans reconcile before publication and a failed read preserves the last committed snapshot.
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
        snapshot.Current.Should().Be(first with { Version = 1 });

        await snapshot.RefreshAsync(cancellationToken);
        snapshot.Current.Should().Be(second with { Version = 2 });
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
        var service = new AudioLocationScanService(reader, repository, snapshot, TestAudioLocationOperationAdmission.Instance);
        var request = new AudioLocationScanRequest("test", AudioLocationScanScope.Root, []);

        var actual = await service.ScanAsync(request, cancellationToken);

        actual.Should().BeSameAs(expected);
        repository.ReconciledRequest.Should().BeSameAs(request);
        snapshot.Current.Should().Be(refreshed with { Version = 2 });
    }

    [Fact]
    public async Task Scan_service_can_defer_snapshot_refresh_for_batch_orchestration()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var initial = CreateState("test");
        var repository = new FakeAudioFileLocationRepository(initial);
        var snapshot = new AudioLocationSnapshot(repository);
        await snapshot.RefreshAsync(cancellationToken);
        var published = snapshot.Current;
        var expected = new AudioLocationScanResult(
            "test",
            DateTime.UtcNow,
            DateTime.UtcNow,
            true,
            [],
            [],
            []);
        var reader = new FakeAudioFilesystemReader(expected);
        var service = new AudioLocationScanService(reader, repository, snapshot, TestAudioLocationOperationAdmission.Instance);
        var request = new AudioLocationScanRequest("test", AudioLocationScanScope.Root, []);

        var actual = await service.ScanAsync(
            request,
            cancellationToken,
            snapshotRefreshMode: AudioLocationSnapshotRefreshMode.Deferred);

        actual.Should().BeSameAs(expected);
        repository.ReconciledRequest.Should().BeSameAs(request);
        repository.LoadCount.Should().Be(1);
        snapshot.Current.Should().BeSameAs(published);
    }

    [Fact]
    public async Task Failed_refresh_keeps_the_last_committed_snapshot_visible()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var committed = CreateState("committed");
        var repository = new FakeAudioFileLocationRepository(committed);
        var snapshot = new AudioLocationSnapshot(repository);
        await snapshot.RefreshAsync(cancellationToken);
        var published = snapshot.Current;
        repository.FailNextLoad = true;

        var action = () => snapshot.RefreshAsync(cancellationToken);

        await action.Should().ThrowAsync<InvalidOperationException>();
        snapshot.Current.Should().BeSameAs(published);
    }

    private static AudioLocationSnapshotState CreateState(string key) =>
        new(
            DateTime.UtcNow,
            [new AudioStorageRoot(key, key, @"C:\Audio", AudioStorageRootRole.Curated, 0)],
            [],
            [],
            []);

    // Captures reconciliation and controls repository reads so snapshot and publication ordering can be verified.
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
            string observedRootPath,
            CancellationToken cancellationToken = default)
        {
            ReconciledRequest = request;
            return Task.CompletedTask;
        }

        public Task<AudioLocationForgetResult> ForgetLocationsAsync(
            IReadOnlyCollection<AudioLocationForgetTarget> targets,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

    }

    // Returns fixed physical observations so the tests can isolate scan coordination from filesystem I/O.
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
