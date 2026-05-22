using System.IO;
using Microsoft.Extensions.Options;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Options;

namespace MusicLibrary.Application.Services;

public sealed class MusicLibraryInitializer : IMusicLibraryInitializer
{
    private readonly IMusicDatabaseMigrator databaseMigrator;
    private readonly IDiscRepository discRepository;
    private readonly IMusicImportService musicImportService;
    private readonly IStartupCsvImportPathProvider startupCsvImportPathProvider;
    private readonly MusicLibraryImportOptions importOptions;

    public MusicLibraryInitializer(
        IMusicDatabaseMigrator databaseMigrator,
        IDiscRepository discRepository,
        IMusicImportService musicImportService,
        IStartupCsvImportPathProvider startupCsvImportPathProvider,
        IOptions<MusicLibraryImportOptions> importOptions)
    {
        this.databaseMigrator = databaseMigrator;
        this.discRepository = discRepository;
        this.musicImportService = musicImportService;
        this.startupCsvImportPathProvider = startupCsvImportPathProvider;
        this.importOptions = importOptions.Value;
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await databaseMigrator.MigrateAsync(cancellationToken);

        if (importOptions.ReplaceDatabaseFromCsvOnStartup)
        {
            var replacementCsvPath = ResolvePath(importOptions.SourceCsvPath);
            var replacementDiscs = await musicImportService.ImportAsync(replacementCsvPath, cancellationToken);
            await discRepository.ReplaceAllAsync(replacementDiscs, cancellationToken);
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

        var csvPath = await startupCsvImportPathProvider.SelectCsvPathAsync(
            importOptions.SourceCsvPath,
            cancellationToken);

        if (string.IsNullOrWhiteSpace(csvPath))
        {
            return;
        }

        var discs = await musicImportService.ImportAsync(csvPath, cancellationToken);

        if (discs.Count == 0)
        {
            return;
        }

        await discRepository.AddRangeAsync(discs, cancellationToken);
    }

    private static string ResolvePath(string configuredPath)
    {
        if (Path.IsPathRooted(configuredPath))
        {
            return configuredPath;
        }

        return Path.Combine(AppContext.BaseDirectory, configuredPath);
    }
}
