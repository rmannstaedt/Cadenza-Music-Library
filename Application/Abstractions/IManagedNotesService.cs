using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Application.Abstractions;

public interface IManagedNotesService
{
    Task<ManagedNotesPlan> CreatePlanAsync(
        IReadOnlyCollection<ManagedNotesTargetSelection> selections,
        CancellationToken cancellationToken = default);

    Task<ManagedNotesWriteBatchResult> ExecuteAsync(
        ManagedNotesPlan plan,
        IReadOnlyCollection<string> entryIds,
        CancellationToken cancellationToken = default);
}
