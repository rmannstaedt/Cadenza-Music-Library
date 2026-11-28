using Microsoft.Extensions.Options;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Options;

namespace Cadenza.Application.Services;

// Prepares the catalog, recovers pending folder work, and adopts older audio sources before optional startup import.
public sealed class CadenzaInitializer : ICadenzaInitializer
{
    private readonly IMusicDatabaseMigrator databaseMigrator;
    private readonly IDiscReader discReader;
    private readonly CadenzaBackupOperations backupOperations;
    private readonly IStartupImportFilePathProvider startupImportFilePathProvider;
    private readonly IAudioLocationOperationAdmission operationAdmission;
    private readonly IAudioFolderTransformationExecutionService? transformationExecutionService;
    private readonly IAudioStorageRootSynchronizer? audioStorageRootSynchronizer;
    private readonly IAudioSourceAdoption? sourceAdoption;
    private readonly string? legacyStagingBasePath;
    private readonly CadenzaImportOptions importOptions;
    private readonly GenreCatalog? genreCatalog;

    // Connects startup orchestration to migration, replacement, recovery, and configured roots.
    public CadenzaInitializer(
        IMusicDatabaseMigrator databaseMigrator,
        IDiscReader discReader,
        CadenzaBackupOperations backupOperations,
        IStartupImportFilePathProvider startupImportFilePathProvider,
        IOptions<CadenzaImportOptions> importOptions,
        IAudioLocationOperationAdmission operationAdmission,
        IAudioFolderTransformationExecutionService? transformationExecutionService = null,
        IAudioStorageRootSynchronizer? audioStorageRootSynchronizer = null,
        IOptions<AudioStorageOptions>? audioStorageOptions = null,
        GenreCatalog? genreCatalog = null,
        IAudioSourceAdoption? sourceAdoption = null)
    {
        this.databaseMigrator = databaseMigrator;
        this.discReader = discReader;
        this.backupOperations = backupOperations;
        this.startupImportFilePathProvider = startupImportFilePathProvider;
        this.importOptions = importOptions.Value;
        this.operationAdmission = operationAdmission;
        this.transformationExecutionService = transformationExecutionService;
        this.audioStorageRootSynchronizer = audioStorageRootSynchronizer;
        this.sourceAdoption = sourceAdoption;
        legacyStagingBasePath = audioStorageOptions?.Value.StagingBasePath;
        this.genreCatalog = genreCatalog;
    }

    // Migrates the schema, accounts for interrupted operations, and returns the effective storage and import outcomes.
    public async Task<CadenzaInitializationResult> InitializeAsync(CancellationToken cancellationToken = default)
    {
        await databaseMigrator.MigrateAsync(cancellationToken);
        if (genreCatalog is not null)
        {
            await genreCatalog.LoadAsync(cancellationToken);
        }

        // A started rename must be recovered against the original binding before source adoption.
        var recoveryProblem = await FindRecoveryProblemAsync(cancellationToken);
        if (recoveryProblem is not null)
        {
            var storage = await ReadStorageOutcomeAsync(recoveryProblem, review: null, cancellationToken);
            return new CadenzaInitializationResult(storage, null);
        }

        AudioSourceStartupState? storageOutcome = null;
        if (sourceAdoption is not null)
        {
            try
            {
                await using var lease = await operationAdmission.AcquireAsync(cancellationToken, waitForAvailability: true);
                var adopted = await sourceAdoption.AdoptAsync(legacyStagingBasePath, cancellationToken);
                storageOutcome = new AudioSourceStartupState(adopted.Bindings, Review: adopted.Review);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                storageOutcome = await ReadStorageOutcomeAsync(
                    $"Cadenza could not adopt the former audio sources. {exception.Message}", review: null, cancellationToken);
            }
        }

        var replacement = await InitializeCatalogAsync(cancellationToken);
        if (replacement is not null && storageOutcome is not null)
        {
            storageOutcome = await ReadStorageOutcomeAsync(storageOutcome.FailureMessage, storageOutcome.Review, cancellationToken);
        }
        return new CadenzaInitializationResult(storageOutcome, replacement);
    }

    // Finds unresolved recovery evidence before touching source or catalog configuration.
    private async Task<string?> FindRecoveryProblemAsync(CancellationToken cancellationToken)
    {
        if (transformationExecutionService is null)
        {
            return null;
        }

        try
        {
            var recovery = await transformationExecutionService.RecoverIncompleteAsync(cancellationToken);
            return recovery.Any(result => result.State == AudioFolderOperationState.Interrupted)
                ? "Recover the interrupted folder operation before updating audio sources."
                : null;
        }
        catch (Exception exception) when (audioStorageRootSynchronizer is not null && exception is not OperationCanceledException)
        {
            return $"Cadenza could not finish audio folder recovery. {exception.Message}";
        }
    }

    // Reads back SQL bindings so the startup result reflects the actual storage available to the workspace.
    private async Task<AudioSourceStartupState?> ReadStorageOutcomeAsync(
        string? problem,
        AudioSourceReview? review,
        CancellationToken cancellationToken)
    {
        if (audioStorageRootSynchronizer is null)
        {
            return null;
        }

        IReadOnlyList<AudioStorageBinding> committed;
        try
        {
            committed = await audioStorageRootSynchronizer.ReadCommittedBindingsAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Recheck the catalog itself so connectivity failures still go through Database Setup.
            await discReader.HasAnyAsync(cancellationToken);
            var verificationProblem = $"Cadenza could not verify the current SQL audio storage folders. {exception.Message}";
            return new AudioSourceStartupState(null,
                problem is null ? verificationProblem : $"{problem} {verificationProblem}", review);
        }
        return new AudioSourceStartupState(committed, problem, review);
    }

    // Applies configured startup import only when its source and the current catalog state allow it.
    private async Task<CadenzaReplacementResult?> InitializeCatalogAsync(CancellationToken cancellationToken)
    {

        if (importOptions.ReplaceDatabaseFromCsvOnStartup)
        {
            var replacementFilePath = await startupImportFilePathProvider.SelectImportFilePathAsync(cancellationToken);

            if (string.IsNullOrWhiteSpace(replacementFilePath))
            {
                return null;
            }

            return await backupOperations.ReplaceFromImportFileAsync(replacementFilePath, cancellationToken);
        }

        if (!importOptions.ImportOnStartupWhenDatabaseIsEmpty)
        {
            return null;
        }

        if (await discReader.HasAnyAsync(cancellationToken))
        {
            return null;
        }

        var importFilePath = await startupImportFilePathProvider.SelectImportFilePathAsync(cancellationToken);

        if (string.IsNullOrWhiteSpace(importFilePath))
        {
            return null;
        }

        return await backupOperations.ReplaceFromImportFileAsync(importFilePath, cancellationToken);
    }

}
