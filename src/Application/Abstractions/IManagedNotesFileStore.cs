using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

// Abstracts inspection and verified publication of managed notes in a disc's physical folder.
public interface IManagedNotesFileStore
{
    // Reads the existing notes and target evidence used to decide what a write would replace.
    Task<ManagedNotesFileInspection> InspectAsync(
        string folderPath,
        CancellationToken cancellationToken = default);

    // Publishes the selected notes content if the current target still matches the approved evidence.
    Task<ManagedNotesFileWriteResult> WriteAsync(
        ManagedNotesWriteRequest request,
        CancellationToken cancellationToken = default);
}
