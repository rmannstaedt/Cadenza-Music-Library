using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

// Defines preview and approved execution for note files generated from catalog metadata.
public interface IManagedNotesService
{
    // Builds the content and determines the action available for each selected folder.
    Task<ManagedNotesPlan> CreatePlanAsync(
        IReadOnlyCollection<ManagedNotesTargetSelection> selections,
        CancellationToken cancellationToken = default);

    // Writes the approved entries and reports each outcome so the UI can describe partial completion.
    Task<ManagedNotesWriteBatchResult> ExecuteAsync(
        ManagedNotesPlan plan,
        IReadOnlyCollection<string> entryIds,
        CancellationToken cancellationToken = default);
}
