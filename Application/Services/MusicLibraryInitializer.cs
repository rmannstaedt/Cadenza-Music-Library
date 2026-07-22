using Microsoft.Extensions.Options;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Application.Options;

namespace MusicLibrary.Application.Services;

public sealed class MusicLibraryInitializer : IMusicLibraryInitializer
{
    private readonly IMusicDatabaseMigrator databaseMigrator;
    private readonly IDiscRepository discRepository;
    private readonly IMusicLibraryBackupService backupService;
    private readonly IStartupImportFilePathProvider startupImportFilePathProvider;
    private readonly IAudioFolderTransformationExecutionService? transformationExecutionService;
    private readonly IAudioStorageRootSynchronizer? audioStorageRootSynchronizer;
    private readonly AudioStorageOptions? audioStorageOptions;
    private readonly IAudioLocationSnapshotPublisher? snapshotPublisher;
    private readonly MusicLibraryImportOptions importOptions;

    public MusicLibraryInitializer(
        IMusicDatabaseMigrator databaseMigrator,
        IDiscRepository discRepository,
        IMusicLibraryBackupService backupService,
        IStartupImportFilePathProvider startupImportFilePathProvider,
        IOptions<MusicLibraryImportOptions> importOptions,
        IAudioFolderTransformationExecutionService? transformationExecutionService = null,
        IAudioStorageRootSynchronizer? audioStorageRootSynchronizer = null,
        IOptions<AudioStorageOptions>? audioStorageOptions = null,
        IAudioLocationSnapshotPublisher? snapshotPublisher = null)
    {
        this.databaseMigrator = databaseMigrator;
        this.discRepository = discRepository;
        this.backupService = backupService;
        this.startupImportFilePathProvider = startupImportFilePathProvider;
        this.importOptions = importOptions.Value;
        this.transformationExecutionService = transformationExecutionService;
        this.audioStorageRootSynchronizer = audioStorageRootSynchronizer;
        this.audioStorageOptions = audioStorageOptions?.Value;
        this.snapshotPublisher = snapshotPublisher;
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await databaseMigrator.MigrateAsync(cancellationToken);

        if (audioStorageRootSynchronizer is not null && audioStorageOptions is not null)
        {
            await audioStorageRootSynchronizer.SynchronizeAsync(
                AudioGenreStorageCatalog.CreateConfiguredRoots(audioStorageOptions),
                cancellationToken);
        }

        if (transformationExecutionService is not null)
        {
            await transformationExecutionService.RecoverIncompleteAsync(cancellationToken);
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

            await backupService.ReplaceFromImportFileAsync(replacementFilePath, cancellationToken);
            await PublishSnapshotAsync(cancellationToken);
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

        await backupService.ReplaceFromImportFileAsync(importFilePath, cancellationToken);
        await PublishSnapshotAsync(cancellationToken);
    }

    private Task PublishSnapshotAsync(CancellationToken cancellationToken) =>
        snapshotPublisher?.PublishAsync(cancellationToken) ?? Task.CompletedTask;
}
