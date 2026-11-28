using Cadenza.Application.Abstractions;
using Cadenza.Application.Models;

namespace Cadenza.Application.Services;

// Coordinates catalog imports with scans and journal recovery while keeping export and preview read-only.
public sealed class CadenzaBackupOperations(
    ICadenzaBackupService backupService,
    IAudioLocationOperationAdmission operationAdmission,
    IAudioLocationSnapshotPublisher? snapshotPublisher = null,
    GenreCatalog? genres = null)
{
    // Exports the current catalog through the configured native backup implementation.
    public Task ExportAsync(string filePath, CancellationToken cancellationToken = default) =>
        backupService.ExportAsync(filePath, cancellationToken);

    // Starts preview preparation with an operation ID that can identify the approved import later.
    public Task<CadenzaIncrementalImportApproval> PrepareIncrementalImportAsync(
        string filePath,
        CancellationToken cancellationToken = default) =>
        backupService.PrepareIncrementalImportAsync(filePath, Guid.NewGuid(), cancellationToken);

    // Creates a new operation identity for the preview incorporating explicitly reviewed legacy matches.
    public Task<CadenzaIncrementalImportApproval?> ReviewLegacyImportMatchesAsync(
        CadenzaIncrementalImportApproval preview,
        IReadOnlyCollection<CadenzaLegacyImportMatch> matches,
        CancellationToken cancellationToken = default) =>
        backupService.ReviewLegacyImportMatchesAsync(preview, matches, Guid.NewGuid(), cancellationToken);

    // Prepares and applies a replacement for the explicit startup or maintenance import path.
    public async Task<CadenzaReplacementResult> ReplaceFromImportFileAsync(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        var preview = await PrepareReplacementAsync(filePath, cancellationToken);
        return await ApplyReplacementAsync(preview, cancellationToken);
    }

    // Builds a validated replacement preview before the host or dialog authorizes applying it.
    public Task<CadenzaReplacementPreview> PrepareReplacementAsync(
        string filePath,
        CancellationToken cancellationToken = default) =>
        backupService.PrepareReplacementAsync(filePath, cancellationToken);

    // Commits the prepared replacement under location admission and refreshes the snapshot afterward.
    public async Task<CadenzaReplacementResult> ApplyReplacementAsync(
        CadenzaReplacementPreview preview,
        CancellationToken cancellationToken = default)
    {
        CadenzaReplacementResult result;
        AudioLocationPublicationResult genreRefresh;
        await using (await operationAdmission.AcquireAsync(cancellationToken))
        {
            result = await backupService.ApplyReplacementAsync(preview, cancellationToken);
            genreRefresh = await RefreshGenresAsync(cancellationToken);
        }

        return result with { Publication = await PublishAsync(genreRefresh, cancellationToken) };
    }

    // Publishes the snapshot after a committed incremental import and returns other outcomes for review or retry.
    public async Task<CadenzaIncrementalImportOutcome> ApplyIncrementalImportAsync(
        CadenzaIncrementalImportApproval approval,
        CancellationToken cancellationToken = default)
    {
        CadenzaIncrementalImportOutcome outcome;
        AudioLocationPublicationResult genreRefresh = AudioLocationPublicationResult.Success;
        await using (await operationAdmission.AcquireAsync(cancellationToken))
        {
            outcome = await backupService.ApplyIncrementalImportAsync(approval, cancellationToken);
            if (outcome.Result is { AddedGenreCount: > 0 })
            {
                genreRefresh = await RefreshGenresAsync(cancellationToken);
            }
        }

        if (outcome.Result is not { AppliedCount: > 0 } result)
        {
            return outcome;
        }

        return outcome with { Result = result with { Publication = await PublishAsync(genreRefresh, cancellationToken) } };
    }

    private async Task<AudioLocationPublicationResult> RefreshGenresAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (genres is not null)
            {
                await genres.LoadAsync(cancellationToken);
            }
            return AudioLocationPublicationResult.Success;
        }
        catch (Exception exception)
        {
            return AudioLocationPublicationResult.Warning($"Cadenza could not reload the saved genres. {exception.Message}");
        }
    }

    private async Task<AudioLocationPublicationResult> PublishAsync(
        AudioLocationPublicationResult genreRefresh, CancellationToken cancellationToken)
    {
        var locations = snapshotPublisher is not null
            ? await snapshotPublisher.PublishAsync(cancellationToken) : AudioLocationPublicationResult.Success;
        if (genreRefresh.Succeeded)
        {
            return locations;
        }
        return locations.Succeeded ? genreRefresh
            : AudioLocationPublicationResult.Warning($"{genreRefresh.WarningMessage}{Environment.NewLine}{locations.WarningMessage}");
    }
}
