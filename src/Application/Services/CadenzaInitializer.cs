using Microsoft.Extensions.Options;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Options;

namespace Cadenza.Application.Services;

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

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await databaseMigrator.MigrateAsync(cancellationToken);

        // Recover with the last persisted binding before applying any new root settings.
        if (transformationExecutionService is not null)
        {
            var recovery = await transformationExecutionService.RecoverIncompleteAsync(cancellationToken);
            if (recovery.Any(result => result.State == AudioFolderOperationState.Interrupted))
            {
                // Keep the existing roots and catalog available for browsing until recovery succeeds.
                return;
            }
        }

        if (audioStorageRootSynchronizer is not null && audioStorageOptions is not null)
        {
            await using var lease = await operationAdmission.AcquireAsync(cancellationToken, waitForAvailability: true);
            await audioStorageRootSynchronizer.SynchronizeAsync(
                AudioGenreStorageCatalog.CreateConfiguredRoots(audioStorageOptions),
                cancellationToken);
        }

        await InitializeCatalogAsync(cancellationToken);
    }

    private async Task InitializeCatalogAsync(CancellationToken cancellationToken)
    {

        if (importOptions.ReplaceDatabaseFromCsvOnStartup)
        {
            var replacementFilePath = await startupImportFilePathProvider.SelectImportFilePathAsync(cancellationToken);

            if (string.IsNullOrWhiteSpace(replacementFilePath))
            {
                return;
            }

            await backupOperations.ReplaceFromImportFileAsync(replacementFilePath, cancellationToken);
            return;
        }

        if (!importOptions.ImportOnStartupWhenDatabaseIsEmpty)
        {
            return;
        }

        if (await discRepository.HasAnyAsync(cancellationToken))
        {
            return;
        }

        var importFilePath = await startupImportFilePathProvider.SelectImportFilePathAsync(cancellationToken);

        if (string.IsNullOrWhiteSpace(importFilePath))
        {
            return;
        }

        await backupOperations.ReplaceFromImportFileAsync(importFilePath, cancellationToken);
    }

}
