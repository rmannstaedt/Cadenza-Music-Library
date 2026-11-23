namespace Cadenza.Application.Abstractions;

using Cadenza.Application.Models;

public interface ICadenzaBackupService
{
    Task ExportAsync(string filePath, CancellationToken cancellationToken = default);

    Task ReplaceFromBackupAsync(string filePath, CancellationToken cancellationToken = default);

    Task ReplaceFromImportFileAsync(string filePath, CancellationToken cancellationToken = default);

    Task<CadenzaIncrementalImportApproval> PrepareIncrementalImportAsync(
        string filePath,
        Guid operationId,
        CancellationToken cancellationToken = default);

    Task<CadenzaIncrementalImportApproval?> ReviewLegacyImportMatchesAsync(
        CadenzaIncrementalImportApproval preview,
        IReadOnlyCollection<CadenzaLegacyImportMatch> matches,
        Guid operationId,
        CancellationToken cancellationToken = default);

    Task<CadenzaIncrementalImportOutcome> ApplyIncrementalImportAsync(
        CadenzaIncrementalImportApproval approval,
        CancellationToken cancellationToken = default);
}
