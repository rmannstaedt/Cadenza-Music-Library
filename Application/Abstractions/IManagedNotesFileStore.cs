using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Application.Abstractions;

public interface IManagedNotesFileStore
{
    Task<ManagedNotesFileInspection> InspectAsync(
        string folderPath,
        CancellationToken cancellationToken = default);

    Task<ManagedNotesFileWriteResult> WriteAsync(
        ManagedNotesWriteRequest request,
        CancellationToken cancellationToken = default);
}
