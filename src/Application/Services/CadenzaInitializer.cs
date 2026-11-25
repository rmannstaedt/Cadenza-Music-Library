using Microsoft.Extensions.Options;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Options;

namespace Cadenza.Application.Services;

// Prepares the catalog and recovers pending folder work before applying its startup import and storage configuration.
public sealed class CadenzaInitializer : ICadenzaInitializer
{
    private readonly IMusicDatabaseMigrator databaseMigrator;
    private readonly IDiscRepository discRepository;
    private readonly CadenzaBackupOperations backupOperations;
    private readonly IStartupImportFilePathProvider startupImportFilePathProvider;
    private readonly IAudioLocationOperationAdmission operationAdmission;
    private readonly IAudioFolderTransformationExecutionService? transformationExecutionService;
    private readonly IAudioStorageRootSynchronizer? audioStorageRootSynchronizer;
    private readonly AudioStorageOptions? audioStorageOptions;
    private readonly CadenzaImportOptions importOptions;

    // Connects startup orchestration to migration, replacement, recovery, and configured roots.
    public CadenzaInitializer(
        IMusicDatabaseMigrator databaseMigrator,
        IDiscRepository discRepository,
        CadenzaBackupOperations backupOperations,
        IStartupImportFilePathProvider startupImportFilePathProvider,
        IOptions<CadenzaImportOptions> importOptions,
        IAudioLocationOperationAdmission operationAdmission,
        IAudioFolderTransformationExecutionService? transformationExecutionService = null,
        IAudioStorageRootSynchronizer? audioStorageRootSynchronizer = null,
        IOptions<AudioStorageOptions>? audioStorageOptions = null)
    {
        this.databaseMigrator = databaseMigrator;
        this.discRepository = discRepository;
        this.backupOperations = backupOperations;
        this.startupImportFilePathProvider = startupImportFilePathProvider;
        this.importOptions = importOptions.Value;
        this.operationAdmission = operationAdmission;
        this.transformationExecutionService = transformationExecutionService;
        this.audioStorageRootSynchronizer = audioStorageRootSynchronizer;
        this.audioStorageOptions = audioStorageOptions?.Value;
    }

    // Migrates the schema, accounts for interrupted operations, and returns the effective storage and import outcomes.
    public async Task<CadenzaInitializationResult> InitializeAsync(CancellationToken cancellationToken = default)
    {
        await databaseMigrator.MigrateAsync(cancellationToken);

        // Recover with the last persisted binding before applying any new root settings.
        var recoveryProblem = await FindRecoveryProblemAsync(cancellationToken);
        if (recoveryProblem is not null)
        {
            var storage = await ReadStorageOutcomeAsync(requested: null, recoveryProblem, cancellationToken);
            return new CadenzaInitializationResult(storage, null);
        }

        AudioStorageApplyResult? storageOutcome = null;
        if (audioStorageRootSynchronizer is not null && audioStorageOptions is not null)
        {
            IReadOnlyCollection<AudioStorageRoot>? requested = null;
            string? applyProblem = null;
            try
            {
                requested = AudioGenreStorageCatalog.CreateConfiguredRoots(audioStorageOptions);
                await using var lease = await operationAdmission.AcquireAsync(cancellationToken, waitForAvailability: true);
                await audioStorageRootSynchronizer.SynchronizeAsync(requested, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                applyProblem = exception.Message;
            }

            storageOutcome = await ReadStorageOutcomeAsync(requested, applyProblem, cancellationToken);
        }

        var replacement = await InitializeCatalogAsync(cancellationToken);
        return new CadenzaInitializationResult(storageOutcome, replacement);
    }

    // Finds recovery evidence that should defer root remapping until the original paths can be verified.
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
                ? "Recover the interrupted folder operation before applying new audio storage settings."
                : null;
        }
        catch (Exception exception) when (audioStorageRootSynchronizer is not null
            && audioStorageOptions is not null && exception is not OperationCanceledException)
        {
            return $"Audio folder recovery prevented the storage settings from applying. {exception.Message}";
        }
    }

    // Reads back SQL bindings so the startup result reflects the actual storage available to the workspace.
    private async Task<AudioStorageApplyResult?> ReadStorageOutcomeAsync(
        IReadOnlyCollection<AudioStorageRoot>? requested,
        string? applyProblem,
        CancellationToken cancellationToken)
    {
        if (audioStorageRootSynchronizer is null || audioStorageOptions is null)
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
            await discRepository.HasAnyAsync(cancellationToken);
            var verificationProblem = $"Cadenza could not verify the current SQL audio storage folders. {exception.Message}";
            return new AudioStorageApplyResult(audioStorageOptions, null,
                applyProblem is null ? verificationProblem : $"{applyProblem} {verificationProblem}");
        }

        if (requested is not null)
        {
            var matches = AudioStorageRootBinding.HaveSameBindings(
                committed.Where(binding => binding.IsEnabled).Select(binding => binding.Root), requested);
            applyProblem = matches ? null : applyProblem ?? "The committed SQL audio storage folders differ from the request.";
        }

        return new AudioStorageApplyResult(audioStorageOptions, committed, applyProblem);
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

        if (await discRepository.HasAnyAsync(cancellationToken))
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
