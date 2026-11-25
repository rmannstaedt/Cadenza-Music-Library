using System.Text;
using FluentAssertions;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Domain.Entities;
using Cadenza.Infrastructure.Filesystem;

namespace Cadenza.Tests;

// Verifies deterministic managed notes, approval evidence, and safe publication over temporary folders.
public sealed class ManagedNotesTests
{
    [Fact]
    public void Renderer_is_deterministic_unicode_safe_and_denies_physical_file_mapping()
    {
        var renderer = new ManagedNotesDocumentRenderer();
        var document = new ManagedNotesDocument(
            7,
            907,
            "Canti Seriosi – Nina Jeppesen",
            "Disc note with **Markdown** and Høeberg.",
            [
                new ManagedNotesCatalogEntry(2, "Triptyque", "Litaize, Gaston", null, "Second note"),
                new ManagedNotesCatalogEntry(1, "Canto Serioso", "Nielsen, Carl", "CNW 123", "First note")
            ]);

        var first = renderer.Render(document);
        var second = renderer.Render(document);

        first.Should().Be(second);
        first.Should().StartWith(ManagedNotesContract.Marker + "\n");
        first.Should().Contain("Disc ID: `0907`");
        first.Should().Contain("Høeberg");
        first.Should().Contain("not mappings to individual physical audio files");
        first.IndexOf("### 1.", StringComparison.Ordinal).Should()
            .BeLessThan(first.IndexOf("### 2.", StringComparison.Ordinal));
    }

    [Fact]
    public void Renderer_represents_empty_disc_and_catalog_notes_without_omitting_the_sections()
    {
        var output = new ManagedNotesDocumentRenderer().Render(new ManagedNotesDocument(
            1,
            1,
            "Empty notes",
            string.Empty,
            [new ManagedNotesCatalogEntry(1, "Catalog entry", null, null, string.Empty)]));

        output.Should().Contain("## Disc notes\n\n_No notes._");
        output.Should().Contain("### 1. Catalog entry\n\n_No notes._");
    }

    [Fact]
    public async Task Planner_deduplicates_occurrences_and_distinguishes_create_replace_and_unmanaged_collision()
    {
        var disc = CreateDisc();
        var repository = new StubDiscRepository(disc);
        var store = new PlanningFileStore();
        store.Inspections[@"C:\Music\Create"] = Inspection(@"C:\Music\Create", exists: false, managed: false);
        store.Inspections[@"C:\Music\Replace"] = Inspection(@"C:\Music\Replace", exists: true, managed: true, hash: "ABC");
        store.Inspections[@"C:\Music\Blocked"] = Inspection(@"C:\Music\Blocked", exists: true, managed: false, hash: "DEF");
        var service = new ManagedNotesService(repository, store, new ManagedNotesDocumentRenderer());

        var plan = await service.CreatePlanAsync(
            [
                new ManagedNotesTargetSelection(disc.Id, @"C:\Music\Create"),
                new ManagedNotesTargetSelection(disc.Id, @"c:\music\create"),
                new ManagedNotesTargetSelection(disc.Id, @"C:\Music\Replace"),
                new ManagedNotesTargetSelection(disc.Id, @"C:\Music\Blocked")
            ],
            TestContext.Current.CancellationToken);

        plan.Entries.Should().HaveCount(3);
        plan.ReadyCount.Should().Be(2);
        plan.Entries.Single(entry => entry.FolderPath.EndsWith("Create", StringComparison.OrdinalIgnoreCase))
            .Disposition.Should().Be(ManagedNotesPlanDisposition.Create);
        plan.Entries.Single(entry => entry.FolderPath.EndsWith("Replace", StringComparison.OrdinalIgnoreCase))
            .Should().Match<ManagedNotesPlanEntry>(entry =>
                entry.Disposition == ManagedNotesPlanDisposition.Replace
                && entry.ExpectedExistingHash == "ABC");
        plan.Entries.Single(entry => entry.FolderPath.EndsWith("Blocked", StringComparison.OrdinalIgnoreCase))
            .BlockedReason.Should().Contain("without the Cadenza managed marker");
    }

    [Fact]
    public async Task Windows_store_atomically_creates_and_replaces_utf8_managed_content()
    {
        using var temp = new TemporaryDirectory();
        var store = new WindowsManagedNotesFileStore();
        var target = Path.Combine(temp.Path, ManagedNotesContract.FileName);
        var original = ManagedNotesContract.Marker + "\n\n# Original ø\n";
        var replacement = ManagedNotesContract.Marker + "\n\n# Replacement – Høeberg\n";

        var create = await store.WriteAsync(
            new ManagedNotesWriteRequest(target, original, null),
            TestContext.Current.CancellationToken);
        var inspection = await store.InspectAsync(temp.Path, TestContext.Current.CancellationToken);
        var replace = await store.WriteAsync(
            new ManagedNotesWriteRequest(target, replacement, inspection.ContentHash),
            TestContext.Current.CancellationToken);

        create.Succeeded.Should().BeTrue();
        replace.Succeeded.Should().BeTrue();
        File.ReadAllText(target, Encoding.UTF8).Should().Be(replacement);
        Convert.ToHexString(File.ReadAllBytes(target).Take(3).ToArray()).Should().NotBe("EFBBBF");
        Directory.EnumerateFiles(temp.Path, ".Cadenza Notes.*.tmp").Should().BeEmpty();
    }

    [Fact]
    public async Task Windows_store_blocks_unmanaged_collision_and_changed_after_preview_content()
    {
        using var temp = new TemporaryDirectory();
        var store = new WindowsManagedNotesFileStore();
        var target = Path.Combine(temp.Path, ManagedNotesContract.FileName);
        await File.WriteAllTextAsync(target, "Human-authored notes", TestContext.Current.CancellationToken);

        var unmanaged = await store.InspectAsync(temp.Path, TestContext.Current.CancellationToken);
        unmanaged.IsManaged.Should().BeFalse();
        var unmanagedWrite = await store.WriteAsync(
            new ManagedNotesWriteRequest(target, ManagedNotesContract.Marker, unmanaged.ContentHash),
            TestContext.Current.CancellationToken);
        unmanagedWrite.Succeeded.Should().BeFalse();
        File.ReadAllText(target).Should().Be("Human-authored notes");

        await File.WriteAllTextAsync(
            target,
            ManagedNotesContract.Marker + "\nold",
            TestContext.Current.CancellationToken);
        var preview = await store.InspectAsync(temp.Path, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(
            target,
            ManagedNotesContract.Marker + "\nchanged after preview",
            TestContext.Current.CancellationToken);
        var changedWrite = await store.WriteAsync(
            new ManagedNotesWriteRequest(target, ManagedNotesContract.Marker + "\nreplacement", preview.ContentHash),
            TestContext.Current.CancellationToken);

        changedWrite.Succeeded.Should().BeFalse();
        changedWrite.Message.Should().Contain("changed after preview");
        File.ReadAllText(target).Should().EndWith("changed after preview");
    }

    [Fact]
    public async Task Planner_blocks_a_missing_folder_and_writer_honors_pre_cancelled_work()
    {
        var disc = CreateDisc();
        var service = new ManagedNotesService(
            new StubDiscRepository(disc),
            new PlanningFileStore(),
            new ManagedNotesDocumentRenderer());
        var plan = await service.CreatePlanAsync(
            [new ManagedNotesTargetSelection(disc.Id, @"C:\Music\Missing")],
            TestContext.Current.CancellationToken);

        plan.Entries.Should().ContainSingle().Which.Should().Match<ManagedNotesPlanEntry>(entry =>
            entry.Disposition == ManagedNotesPlanDisposition.Blocked
            && entry.BlockedReason!.Contains("no longer exists", StringComparison.Ordinal));

        using var temp = new TemporaryDirectory();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var target = Path.Combine(temp.Path, ManagedNotesContract.FileName);
        var action = () => new WindowsManagedNotesFileStore().WriteAsync(
            new ManagedNotesWriteRequest(target, ManagedNotesContract.Marker, null),
            cancellation.Token);

        await action.Should().ThrowAsync<OperationCanceledException>();
        File.Exists(target).Should().BeFalse();
    }

    [Fact]
    public async Task Windows_store_supports_a_managed_target_beyond_the_legacy_max_path_length()
    {
        using var temp = new TemporaryDirectory();
        var folder = temp.Path;
        var component = new string('n', 30);
        while (Path.Combine(folder, ManagedNotesContract.FileName).Length <= 280)
        {
            folder = Path.Combine(folder, component);
        }

        Directory.CreateDirectory(folder);
        var target = Path.Combine(folder, ManagedNotesContract.FileName);
        var content = ManagedNotesContract.Marker + "\n\n# Long path\n";
        var result = await new WindowsManagedNotesFileStore().WriteAsync(
            new ManagedNotesWriteRequest(target, content, null),
            TestContext.Current.CancellationToken);

        result.Succeeded.Should().BeTrue(result.Message);
        File.ReadAllText(target).Should().Be(content);
    }

    [Fact]
    public async Task Batch_stops_after_first_failure_and_reports_partial_truth()
    {
        var disc = CreateDisc();
        var store = new PlanningFileStore
        {
            WriteResults = new Queue<ManagedNotesFileWriteResult>(
            [
                new(true, "first written"),
                new(false, "second failed")
            ])
        };
        var service = new ManagedNotesService(new StubDiscRepository(disc), store, new ManagedNotesDocumentRenderer());
        var entries = Enumerable.Range(1, 3)
            .Select(index => new ManagedNotesPlanEntry(
                index.ToString(), disc.Id, disc.DiscIndex, disc.Title, $"folder{index}", $"target{index}",
                ManagedNotesPlanDisposition.Create, "content", null, null))
            .ToArray();

        var result = await service.ExecuteAsync(
            new ManagedNotesPlan(entries),
            entries.Select(entry => entry.EntryId).ToArray(),
            TestContext.Current.CancellationToken);

        result.WrittenCount.Should().Be(1);
        result.FailedCount.Should().Be(1);
        result.NotStartedCount.Should().Be(1);
        store.WriteRequests.Should().HaveCount(2);
    }

    [Fact]
    public void Managed_notes_and_staging_files_do_not_change_audio_folder_inventory_fingerprint()
    {
        var timestamp = new DateTime(2026, 7, 16, 0, 0, 0, DateTimeKind.Utc);
        var audio = new AudioFolderInventoryEntry("01.flac", false, 100, timestamp);
        var baseline = AudioFolderInventoryFingerprint.Create([audio]);

        AudioFolderInventoryFingerprint.Create([
            audio,
            new AudioFolderInventoryEntry(ManagedNotesContract.FileName, false, 500, timestamp.AddMinutes(1)),
            new AudioFolderInventoryEntry(".Cadenza Notes.abc.tmp", false, 400, timestamp.AddMinutes(2))
        ]).Should().Be(baseline);
    }

    private static Disc CreateDisc()
    {
        var disc = new Disc
        {
            Id = 7,
            DiscIndex = 907,
            Title = "Canti Seriosi",
            NotesMarkdown = "Disc notes"
        };
        disc.Tracks.Add(new Track
        {
            Id = 1,
            DiscId = disc.Id,
            Disc = disc,
            TrackIndex = 1,
            Composer = "Krol, Bernhard",
            Title = "Missa Muta",
            NotesMarkdown = "One catalog work; several physical FLAC files."
        });
        return disc;
    }

    private static ManagedNotesFileInspection Inspection(
        string folder,
        bool exists,
        bool managed,
        string? hash = null,
        bool folderExists = true) =>
        new(folder, Path.Combine(folder, ManagedNotesContract.FileName), folderExists, exists, managed, hash);

    // Supplies read-only target evidence and records the notes writes approved by the planner.
    private sealed class PlanningFileStore : IManagedNotesFileStore
    {
        public Dictionary<string, ManagedNotesFileInspection> Inspections { get; } =
            new(StringComparer.OrdinalIgnoreCase);
        public Queue<ManagedNotesFileWriteResult> WriteResults { get; set; } = [];
        public List<ManagedNotesWriteRequest> WriteRequests { get; } = [];

        public Task<ManagedNotesFileInspection> InspectAsync(
            string folderPath,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(Inspections.TryGetValue(folderPath, out var inspection)
                ? inspection
                : Inspection(folderPath, false, false, folderExists: false));

        // Captures the exact staged content and evidence the service would submit for publication.
        public Task<ManagedNotesFileWriteResult> WriteAsync(
            ManagedNotesWriteRequest request,
            CancellationToken cancellationToken = default)
        {
            WriteRequests.Add(request);
            return Task.FromResult(WriteResults.Count > 0
                ? WriteResults.Dequeue()
                : new ManagedNotesFileWriteResult(true, "written"));
        }
    }

    // Supplies one saved disc for notes planning so tests can inspect rendered catalog metadata.
    private sealed class StubDiscRepository(Disc disc) : IDiscRepository
    {
        public Task<Disc?> GetDiscWithTracksByIdAsync(int discId, CancellationToken cancellationToken = default) =>
            Task.FromResult<Disc?>(discId == disc.Id ? disc : null);
        public Task<bool> HasAnyAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task AddRangeAsync(IEnumerable<Disc> discs, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task ReplaceAllAsync(IEnumerable<Disc> discs, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyCollection<Disc>> GetDiscsWithTracksAsync(string? genreFilter, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<bool> DiscIndexExistsAsync(int discIndex, int? excludingDiscId = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<int> AllocateNextDiscIndexAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task DeleteTracksAndDiscsAsync(IReadOnlyCollection<int> trackIds, IReadOnlyCollection<int> discIds, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Disc> AddDiscAsync(Disc value, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Track> AddTrackAsync(int discId, Track track, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<Track> UpdateDiscAndAddTrackAsync(Disc value, Track track, CancellationToken cancellationToken = default, bool allowLocationChanges = false) => throw new NotSupportedException();
        public Task<Track> UpdateTrackAsync(int discId, Track track, CancellationToken cancellationToken = default, bool applyGenre = true) => throw new NotSupportedException();
        public Task UpdateDiscAsync(Disc value, CancellationToken cancellationToken = default, bool allowLocationChanges = false, IReadOnlyCollection<int>? genreTrackIds = null) => throw new NotSupportedException();
        public Task<IReadOnlyCollection<SavedTrackIdentity>> UpdateDiscsAndTracksAsync(IReadOnlyCollection<Disc> discsToUpdate, IReadOnlyCollection<Track> tracks, Disc? discToCreate, CancellationToken cancellationToken = default, bool allowLocationChanges = false, bool applyGenre = true) => throw new NotSupportedException();
    }

    // Owns the temporary physical folders and files used by managed-notes publication tests.
    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "CadenzaManagedNotesTests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
    }
}
