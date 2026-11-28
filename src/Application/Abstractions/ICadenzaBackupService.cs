namespace Cadenza.Application.Abstractions;

using Cadenza.Application.Models;

// Defines the native backup and reviewed import operations available to startup and the backup UI.
public interface ICadenzaBackupService
{
    // Writes a native backup from one consistent catalog state.
    Task ExportAsync(string filePath, CancellationToken cancellationToken = default);

    // Validates the input and prepares the replacement for approval before the existing catalog is touched.
    Task<CadenzaReplacementPreview> PrepareReplacementAsync(
        string filePath, CancellationToken cancellationToken = default);

    // Applies the prepared replacement and returns any repair issues the recovered catalog carries.
    Task<CadenzaReplacementResult> ApplyReplacementAsync(
        CadenzaReplacementPreview preview, CancellationToken cancellationToken = default);

    // Previews portable-identity changes and records the evidence needed to approve an incremental import.
    Task<CadenzaIncrementalImportApproval> PrepareIncrementalImportAsync(
        string filePath,
        Guid operationId,
        CancellationToken cancellationToken = default);

    // Revises the preview with the explicitly reviewed legacy identity matches.
    Task<CadenzaIncrementalImportApproval?> ReviewLegacyImportMatchesAsync(
        CadenzaIncrementalImportApproval preview,
        IReadOnlyCollection<CadenzaLegacyImportMatch> matches,
        Guid operationId,
        CancellationToken cancellationToken = default);

    // Applies the reviewed changes and returns the durable outcome for the approved operation.
    Task<CadenzaIncrementalImportOutcome> ApplyIncrementalImportAsync(
        CadenzaIncrementalImportApproval approval,
        CancellationToken cancellationToken = default);
}
