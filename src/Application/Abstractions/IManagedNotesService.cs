using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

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
