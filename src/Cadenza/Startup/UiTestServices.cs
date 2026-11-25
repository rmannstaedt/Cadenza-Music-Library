using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.IO;
using System.Windows.Controls;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Options;
using Cadenza.Presentation.Services;

namespace Cadenza;

// Supplies the test host with an initialized catalog state without connecting to SQL.
internal sealed class UiTestCadenzaInitializer : ICadenzaInitializer
{
    public Task<CadenzaInitializationResult> InitializeAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new CadenzaInitializationResult(null, null));
    }
}

// The isolated UI fixture stores location data in memory and has no catalog or journal to lock.
internal sealed class UiTestAudioLocationOperationAdmission : IAudioLocationOperationAdmission
{
    private static readonly IAsyncDisposable Lease = new InMemoryLease();

    public ValueTask<IAsyncDisposable> AcquireAsync(
        CancellationToken cancellationToken = default,
        bool waitForAvailability = false,
        bool allowIncompleteJournal = false)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(Lease);
    }

    // The fixture has no resource to release.
    private sealed class InMemoryLease : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

// Serves deterministic catalog browse rows to desktop automation.
internal sealed class UiTestCadenzaQueryService : ICadenzaQueryService
{
    private readonly IReadOnlyList<LibraryViewRow> rows =
    [
        new LibraryViewRow(
            5,
            501,
            5,
            "Bela Bartok",
            "Bartok, Bela",
            "Orchestral",
            "Concerto for Orchestra",
            "Sz. 116",
            "Fritz Reiner",
            "Chicago Symphony Orchestra",
            null,
            "baroque"),
        new LibraryViewRow(
            20,
            2001,
            20,
            "Beethoven Symphonies",
            "Beethoven, Ludwig van",
            "Symphony",
            "Symphony No. 5",
            "Op. 67",
            "Carlos Kleiber",
            "Vienna Philharmonic",
            null,
            "classic"),
        new LibraryViewRow(
            21,
            2101,
            21,
            "Beethoven Piano Sonatas",
            "Beethoven, Ludwig van",
            "Piano",
            "Moonlight Sonata",
            "Op. 27 No. 2",
            null,
            null,
            "Wilhelm Kempff",
            "classic")
    ];

    // Derives fixture disc summaries from the same rows displayed by the test browser.
    public Task<IReadOnlyCollection<DiscSummary>> SearchDiscsAsync(
        string? searchText,
        LibraryViewMode viewMode,
        string? genreFilter,
        CancellationToken cancellationToken = default)
    {
        var summaries = FilterRows(searchText)
            .GroupBy(row => row.DiscId)
            .Select(group => group.First())
            .Select(row => new DiscSummary(
                row.DiscId,
                row.DiscIndex,
                row.DiscTitle,
                "UI Test Label",
                string.Empty,
                row.Title,
                1))
            .ToArray();

        return Task.FromResult<IReadOnlyCollection<DiscSummary>>(summaries);
    }

    // Returns the complete fixture result for the requested text.
    public Task<IReadOnlyCollection<LibraryViewRow>> SearchRowsAsync(
        string? searchText,
        LibraryViewMode viewMode,
        string viewName,
        string? genreFilter,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult<IReadOnlyCollection<LibraryViewRow>>(FilterRows(searchText).ToArray());
    }

    // Streams the fixture rows through the same interface used by the real browser.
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
        }

        await Task.CompletedTask;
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
        var terms = (searchText ?? string.Empty)
            .Split(' ', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        if (terms.Length == 0)
        {
            return rows;
        }

        return rows.Where(row => terms.All(term => SearchableText(row).Contains(term, StringComparison.OrdinalIgnoreCase)));
    }

    private static string SearchableText(LibraryViewRow row)
    {
        return string.Join(
            " ",
            row.DiscIndex,
            row.DiscTitle,
            row.Category,
            row.Subcategory,
            row.Title,
            row.Opus,
            row.Conductor,
            row.Orchestra,
            row.PerformedBy,
            row.Genre);
    }
}

// Supplies deterministic editor records and save outcomes to desktop tests without persisting edits.
internal sealed class UiTestCadenzaEditingService : ICadenzaEditingService
{
    // Builds catalog drafts for the known fixture identities that UI tests select.
    public Task<DiscEditorModel?> GetDiscForEditingAsync(
        int discId,
        CancellationToken cancellationToken = default)
    {
        var title = discId switch
        {
            5 => "Bela Bartok",
            20 => "Beethoven Symphonies",
            21 => "Beethoven Piano Sonatas",
            _ => null
        };

        if (title is null)
        {
            return Task.FromResult<DiscEditorModel?>(null);
        }

        var disc = new DiscEditorModel
        {
            Id = discId,
            DiscIndex = discId,
            Title = title,
            Label = "UI Test Label"
        };
        disc.Tracks.Add(new TrackEditorModel
        {
            Id = discId switch
            {
                5 => 501,
                20 => 2001,
                21 => 2101,
                _ => discId * 100
            },
            DiscId = discId,
            Genre = "Classic",
            Title = discId == 5 ? "Concerto for Orchestra" : "Symphony No. 5",
            Composer = discId == 5 ? "Bela Bartok" : "Ludwig van Beethoven"
        });

        return Task.FromResult<DiscEditorModel?>(disc);
    }

    // Supplies a stable set of lookup choices for editor interaction scenarios.
    public Task<EditorLookupModel> GetEditorLookupsAsync(
        string? genre,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new EditorLookupModel(
            new[] { "Bela Bartok", "Ludwig van Beethoven" },
            Array.Empty<string>(),
            new[] { "Chicago Symphony Orchestra" },
            new[] { "Geoffrey Parsons, piano" },
            new[] { "UI Test Label" }));
    }

    // Simulates a successful disc save so desktop tests can observe the editor's post-save behavior.
    public Task SaveDiscAsync(DiscEditorModel disc, CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }

    // Returns a known new disc and track identity for verifying post-save selection.
    public Task<SavedTrackIdentity> CreateDiscWithTrackAsync(
        DiscEditorModel disc,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new SavedTrackIdentity(100, 10001));
    }

    public Task<SavedTrackIdentity> AddTrackAsync(
        int discId,
        TrackEditorModel track,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new SavedTrackIdentity(discId, 10002));
    }

    public Task<SavedTrackIdentity> UpdateDiscAndAddTrackAsync(
        DiscEditorModel disc,
        TrackEditorModel track,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult(new SavedTrackIdentity(disc.Id, 10002));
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

    // Returns the affected count and first saved fixture identity for selection-edit verification.
    public Task<TrackSelectionEditResult> UpdateTrackSelectionAsync(
        TrackSelectionEditModel edit,
        CancellationToken cancellationToken = default)
    {
        var firstTrackId = edit.TrackIds.FirstOrDefault();
        var firstDiscId = firstTrackId == 0 ? default(int?) : firstTrackId / 100;
        return Task.FromResult(new TrackSelectionEditResult(edit.TrackIds.Count, firstDiscId, firstTrackId));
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

// Provides in-memory SQL-like audio observations for the WPF test browser and Folder Tree.
internal sealed class UiTestAudioLocationState : IAudioLocationSnapshot, IAudioFileLocationRepository
{
    private const int DeepFolderTreeFilesPerDisc = 580;
    private const string UnmatchedNewRoot = "test-source-new";

    // Builds the configured fixture roots, cached files, and alternate test-size inventories.
    public UiTestAudioLocationState()
    {
        var defaultRootKey = Environment.GetEnvironmentVariable("CADENZA_UI_TEST_STAGED_FOLDER_TREE") == "1"
            ? "NeoclassicalCdRip"
            : "NeoclassicalMusic";
        var useNonDefaultFolderTreePane = string.Equals(
            Environment.GetEnvironmentVariable("CADENZA_UI_TEST_NON_DEFAULT_FOLDER_TREE"),
            "1",
            StringComparison.Ordinal);
        var listFilesTargetRootKey = useNonDefaultFolderTreePane
            ? "NeoclassicalMusicLessGood"
            : defaultRootKey;
        var roots = AudioGenreStorageCatalog.CreateConfiguredRoots(new AudioStorageOptions
        {
            CuratedBasePath = @"C:\CadenzaUiTest\MUSIC",
            SecondaryBasePath = @"C:\CadenzaUiTest\LESS GOOD",
            StagingBasePath = @"C:\CadenzaUiTest\CD-RIP"
        }).Append(new AudioStorageRoot(UnmatchedNewRoot, "NEW", @"C:\CadenzaUiTest\CD-RIP\-incoming-",
            AudioStorageRootRole.Staging, 2)).ToArray();
        if (Environment.GetEnvironmentVariable("CADENZA_UI_TEST_UNAVAILABLE_FOLDER_TREE") == "1")
        {
            roots = roots.Select(root => root.Key == "NeoclassicalMusic"
                ? root with { LastFailedScanUtc = DateTime.UtcNow }
                : root).ToArray();
        }
        var catalogTracks = new List<AudioCatalogTrack>
        {
            new AudioCatalogTrack(5, 5, "Bela Bartok", 501, 1, "Concerto for Orchestra", "Neoclassical", "Bela Bartok"),
            new AudioCatalogTrack(20, 20, "Beethoven Symphonies", 2001, 1, "Symphony No. 5", "Neoclassical", "Ludwig Beethoven"),
            new AudioCatalogTrack(21, 21, "Beethoven Piano Sonatas", 2101, 1, "Moonlight Sonata", "Neoclassical", "Ludwig Beethoven"),
            new AudioCatalogTrack(30, 30, "Modern Test Disc", 3001, 1, "Modern Test Track", "Modern", PerformedBy: "Modern Artist")
        };
        if (string.Equals(
                Environment.GetEnvironmentVariable("CADENZA_UI_TEST_LARGE_FOLDER_TREE"),
                "1",
                StringComparison.Ordinal))
        {
            catalogTracks.AddRange(Enumerable.Range(1, 8209).Select(index => new AudioCatalogTrack(
                10_000 + index,
                10_000 + index,
                $"Scale disc {index}",
                100_000 + index,
                1,
                $"Scale track {index}",
                "Neoclassical",
                "Scale Composer")));
        }
        var discLocation21 = new AudioDiscLocationObservation(
            defaultRootKey, "Beethoven Piano Sonatas #0021", 21, null,
            AudioFolderNamingFormat.TrailingHash, AudioLocationStatus.Known, 21,
            DateTime.UtcNow, DateTime.UtcNow);
        var discLocation5 = new AudioDiscLocationObservation(
            defaultRootKey, "Bela Bartok #0005", 5, null,
            AudioFolderNamingFormat.TrailingHash, AudioLocationStatus.Known, 5,
            DateTime.UtcNow, DateTime.UtcNow);
        var discLocation20 = new AudioDiscLocationObservation(
            listFilesTargetRootKey, "Beethoven Symphonies #0020", 20, null,
            AudioFolderNamingFormat.TrailingHash, AudioLocationStatus.Known, 20,
            DateTime.UtcNow, DateTime.UtcNow);
        var discLocations = new List<AudioDiscLocationObservation>
        {
            discLocation21,
            discLocation5,
            discLocation20
        };
        var audioFileLocations = new List<AudioFileLocationObservation>
        {
            new AudioFileLocationObservation(
                discLocation21, "01 - Moonlight Sonata.flac", 1,
                AudioLocationStatus.Known, DateTime.UtcNow, DateTime.UtcNow),
            new AudioFileLocationObservation(
                discLocation5, "01 - Concerto for Orchestra.flac", 1,
                AudioLocationStatus.Known, DateTime.UtcNow, DateTime.UtcNow),
            new AudioFileLocationObservation(
                discLocation20, "01 - Symphony No. 5.flac", 1,
                AudioLocationStatus.Known, DateTime.UtcNow, DateTime.UtcNow)
        };
        if (Environment.GetEnvironmentVariable("CADENZA_UI_TEST_MISSING_FOLDER_TREE") == "1")
        {
            audioFileLocations.Add(new AudioFileLocationObservation(
                discLocation5, "02 - Missing fixture.flac", 2,
                AudioLocationStatus.Missing, DateTime.UtcNow, DateTime.UtcNow));
        }

        if (string.Equals(
                Environment.GetEnvironmentVariable("CADENZA_UI_TEST_DEEP_FOLDER_TREE"),
                "1",
                StringComparison.Ordinal))
        {
            foreach (var discIndex in Enumerable.Range(1, 19).Where(index => index != 5))
            {
                catalogTracks.Add(new AudioCatalogTrack(
                    discIndex,
                    discIndex,
                    $"Deep filler disc {discIndex}",
                    200_000 + discIndex,
                    1,
                    $"Deep filler track {discIndex}",
                    "Neoclassical",
                    "Deep Test Composer"));
                var location = new AudioDiscLocationObservation(
                    listFilesTargetRootKey,
                    $"Deep filler disc {discIndex} #{discIndex:D4}",
                    discIndex,
                    null,
                    AudioFolderNamingFormat.TrailingHash,
                    AudioLocationStatus.Known,
                    discIndex,
                    DateTime.UtcNow,
                    DateTime.UtcNow);
                discLocations.Add(location);
                audioFileLocations.AddRange(Enumerable.Range(1, DeepFolderTreeFilesPerDisc).Select(trackIndex =>
                    new AudioFileLocationObservation(
                        location,
                        $"{trackIndex:D2} - Deep filler track {discIndex}-{trackIndex}.flac",
                        trackIndex,
                        AudioLocationStatus.Known,
                        DateTime.UtcNow,
                        DateTime.UtcNow)));
            }
        }

        var now = DateTime.UtcNow;
        var unmatched = Environment.GetEnvironmentVariable("CADENZA_UI_TEST_LARGE_FOLDER_TREE") == "1"
            ? Enumerable.Range(1, 8209).Select(index =>
                new UnmatchedAudioLocation(UnmatchedNewRoot, $@"Discovery {index:D4}\01 New recording.flac", null, false, now)).ToList()
            : [new UnmatchedAudioLocation(UnmatchedNewRoot, @"New recording\01 New recording.flac", null, false, now)];
        if (Environment.GetEnvironmentVariable("CADENZA_UI_TEST_UNKNOWN_TIERS") == "1")
        {
            unmatched.Add(new UnmatchedAudioLocation("BaroqueMusic", "Loose Baroque.flac", null, false, now));
        }

        Current = new AudioLocationSnapshotState(
            DateTime.UtcNow,
            roots,
            catalogTracks.ToArray(),
            discLocations.ToArray(),
            audioFileLocations.ToArray())
        {
            UnmatchedLocations = unmatched
        };
    }

    public AudioLocationSnapshotState Current { get; private set; }
    public event EventHandler<AudioLocationSnapshotPublishedEventArgs>? Published;

    // Publishes the current snapshot using the test-configured preparation timing.
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (string.Equals(
            Environment.GetEnvironmentVariable("CADENZA_UI_TEST_SLOW_FOLDER_TREE_PREPARATION"),
            "1",
            StringComparison.Ordinal))
        {
            await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
        Current = Current with { Version = Current.Version + 1 };
        Published?.Invoke(this, new AudioLocationSnapshotPublishedEventArgs(Current));
    }

    public Task<AudioLocationSnapshotState> LoadSnapshotAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Current);
    // Accepts the fixture scan through the repository interface while retaining the seeded observations.
    public Task ReconcileScanAsync(
        AudioLocationScanRequest request,
        AudioLocationScanResult result,
        string observedRootPath,
        CancellationToken cancellationToken = default) => Task.CompletedTask;

    // Returns a deterministic removal count for testing the confirmation and result display.
    public Task<AudioLocationForgetResult> ForgetLocationsAsync(
        IReadOnlyCollection<AudioLocationForgetTarget> targets,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new AudioLocationForgetResult(targets.Count, 0));
}

// Simulates a completed root scan so UI automation can exercise refresh without reading physical files.
internal sealed class UiTestAudioLocationScanService : IAudioLocationScanService
{
    // Produces an empty successful root result for the desktop refresh workflow.
    public Task<AudioLocationScanResult> ScanAsync(
        AudioLocationScanRequest request,
        CancellationToken cancellationToken = default,
        IProgress<AudioLocationScanProgress>? progress = null,
        AudioLocationSnapshotRefreshMode snapshotRefreshMode =
            AudioLocationSnapshotRefreshMode.AfterScan,
        bool waitForAvailability = false)
    {
        var now = DateTime.UtcNow;
        return Task.FromResult(new AudioLocationScanResult(
            request.RootKey, now, now, true, [], [], []));
    }
}

// Supplies rename inspection evidence derived from the retained desktop-test fixture files.
internal sealed class UiTestAudioFolderTransformationInspector : IAudioFolderTransformationInspector
{
    private readonly UiTestAudioLocationState state;

    public UiTestAudioFolderTransformationInspector(UiTestAudioLocationState state)
    {
        this.state = state;
    }

    // Builds folder inventory and sibling evidence independently of the local disk.
    public async Task<IReadOnlyCollection<AudioFolderTransformationInspection>> InspectAsync(
        IReadOnlyCollection<AudioFolderTransformationInspectionRequest> requests,
        CancellationToken cancellationToken = default)
    {
        await Task.Yield();
        var inspections = requests.Select(request =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var inventory = state.Current.AudioFileLocations
                .Where(file => string.Equals(
                        file.DiscLocation.RootKey,
                        request.RootKey,
                        StringComparison.OrdinalIgnoreCase)
                    && string.Equals(
                        file.DiscLocation.RelativeFolderPath,
                        request.SourceRelativePath,
                        StringComparison.OrdinalIgnoreCase))
                .Select(file => new AudioFolderInventoryEntry(
                    file.RelativeFilePath,
                    false,
                    100,
                    new DateTime(2026, 7, 14, 12, 0, 0, DateTimeKind.Utc)))
                .ToArray();
            return new AudioFolderTransformationInspection(
                request.RootKey,
                request.SourceRelativePath,
                true,
                true,
                false,
                [Path.GetFileName(request.SourceRelativePath)],
                inventory);
        }).ToArray();
        return inspections;
    }
}

// Simulates completed folder renames and their reversible history in the desktop test host.
internal sealed class UiTestAudioFolderTransformationExecutionService : IAudioFolderTransformationExecutionService
{
    private readonly ConcurrentDictionary<Guid, AudioFolderTransformationPlan> completedOperations = new();

    public Task<IReadOnlyCollection<AudioFolderRecoveryIssue>> ReadRecoveryIssuesAsync(
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyCollection<AudioFolderRecoveryIssue>>([]);

    // Returns completed entry states for the approved fixture selection without changing audio files.
    public Task<AudioFolderTransformationExecutionResult> ExecuteAsync(
        AudioFolderTransformationPlan plan,
        IReadOnlyCollection<string> approvedEntryIds,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var completed = plan.ResolveApprovedEntries(approvedEntryIds);
        var operationId = Guid.NewGuid();
        completedOperations[operationId] = plan with { Entries = completed };
        var entries = completed.Select(entry => new AudioFolderTransformationExecutionEntryResult(
            entry.EntryId,
            AudioFolderOperationEntryState.Completed,
            "Completed and verified in UI test mode.")).ToArray();
        return Task.FromResult(new AudioFolderTransformationExecutionResult(
            operationId,
            AudioFolderOperationState.Completed,
            entries,
            $"UI test operation completed: {entries.Length} folders"));
    }

    // Builds a reverse preview from the entries that completed in the matching fixture operation.
    public Task<AudioFolderTransformationPlan> CreateReversePlanAsync(
        Guid operationId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!completedOperations.TryGetValue(operationId, out var operation))
        {
            throw new InvalidOperationException($"Folder operation '{operationId}' was not found.");
        }

        var currentFormat = operation.Target == AudioFolderTransformationTarget.TrailingHash
            ? AudioFolderNamingFormat.TrailingHash
            : AudioFolderNamingFormat.Leading;
        var target = currentFormat == AudioFolderNamingFormat.TrailingHash
            ? AudioFolderTransformationTarget.Leading
            : AudioFolderTransformationTarget.TrailingHash;
        var entries = operation.Entries.Select(entry => ReverseEntry(entry, currentFormat)).ToArray();
        return Task.FromResult(new AudioFolderTransformationPlan(
            Guid.NewGuid(), DateTime.UtcNow, target, entries, ReverseOfOperationId: operationId));
    }

    // Relates the reverse preview to the same catalog and inventory while exchanging its paths.
    private static AudioFolderTransformationPlanEntry ReverseEntry(
        AudioFolderTransformationPlanEntry entry, AudioFolderNamingFormat currentFormat) =>
        entry with
        {
            SourceRelativePath = entry.TargetRelativePath,
            TargetRelativePath = entry.SourceRelativePath,
            SourcePath = entry.TargetPath,
            TargetPath = entry.SourcePath,
            Identity = entry.Identity is { } identity ? identity with { Format = currentFormat } : null,
            SourceComponentLength = entry.TargetComponentLength,
            TargetComponentLength = entry.SourceComponentLength,
            LongestSourcePathLength = entry.LongestTargetPathLength,
            LongestTargetPathLength = entry.LongestSourcePathLength,
            Warnings = entry.LongestSourcePathLength >= 260
                ? ["The transformed folder contains a path of 260 characters or more. Use a long-path-aware tool."]
                : []
        };

    public Task<IReadOnlyCollection<AudioFolderTransformationExecutionResult>> RecoverIncompleteAsync(
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyCollection<AudioFolderTransformationExecutionResult>>([]);
}

// Captures reveal actions for desktop testing without opening the user's file manager.
internal sealed class UiTestPathRevealService : IPathRevealService
{
    public PathRevealTarget? LastTarget { get; private set; }

    // Records the exact target and returns the menu action's fixture outcome.
    public Task<PathRevealResult> RevealAsync(
        PathRevealTarget target,
        CancellationToken cancellationToken = default)
    {
        LastTarget = target;
        return Task.FromResult(PathRevealResult.Success(
            target.Kind == PathRevealTargetKind.File
                ? "UI test opened the physical file's folder in the file manager"
                : "UI test opened the disc folder in the file manager"));
    }
}

// Exercises the playback handoff status without launching the Windows music player.
internal sealed class UiTestExternalAudioPlayerService : IExternalAudioPlayerService
{
    // Returns an accepted synthetic playback request for the view's outcome message.
    public Task<AudioPlaybackResult> PlayFileAsync(
        string physicalFilePath,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(AudioPlaybackResult.Success(
            "UI test handed the physical file to the Windows default music player"));
}

// Supplies deterministic notes previews and write results for WPF automation.
internal sealed class UiTestManagedNotesService : IManagedNotesService
{
    // Builds preview entries for the selected fixture folders without reading file ownership evidence.
    public Task<ManagedNotesPlan> CreatePlanAsync(
        IReadOnlyCollection<ManagedNotesTargetSelection> selections,
        CancellationToken cancellationToken = default)
    {
        var entries = selections
            .DistinctBy(selection => (selection.DiscId, selection.FolderPath))
            .Select(selection => new ManagedNotesPlanEntry(
                Guid.NewGuid().ToString("N"),
                selection.DiscId,
                selection.DiscId == 5 ? 5 : selection.DiscId,
                selection.DiscId == 5 ? "Bela Bartok" : "UI test disc",
                selection.FolderPath,
                Path.Combine(selection.FolderPath, ManagedNotesContract.FileName),
                ManagedNotesPlanDisposition.Create,
                $"{ManagedNotesContract.Marker}\n\n# UI test disc\n\n> These sections describe Cadenza catalog entries. They are not mappings to individual physical audio files.\n",
                null,
                null))
            .ToArray();
        return Task.FromResult(new ManagedNotesPlan(entries));
    }

    // Reports the approved notes entries as written without publishing a notes file on disk.
    public Task<ManagedNotesWriteBatchResult> ExecuteAsync(
        ManagedNotesPlan plan,
        IReadOnlyCollection<string> entryIds,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new ManagedNotesWriteBatchResult(
            plan.Entries
                .Where(entry => entryIds.Contains(entry.EntryId, StringComparer.OrdinalIgnoreCase))
                .Select(entry => new ManagedNotesWriteEntryResult(
                    entry.EntryId,
                    ManagedNotesWriteState.Written,
                    "UI test wrote managed notes without touching disk"))
                .ToArray()));
}

// Keeps test layout and workspace preferences in memory instead of the owner's profile.
internal sealed class UiTestUserSettingsStore : IUserSettingsStore
{
    private StoredUiState? uiState;
    private Dictionary<string, Dictionary<string, DataGridLength>> columnWidths = new();

    // Seeds the requested startup view for desktop test scenarios.
    public UiTestUserSettingsStore()
    {
        if (string.Equals(
            Environment.GetEnvironmentVariable("CADENZA_UI_TEST_START_FOLDER_TREE"),
            "1",
            StringComparison.Ordinal))
        {
            uiState = new StoredUiState
            {
                SelectedView = new StoredSelectedView(
                    "Music: Neoclassical",
                    "folder tree",
                    "Neoclassical")
            };
        }
    }

    // Returns independent width data so callers exercise load/save semantics in the fixture.
    public Dictionary<string, Dictionary<string, DataGridLength>> LoadColumnWidths()
    {
        return CloneColumnWidths(columnWidths);
    }

    // Retains an independent copy of submitted widths for the next fixture view load.
    public void SaveColumnWidths(Dictionary<string, Dictionary<string, DataGridLength>> columnWidths)
    {
        this.columnWidths = CloneColumnWidths(columnWidths);
    }

    public StoredUiState? LoadUiState()
    {
        return uiState;
    }

    public void SaveUiState(StoredUiState state)
    {
        uiState = state;
    }

    private static Dictionary<string, Dictionary<string, DataGridLength>> CloneColumnWidths(
        Dictionary<string, Dictionary<string, DataGridLength>> source)
    {
        return source.ToDictionary(
            viewWidths => viewWidths.Key,
            viewWidths => viewWidths.Value.ToDictionary(
                columnWidth => columnWidth.Key,
                columnWidth => columnWidth.Value));
    }
}
