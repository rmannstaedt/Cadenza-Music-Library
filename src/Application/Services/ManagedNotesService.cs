using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Domain.Entities;

namespace Cadenza.Application.Services;

// Plans managed notes using catalog data and real target evidence, then writes only the approved items.
public sealed class ManagedNotesService : IManagedNotesService
{
    private readonly IDiscRepository discRepository;
    private readonly IManagedNotesFileStore fileStore;
    private readonly ManagedNotesDocumentRenderer renderer;

    public ManagedNotesService(
        IDiscRepository discRepository,
        IManagedNotesFileStore fileStore,
        ManagedNotesDocumentRenderer renderer)
    {
        this.discRepository = discRepository;
        this.fileStore = fileStore;
        this.renderer = renderer;
    }

    // Reuses each disc's metadata across selected folders and classifies targets from read-only file inspection.
    public async Task<ManagedNotesPlan> CreatePlanAsync(
        IReadOnlyCollection<ManagedNotesTargetSelection> selections,
        CancellationToken cancellationToken = default)
    {
        var entries = new List<ManagedNotesPlanEntry>();
        var discs = new Dictionary<int, Disc?>();
        foreach (var selection in selections
            .Where(selection => selection.DiscId > 0 && !string.IsNullOrWhiteSpace(selection.FolderPath))
            .DistinctBy(
                selection => $"{selection.DiscId}\0{selection.FolderPath.Trim()}",
                StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!discs.TryGetValue(selection.DiscId, out var disc))
            {
                disc = await discRepository.GetDiscWithTracksByIdAsync(selection.DiscId, cancellationToken);
                discs[selection.DiscId] = disc;
            }

            if (disc is null)
            {
                continue;
            }

            var content = renderer.Render(ToDocument(disc));
            var inspection = await fileStore.InspectAsync(selection.FolderPath, cancellationToken);
            var disposition = ResolveDisposition(inspection);
            entries.Add(new ManagedNotesPlanEntry(
                Guid.NewGuid().ToString("N"),
                disc.Id,
                disc.DiscIndex,
                disc.Title,
                inspection.FolderPath,
                inspection.TargetPath,
                disposition,
                content,
                disposition == ManagedNotesPlanDisposition.Replace ? inspection.ContentHash : null,
                BlockedReason(inspection, disposition)));
        }

        return new ManagedNotesPlan(entries);
    }

    // Executes ready entries in order and reports remaining entries as unstarted when a write fails.
    public async Task<ManagedNotesWriteBatchResult> ExecuteAsync(
        ManagedNotesPlan plan,
        IReadOnlyCollection<string> entryIds,
        CancellationToken cancellationToken = default)
    {
        var selectedIds = entryIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var selected = plan.Entries.Where(entry => entry.IsReady && selectedIds.Contains(entry.EntryId)).ToArray();
        var results = new List<ManagedNotesWriteEntryResult>();
        var stopped = false;
        foreach (var entry in selected)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (stopped)
            {
                results.Add(new ManagedNotesWriteEntryResult(
                    entry.EntryId,
                    ManagedNotesWriteState.NotStarted,
                    "Not started because an earlier write failed"));
                continue;
            }

            var result = await fileStore.WriteAsync(
                new ManagedNotesWriteRequest(entry.TargetPath, entry.Content, entry.ExpectedExistingHash),
                cancellationToken);
            results.Add(new ManagedNotesWriteEntryResult(
                entry.EntryId,
                result.Succeeded ? ManagedNotesWriteState.Written : ManagedNotesWriteState.Failed,
                result.Message));
            stopped = !result.Succeeded;
        }

        return new ManagedNotesWriteBatchResult(results);
    }

    private static ManagedNotesPlanDisposition ResolveDisposition(ManagedNotesFileInspection inspection)
    {
        if (!string.IsNullOrWhiteSpace(inspection.FailureReason) || !inspection.FolderExists)
        {
            return ManagedNotesPlanDisposition.Blocked;
        }

        if (!inspection.FileExists)
        {
            return ManagedNotesPlanDisposition.Create;
        }

        return inspection.IsManaged
            ? ManagedNotesPlanDisposition.Replace
            : ManagedNotesPlanDisposition.Blocked;
    }

    private static string? BlockedReason(
        ManagedNotesFileInspection inspection,
        ManagedNotesPlanDisposition disposition)
    {
        if (disposition != ManagedNotesPlanDisposition.Blocked)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(inspection.FailureReason))
        {
            return inspection.FailureReason;
        }

        if (!inspection.FolderExists)
        {
            return "The retained disc folder no longer exists.";
        }

        return "A file with the managed notes filename exists without the Cadenza managed marker.";
    }

    private static ManagedNotesDocument ToDocument(Disc disc) =>
        new(
            disc.Id,
            disc.DiscIndex,
            disc.Title,
            disc.NotesMarkdown,
            disc.Tracks
                .OrderBy(track => track.TrackIndex)
                .Select(track => new ManagedNotesCatalogEntry(
                    track.TrackIndex,
                    track.Title,
                    track.Composer,
                    track.Opus,
                    track.NotesMarkdown))
                .ToArray());
}
