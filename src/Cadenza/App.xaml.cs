using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Data.SqlClient;
using System.Data.Common;
using System.IO;
using System.Windows;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Options;
using Cadenza.Application.Services;
using Cadenza.Infrastructure.Backup;
using Cadenza.Infrastructure.Import;
using Cadenza.Infrastructure.Filesystem;
using Cadenza.Infrastructure.Persistence;
using Cadenza.Presentation.Services;
using Cadenza.Presentation.ViewModels;

namespace Cadenza
{
    public partial class App : System.Windows.Application
    {
        private const string ProductionInstanceMutexName = @"Local\visualtech.dk.Cadenza.SingleInstance";
        private const string LegacyProductionInstanceMutexName = @"Local\visualtech.dk.MusicLibrary.SingleInstance";
        private const string UiTestInstanceMutexName = @"Local\visualtech.dk.Cadenza.UiTest.SingleInstance";
        private const string StartupScanWorkerMutexPrefix =
            @"Local\visualtech.dk.Cadenza.StartupScanWorker.";

        private readonly SingleInstanceApplicationGate singleInstanceGate;
        private IHost? host;

        public App()
        {
            var isWorkerProcess = StartupAudioScanWorkerProtocol.IsWorkerProcess();
            var isUiTestMode = IsUiTestMode();
            var mutexName = isWorkerProcess
                ? StartupScanWorkerMutexPrefix + Environment.ProcessId
                : isUiTestMode ? UiTestInstanceMutexName : ProductionInstanceMutexName;
            singleInstanceGate = isWorkerProcess || isUiTestMode
                ? new SingleInstanceApplicationGate(mutexName)
                : new SingleInstanceApplicationGate(mutexName, LegacyProductionInstanceMutexName);

            if (singleInstanceGate.IsPrimaryInstance)
            {
                if (!isUiTestMode)
                {
                    UserSettingsDirectory.MigrateLegacySettings();
                }

                host = BuildHost();
            }
        }

        private static IHost BuildHost()
        {
            return Host.CreateDefaultBuilder()
                .ConfigureAppConfiguration(configuration =>
                {
                    configuration.Sources.Clear();
                    configuration.SetBasePath(AppContext.BaseDirectory);
                    configuration.AddJsonFile(UserConfigurationPaths.AppSettingsPath, optional: true, reloadOnChange: false);
                })
                .ConfigureServices((context, services) =>
                {
                    if (IsUiTestMode())
                    {
                        services.AddSingleton<ICadenzaInitializer, UiTestCadenzaInitializer>();
                        services.AddSingleton<ICadenzaQueryService, UiTestCadenzaQueryService>();
                        services.AddSingleton<ICadenzaEditingService, UiTestCadenzaEditingService>();
                        services.AddSingleton<IUserSettingsStore, UiTestUserSettingsStore>();
                        services.AddSingleton<UiTestAudioLocationState>();
                        services.AddSingleton<IAudioLocationSnapshot>(provider =>
                            provider.GetRequiredService<UiTestAudioLocationState>());
                        services.AddSingleton<IAudioFileLocationRepository>(provider =>
                            provider.GetRequiredService<UiTestAudioLocationState>());
                        services.AddSingleton<IAudioLocationSnapshotPublisher, AudioLocationSnapshotPublisher>();
                        services.AddSingleton<IAudioLocationMaintenanceService, AudioLocationMaintenanceService>();
                        services.AddSingleton<IAudioLocationScanService, UiTestAudioLocationScanService>();
                        services.AddSingleton<IAudioLocationScanBatchGate, AudioLocationScanBatchGate>();
                        services.AddSingleton<IAudioLocationStartupScanService, CompletedAudioLocationStartupScanService>();
                        services.AddSingleton<AudioFolderNameParser>();
                        services.AddSingleton<AudioFolderNameFormatter>();
                        services.AddSingleton<AudioFolderTransformationPlanner>();
                        services.AddSingleton<IAudioFolderTransformationInspector, UiTestAudioFolderTransformationInspector>();
                        services.AddSingleton<IAudioFolderTransformationPlanningService, AudioFolderTransformationPlanningService>();
                        services.AddSingleton<IAudioFolderTransformationExecutionService, UiTestAudioFolderTransformationExecutionService>();
                        services.AddSingleton<IPathRevealService, UiTestPathRevealService>();
                        services.AddSingleton<IExternalAudioPlayerService, UiTestExternalAudioPlayerService>();
                        services.AddSingleton<IManagedNotesService, UiTestManagedNotesService>();
                        services.AddSingleton<AudioLocationPresentationService>();
                        services.AddSingleton<IUiRenderScheduler, WpfUiRenderScheduler>();
                        services.AddSingleton(provider => new LibraryRowsLoader(
                            provider.GetRequiredService<ICadenzaQueryService>(),
                            provider.GetRequiredService<IUiRenderScheduler>(),
                            () => provider.GetRequiredService<AudioLocationPresentationService>().Current));
                        services.AddSingleton<IEditorSelectionChangePrompt, WpfEditorSelectionChangePrompt>();
                        services.AddSingleton<IDeleteConfirmationPrompt, WpfDeleteConfirmationPrompt>();
                        services.AddSingleton<IAudioLocationForgetConfirmationPrompt, WpfAudioLocationForgetConfirmationPrompt>();
                        services.AddSingleton<FolderTreeWorkspaceFactory>();
                        services.AddSingleton<DiscEditorWorkspaceFactory>();
                        services.AddSingleton<MainWindowWorkspaceFactory>();
                        services.AddSingleton(provider => new MainWindowViewModel(
                            provider.GetRequiredService<ICadenzaQueryService>(),
                            provider.GetRequiredService<IUserSettingsStore>(),
                            provider.GetRequiredService<MainWindowWorkspaceFactory>(),
                            provider.GetService<IEditorSelectionChangePrompt>(),
                            provider.GetService<IUiRenderScheduler>(),
                            provider.GetService<LibraryRowsLoader>(),
                            audioLocations: provider.GetService<AudioLocationPresentationService>(),
                            pathRevealService: provider.GetService<IPathRevealService>(),
                            externalAudioPlayerService: provider.GetService<IExternalAudioPlayerService>()));
                        services.AddSingleton<MainWindow>();
                        return;
                    }

                    var connectionString = context.Configuration.GetCadenzaConnectionString()
                        ?? DatabaseConnectionDefaults.ConnectionString;

                    services.Configure<CadenzaImportOptions>(options =>
                        CadenzaConfiguration.BindImportOptions(context.Configuration, options));
                    var audioStorageSection = context.Configuration.GetSection(AudioStorageOptions.SectionName);
                    var defaultAudioStorage = DefaultAudioStoragePaths.CreateOptions();
                    services.Configure<AudioStorageOptions>(options =>
                    {
                        options.CuratedBasePath = audioStorageSection[nameof(AudioStorageOptions.CuratedBasePath)]
                            ?? defaultAudioStorage.CuratedBasePath;
                        options.SecondaryBasePath = audioStorageSection[nameof(AudioStorageOptions.SecondaryBasePath)]
                            ?? defaultAudioStorage.SecondaryBasePath;
                        options.StagingBasePath = audioStorageSection[nameof(AudioStorageOptions.StagingBasePath)]
                            ?? defaultAudioStorage.StagingBasePath;
                    });

                    services.AddDbContextFactory<CadenzaDbContext>(options =>
                    {
                        options.UseSqlServer(
                            connectionString,
                            sqlServerOptions => sqlServerOptions
                                .UseCompatibilityLevel(CadenzaDbContext.SqlServerCompatibilityLevel)
                                .EnableRetryOnFailure());
                    });

                    services.AddScoped<IMusicDatabaseMigrator, EfCoreMusicDatabaseMigrator>();
                    services.AddSingleton<IDiscRepository, DiscRepository>();
                    services.AddSingleton<ILibraryViewRowSource, EfCoreLibraryViewRowSource>();
                    services.AddSingleton<IMusicImportService, CsvMusicImportService>();
                    services.AddSingleton<ICadenzaBackupService, CadenzaBackupService>();
                    services.AddSingleton<AudioFolderNameParser>();
                    services.AddSingleton<AudioFolderNameFormatter>();
                    services.AddSingleton<AudioFolderTransformationPlanner>();
                    services.AddSingleton<AudioTrackFileNameParser>();
                    services.AddSingleton<IAudioFileLocationRepository, AudioFileLocationRepository>();
                    services.AddSingleton<IAudioStorageRootSynchronizer, AudioStorageRootSynchronizer>();
                    services.AddSingleton<IAudioLocationSnapshot, AudioLocationSnapshot>();
                    services.AddSingleton<IAudioLocationSnapshotPublisher, AudioLocationSnapshotPublisher>();
                    services.AddSingleton<IAudioLocationMaintenanceService, AudioLocationMaintenanceService>();
                    services.AddSingleton<IAudioFilesystemReader, WindowsAudioFilesystemReader>();
                    services.AddSingleton<IAudioLocationScanService, AudioLocationScanService>();
                    services.AddSingleton<IAudioLocationScanBatchGate, AudioLocationScanBatchGate>();
                    if (StartupAudioScanWorkerProtocol.IsWorkerProcess())
                    {
                        services.AddSingleton<IAudioLocationStartupScanService, AudioLocationStartupScanService>();
                    }
                    else
                    {
                        services.AddSingleton<
                            IAudioLocationStartupScanService,
                            OutOfProcessAudioLocationStartupScanService>();
                    }
                    services.AddSingleton<IAudioFolderTransformationInspector, WindowsAudioFolderTransformationInspector>();
                    services.AddSingleton<IAudioFolderTransformationPlanningService, AudioFolderTransformationPlanningService>();
                    services.AddSingleton<IAudioFolderMutationAdapter, WindowsAudioFolderMutationAdapter>();
                    services.AddSingleton<IAudioFolderOperationRepository, AudioFolderOperationRepository>();
                    services.AddSingleton<IAudioFolderTransformationExecutionService, AudioFolderTransformationExecutionService>();
                    services.AddSingleton<IExternalProcessLauncher, WindowsExternalProcessLauncher>();
                    services.AddSingleton<
                        IFileAssociationExecutableResolver,
                        WindowsFileAssociationExecutableResolver>();
                    services.AddSingleton<IPathRevealService, WindowsPathRevealService>();
                    services.AddSingleton<IExternalAudioPlayerService, DefaultMusicPlayerService>();
                    services.AddSingleton<ManagedNotesDocumentRenderer>();
                    services.AddSingleton<IManagedNotesFileStore, WindowsManagedNotesFileStore>();
                    services.AddSingleton<IManagedNotesService, ManagedNotesService>();
                    services.AddSingleton<AudioLocationPresentationService>();
                    services.AddScoped<IStartupImportFilePathProvider, WpfStartupImportFilePathProvider>();
                    services.AddScoped<ICadenzaInitializer, CadenzaInitializer>();
                    services.AddSingleton<ICadenzaQueryService, CadenzaQueryService>();
                    services.AddSingleton<ICadenzaEditingService, CadenzaEditingService>();
                    services.AddSingleton<IUserSettingsStore, JsonUserSettingsStore>();
                    services.AddSingleton<IUiRenderScheduler, WpfUiRenderScheduler>();
                    services.AddSingleton(provider => new LibraryRowsLoader(
                        provider.GetRequiredService<ICadenzaQueryService>(),
                        provider.GetRequiredService<IUiRenderScheduler>(),
                        () => provider.GetRequiredService<AudioLocationPresentationService>().Current));
                    services.AddSingleton<IEditorSelectionChangePrompt, WpfEditorSelectionChangePrompt>();
                    services.AddSingleton<IDeleteConfirmationPrompt, WpfDeleteConfirmationPrompt>();
                    services.AddSingleton<IAudioLocationForgetConfirmationPrompt, WpfAudioLocationForgetConfirmationPrompt>();
                    services.AddSingleton<ILibraryBackupActions, WpfLibraryBackupActions>();
                    services.AddSingleton<IWorkstationSettingsActions, WpfWorkstationSettingsActions>();
                    services.AddSingleton<IApplicationHelpActions, WpfApplicationHelpActions>();
                    services.AddSingleton<FolderTreeWorkspaceFactory>();
                    services.AddSingleton<DiscEditorWorkspaceFactory>();
                    services.AddSingleton<MainWindowWorkspaceFactory>();
                    services.AddSingleton(provider => new MainWindowViewModel(
                        provider.GetRequiredService<ICadenzaQueryService>(),
                        provider.GetRequiredService<IUserSettingsStore>(),
                        provider.GetRequiredService<MainWindowWorkspaceFactory>(),
                        provider.GetService<IEditorSelectionChangePrompt>(),
                        provider.GetService<IUiRenderScheduler>(),
                        provider.GetService<LibraryRowsLoader>(),
                        provider.GetService<ILibraryBackupActions>(),
                        provider.GetService<IWorkstationSettingsActions>(),
                        provider.GetService<IApplicationHelpActions>(),
                        provider.GetService<AudioLocationPresentationService>(),
                        provider.GetService<IPathRevealService>(),
                        provider.GetService<IExternalAudioPlayerService>(),
                        provider.GetService<IAudioLocationSnapshotPublisher>(),
                        AudioGenreStorageCatalog.GetEnabledDataScopes(
                            provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<AudioStorageOptions>>().Value)));
                    services.AddSingleton<MainWindow>();
                })
                .Build();
        }

        protected override async void OnStartup(StartupEventArgs e)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            base.OnStartup(e);

            if (!singleInstanceGate.IsPrimaryInstance)
            {
                MessageBox.Show(
                    "Cadenza is already running.",
                    "Cadenza",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                Shutdown();
                return;
            }

            while (true)
            {
                var currentHost = host ??= BuildHost();

                try
                {
                    await currentHost.StartAsync();

                    if (StartupAudioScanWorkerProtocol.IsWorkerProcess(e.Args))
                    {
                        await RunStartupAudioScanWorkerAsync(currentHost.Services);
                        Shutdown();
                        return;
                    }

                    var textSizeState = currentHost.Services
                        .GetRequiredService<IUserSettingsStore>()
                        .LoadUiState();
                    TypographyResources.Apply(
                        Resources,
                        Math.Clamp(
                            textSizeState?.TextSizeOffset ?? 0,
                            TextSizeSettingsViewModel.MinimumOffset,
                            TextSizeSettingsViewModel.MaximumOffset));

                    using var scope = currentHost.Services.CreateScope();

                    if (e.Args.Contains("--configure-database", StringComparer.OrdinalIgnoreCase))
                    {
                        var currentConnectionString = currentHost.Services
                            .GetRequiredService<IConfiguration>()
                            .GetCadenzaConnectionString()
                            ?? DatabaseConnectionDefaults.ConnectionString;

                        TryConfigureDatabaseConnection(currentConnectionString, initialMessage: null);
                        Shutdown();
                        return;
                    }

                    var configuration = currentHost.Services.GetRequiredService<IConfiguration>();

                    if (!HasConfiguredCadenzaConnection(configuration))
                    {
                        await StopAndDisposeHostAsync();

                        if (!TryConfigureDatabaseConnection(
                            DatabaseConnectionDefaults.ConnectionString,
                            "Select the SQL Server database Cadenza should use. The values shown are only a suggestion."))
                        {
                            Shutdown();
                            return;
                        }

                        continue;
                    }

                    if (HasReplaceFromFileArgument(e.Args))
                    {
                        await ReplaceDatabaseFromImportFileAsync(scope.ServiceProvider);
                        Shutdown();
                        return;
                    }

                    if (e.Args.Contains("--verify-import-encoding", StringComparer.OrdinalIgnoreCase))
                    {
                        await VerifyImportEncodingAsync(scope.ServiceProvider);
                        Shutdown();
                        return;
                    }

                    var mainWindow = currentHost.Services.GetRequiredService<MainWindow>();
                    var initializer = scope.ServiceProvider.GetRequiredService<ICadenzaInitializer>();
                    await initializer.InitializeAsync();

                    MainWindow = mainWindow;
                    ShutdownMode = ShutdownMode.OnMainWindowClose;
                    mainWindow.Show();
                    currentHost.Services
                        .GetRequiredService<IAudioLocationStartupScanService>()
                        .Start(currentHost.Services
                            .GetRequiredService<IHostApplicationLifetime>()
                            .ApplicationStopping);
                    return;
                }
                catch (Exception exception) when (ShouldPromptForDatabaseSetup(exception, e.Args))
                {
                    var currentConnectionString = currentHost.Services
                        .GetRequiredService<IConfiguration>()
                        .GetCadenzaConnectionString()
                        ?? DatabaseConnectionDefaults.ConnectionString;

                    await StopAndDisposeHostAsync();

                    if (!TryConfigureDatabaseConnection(currentConnectionString, exception))
                    {
                        Shutdown();
                        return;
                    }
                }
            }
        }

        private static async Task ReplaceDatabaseFromImportFileAsync(IServiceProvider serviceProvider)
        {
            var databaseMigrator = serviceProvider.GetRequiredService<IMusicDatabaseMigrator>();
            var backupService = serviceProvider.GetRequiredService<ICadenzaBackupService>();
            var importFilePathProvider = serviceProvider.GetRequiredService<IStartupImportFilePathProvider>();

            await databaseMigrator.MigrateAsync();

            var filePath = await importFilePathProvider.SelectImportFilePathAsync();

            if (string.IsNullOrWhiteSpace(filePath))
            {
                return;
            }

            await backupService.ReplaceFromImportFileAsync(filePath);
        }

        private static async Task VerifyImportEncodingAsync(IServiceProvider serviceProvider)
        {
            var dbContextFactory = serviceProvider.GetRequiredService<IDbContextFactory<CadenzaDbContext>>();

            await using var dbContext = await dbContextFactory.CreateDbContextAsync();
            var matches = await dbContext.Tracks
                .AsNoTracking()
                .Where(track =>
                    track.Composer.Contains("Händel")
                    || (track.Orchestra != null && track.Orchestra.Contains("Münchener")))
                .OrderBy(track => track.Composer)
                .ThenBy(track => track.Orchestra)
                .Select(track => new
                {
                    track.Composer,
                    track.Orchestra
                })
                .Take(5)
                .ToArrayAsync();

            foreach (var match in matches)
            {
                Console.WriteLine($"{match.Composer} | {match.Orchestra}");
            }
        }

        protected override async void OnExit(ExitEventArgs e)
        {
            try
            {
                await StopAndDisposeHostAsync();
            }
            finally
            {
                singleInstanceGate.Dispose();
                base.OnExit(e);
            }
        }

        private static bool IsUiTestMode()
        {
            return string.Equals(
                Environment.GetEnvironmentVariable("CADENZA_UI_TEST_MODE"),
                "1",
                StringComparison.Ordinal);
        }

        private static async Task RunStartupAudioScanWorkerAsync(IServiceProvider services)
        {
            var startupScan = services.GetRequiredService<IAudioLocationStartupScanService>();
            var writeLock = new object();

            void WriteState()
            {
                lock (writeLock)
                {
                    Console.Out.WriteLine(
                        StartupAudioScanWorkerProtocol.Serialize(startupScan.Current));
                    Console.Out.Flush();
                }
            }

            startupScan.StateChanged += (_, _) => WriteState();
            startupScan.Start(
                services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping);
            await startupScan.Completion;
        }

        private async Task StopAndDisposeHostAsync()
        {
            if (host is null)
            {
                return;
            }

            try
            {
                await host.StopAsync();
            }
            finally
            {
                host.Dispose();
                host = null;
                SqlConnection.ClearAllPools();
            }
        }

        private static bool ShouldPromptForDatabaseSetup(Exception exception, string[] args)
        {
            return !IsUiTestMode()
                && !IsCommandLineMode(args)
                && ContainsDatabaseException(exception);
        }

        private static bool IsCommandLineMode(string[] args)
        {
            return StartupAudioScanWorkerProtocol.IsWorkerProcess(args)
                || args.Contains("--configure-database", StringComparer.OrdinalIgnoreCase)
                || HasReplaceFromFileArgument(args)
                || args.Contains("--verify-import-encoding", StringComparer.OrdinalIgnoreCase);
        }

        private static bool HasReplaceFromFileArgument(string[] args)
        {
            return args.Contains("--replace-from-file", StringComparer.OrdinalIgnoreCase)
                || args.Contains("--replace-from-csv", StringComparer.OrdinalIgnoreCase);
        }

        private static bool HasConfiguredCadenzaConnection(IConfiguration configuration)
        {
            return !string.IsNullOrWhiteSpace(configuration.GetCadenzaConnectionString());
        }

        private static bool ContainsDatabaseException(Exception exception)
        {
            if (exception is SqlException or DbException or TimeoutException)
            {
                return true;
            }

            if (exception is InvalidOperationException
                && exception.Message.Contains("connection string", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return exception.InnerException is not null
                && ContainsDatabaseException(exception.InnerException);
        }

        private static bool TryConfigureDatabaseConnection(
            string currentConnectionString,
            Exception startupException)
        {
            return TryConfigureDatabaseConnection(
                currentConnectionString,
                BuildDatabaseSetupMessage(startupException));
        }

        private static bool TryConfigureDatabaseConnection(
            string currentConnectionString,
            string? initialMessage)
        {
            var dialog = new DatabaseSetupWindow(
                currentConnectionString,
                initialMessage);

            if (dialog.ShowDialog() != true || string.IsNullOrWhiteSpace(dialog.ConnectionString))
            {
                return false;
            }

            try
            {
                UserConfigurationWriter.SaveCadenzaConnectionString(dialog.ConnectionString);
                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(
                    $"Cadenza could not save the database settings.\n\n{exception.Message}",
                    "Database Setup",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                return false;
            }
        }

        private static string BuildDatabaseSetupMessage(Exception exception)
        {
            var databaseException = FindDatabaseException(exception) ?? exception;
            return $"Cadenza could not connect to the configured SQL database.\n\n{databaseException.Message}";
        }

        private static Exception? FindDatabaseException(Exception exception)
        {
            if (exception is SqlException or DbException or TimeoutException)
            {
                return exception;
            }

            return exception.InnerException is null
                ? null
                : FindDatabaseException(exception.InnerException);
        }
    }
}
