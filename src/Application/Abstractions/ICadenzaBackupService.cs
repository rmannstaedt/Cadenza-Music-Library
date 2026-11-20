namespace Cadenza.Application.Abstractions;

using Cadenza.Application.Models;

public interface ICadenzaBackupService
{
    Task ExportAsync(string filePath, CancellationToken cancellationToken = default);

    Task ReplaceFromBackupAsync(string filePath, CancellationToken cancellationToken = default);

    Task ReplaceFromImportFileAsync(string filePath, CancellationToken cancellationToken = default);

    Task<CadenzaBackupImportResult> PreviewNewOrModifiedFromBackupAsync(
        string filePath,
        CancellationToken cancellationToken = default);

    Task<CadenzaBackupImportResult> ImportNewOrModifiedFromBackupAsync(
        string filePath,
        CancellationToken cancellationToken = default);
}
