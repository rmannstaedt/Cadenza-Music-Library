namespace MusicLibrary.Application.Abstractions;

using MusicLibrary.Application.Models;

public interface IMusicLibraryBackupService
{
    Task ExportAsync(string filePath, CancellationToken cancellationToken = default);

    Task ReplaceFromBackupAsync(string filePath, CancellationToken cancellationToken = default);

    Task ReplaceFromImportFileAsync(string filePath, CancellationToken cancellationToken = default);

    Task<MusicLibraryBackupImportResult> PreviewNewOrModifiedFromBackupAsync(
        string filePath,
        CancellationToken cancellationToken = default);

    Task<MusicLibraryBackupImportResult> ImportNewOrModifiedFromBackupAsync(
        string filePath,
        CancellationToken cancellationToken = default);
}
