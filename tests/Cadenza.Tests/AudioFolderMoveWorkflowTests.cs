using FluentAssertions;
using Microsoft.EntityFrameworkCore;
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
        (await fixture.LoadCatalogRowsAsync("Baroque", token)).Should().ContainSingle()
            .Which.DiscId.Should().Be(fixture.OriginalDiscId);
        (await fixture.LoadCatalogRowsAsync("Classical", token)).Should().BeEmpty();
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

    // Keeps every affected Windows path and SQL row inside a test-owned fixture.
    private sealed class WorkflowFixture : IAsyncDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("CadenzaFolderWorkflow-");
        private readonly FixtureContextFactory factory;
        private readonly AudioLocationScanService scanner;

        private WorkflowFixture()
        {
            var catalogName = $"Cadenza_FolderWorkflow_{Guid.NewGuid():N}";
            var options = new DbContextOptionsBuilder<CadenzaDbContext>()
                .UseSqlServer($@"Server=(localdb)\MSSQLLocalDB;Database={catalogName};Trusted_Connection=True;Encrypt=False")
                .Options;
            factory = new FixtureContextFactory(options);
            Baroque = CreateRootBinding("BaroqueMusic", "BaroqueStorage", "BAROQUE");
            Classical = CreateRootBinding("ClassicalMusic", "ClassicalStorage", "CLASSICAL");
            var locations = new AudioFileLocationRepository(factory);
            Snapshot = new AudioLocationSnapshot(locations);
            scanner = new AudioLocationScanService(
                new WindowsAudioFilesystemReader(new AudioFolderNameParser(), new AudioTrackFileNameParser()),
                locations, Snapshot, TestAudioLocationOperationAdmission.Instance);
        }

        public AudioLocationSnapshot Snapshot { get; }
        public AudioStorageRoot Baroque { get; }
        public AudioStorageRoot Classical { get; }
        public int OriginalDiscId { get; private set; }

        public static async Task<WorkflowFixture> CreateAsync(CancellationToken cancellationToken)
        {
            var fixture = new WorkflowFixture();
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

        public FolderTreeWorkspaceViewModel CreateWorkspace(string genre) =>
            new(new AudioLocationPresentationService(Snapshot, scanner),
                new JsonUserSettingsStore(directory.FullName), genreFilter: genre);

        public Task<IReadOnlyCollection<LibraryViewRow>> LoadCatalogRowsAsync(string genre, CancellationToken cancellationToken) =>
            new CadenzaQueryService(new DiscRepository(factory), new EfCoreLibraryViewRowSource(factory))
                .SearchRowsAsync(null, LibraryViewMode.AllDiscs, "index", genre, cancellationToken);

        public string MakeBaroqueUnavailable()
        {
            var offlinePath = Path.Combine(directory.FullName, "Offline storage");
            Directory.Move(Path.GetDirectoryName(Baroque.RootPath)!, offlinePath);
            return offlinePath;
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

        private AudioStorageRoot CreateRootBinding(string key, string parent, string genre)
        {
            var root = Path.Combine(directory.FullName, parent, genre);
            Directory.CreateDirectory(root);
            return new AudioStorageRoot(key, genre, root, AudioStorageRootRole.Curated, 0);
        }
    }

    // Creates new contexts for the fixture catalog without sharing tracking state.
    private sealed class FixtureContextFactory(DbContextOptions<CadenzaDbContext> options)
        : IDbContextFactory<CadenzaDbContext>
    {
        public CadenzaDbContext CreateDbContext() => new(options);
    }
}
