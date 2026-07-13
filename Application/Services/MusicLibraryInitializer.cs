using Microsoft.Extensions.Options;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Options;

namespace MusicLibrary.Application.Services;

public sealed class MusicLibraryInitializer : IMusicLibraryInitializer
{
    private readonly IMusicDatabaseMigrator databaseMigrator;
    private readonly IDiscRepository discRepository;
    private readonly IMusicLibraryBackupService backupService;
    private readonly IStartupImportFilePathProvider startupImportFilePathProvider;
    private readonly IAudioLocationSnapshot? audioLocationSnapshot;
    private readonly MusicLibraryImportOptions importOptions;

    public MusicLibraryInitializer(
        IMusicDatabaseMigrator databaseMigrator,
        IDiscRepository discRepository,
        IMusicLibraryBackupService backupService,
        IStartupImportFilePathProvider startupImportFilePathProvider,
        IOptions<MusicLibraryImportOptions> importOptions,
        IAudioLocationSnapshot? audioLocationSnapshot = null)
    {
        this.databaseMigrator = databaseMigrator;
        this.discRepository = discRepository;
        this.backupService = backupService;
        this.startupImportFilePathProvider = startupImportFilePathProvider;
        this.importOptions = importOptions.Value;
        this.audioLocationSnapshot = audioLocationSnapshot;
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await databaseMigrator.MigrateAsync(cancellationToken);

        try
        {
            await InitializeCatalogAsync(cancellationToken);
        }
        finally
        {
            if (audioLocationSnapshot is not null)
            {
                await audioLocationSnapshot.RefreshAsync(cancellationToken);
            }
        }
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
    }
}
