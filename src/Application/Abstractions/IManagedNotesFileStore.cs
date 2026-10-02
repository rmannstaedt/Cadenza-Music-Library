using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

public interface IManagedNotesFileStore
{
    Task<ManagedNotesFileInspection> InspectAsync(
        string folderPath,
        CancellationToken cancellationToken = default);

    Task<ManagedNotesFileWriteResult> WriteAsync(
        ManagedNotesWriteRequest request,
        CancellationToken cancellationToken = default);
}
