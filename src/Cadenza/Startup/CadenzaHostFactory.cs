using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System.IO;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Options;
using Cadenza.Application.Services;
using Cadenza.Infrastructure.Backup;
using Cadenza.Infrastructure.Configuration;
using Cadenza.Infrastructure.Filesystem;
using Cadenza.Infrastructure.Import;
using Cadenza.Infrastructure.Persistence;
using Cadenza.Presentation.Services;
using Cadenza.Presentation.ViewModels;

namespace Cadenza;

// Identifies the process role so startup builds only the dependencies and UI that role needs.
internal enum CadenzaHostRole
{
    Interactive,
    UiTest,
    DatabaseSetup,
    ReplaceFromFile,
    VerifyImportEncoding,
    StartupScanWorker
}

// Composes role-specific hosts and separates real catalog dependencies from desktop test fixtures.
internal static class CadenzaHostFactory
{
    private const string LegacyDefaultStagingBasePath = @"F:\CD-RIP";
    // WPF uses the grid language for comparison even when the workstation uses another thread culture.
    internal static CultureInfo MusicIndexOrderCulture =>
        ((XmlLanguage)FrameworkElement.LanguageProperty.GetMetadata(typeof(DataGrid)).DefaultValue).GetSpecificCulture();

    // Resolves the role from explicit command arguments and the desktop test flag.
    public static CadenzaHostRole SelectRole(IEnumerable<string> arguments, bool uiTestMode)
    {
        var args = arguments.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (args.Contains(StartupAudioScanWorkerProtocol.Argument))
        {
            return CadenzaHostRole.StartupScanWorker;
        }

        if (uiTestMode)
        {
            return CadenzaHostRole.UiTest;
        }

        if (args.Contains("--configure-database"))
        {
            return CadenzaHostRole.DatabaseSetup;
        }

        if (args.Contains("--replace-from-file") || args.Contains("--replace-from-csv"))
        {
            return CadenzaHostRole.ReplaceFromFile;
        }

        return args.Contains("--verify-import-encoding")
            ? CadenzaHostRole.VerifyImportEncoding
            : CadenzaHostRole.Interactive;
    }

    // Builds the selected host with its configuration and service graph.
    public static IHost Build(CadenzaHostRole role, string? settingsPath = null, string? coordinationDirectory = null)
    {
        if (role == CadenzaHostRole.StartupScanWorker)
        {
            throw new ArgumentException("The startup worker requires a grant over its private channel.", nameof(role));
        }

        var profilePath = role == CadenzaHostRole.UiTest ? null : settingsPath ?? UserConfigurationPaths.AppSettingsPath;
        var file = profilePath is null ? null : new UserConfigurationFile(profilePath);
        var sqlSettings = file is null ? null : new SqlConnectionSettings(file);
        var connectionString = role == CadenzaHostRole.DatabaseSetup ? null : sqlSettings?.Resolve();

        return Host.CreateDefaultBuilder()
            .ConfigureAppConfiguration(configuration =>
            {
                configuration.Sources.Clear();
                configuration.SetBasePath(AppContext.BaseDirectory);
                if (profilePath is not null && role != CadenzaHostRole.DatabaseSetup)
                {
                    configuration.AddJsonFile(profilePath, optional: true, reloadOnChange: false);
                }
            })
            .ConfigureServices((context, services) =>
            {
                if (sqlSettings is not null)
                {
                    services.AddSingleton(sqlSettings);
                }
                if (file is not null && role == CadenzaHostRole.Interactive)
                {
                    services.AddSingleton(file);
                }
                RegisterRole(services, context.Configuration, role, connectionString, settingsPath, coordinationDirectory);
            })
            .Build();
    }

    private static void RegisterRole(
        IServiceCollection services, IConfiguration configuration, CadenzaHostRole role,
        string? connectionString, string? settingsPath, string? coordinationDirectory)
    {
        if (role == CadenzaHostRole.UiTest)
        {
            RegisterUiTest(services);
            return;
        }

        if (role == CadenzaHostRole.DatabaseSetup)
        {
            return;
        }

        services.AddSingleton(new ConfiguredCatalogConnection(connectionString is not null));
        services.AddSingleton(MusicIndexOrderCulture);
        connectionString ??= SqlConnectionSettings.LocalDefault;
        services.AddDbContextFactory<CadenzaDbContext>(options => options.UseSqlServer(
            connectionString, sqlServer => sqlServer
                .UseCompatibilityLevel(CadenzaDbContext.SqlServerCompatibilityLevel)
                .EnableRetryOnFailure()));

        if (role == CadenzaHostRole.VerifyImportEncoding)
        {
            services.AddSingleton<MusicImportEncodingDiagnostic>();
            return;
        }

        var localCoordination = coordinationDirectory ?? UserConfigurationPaths.GetLocalCoordinationDirectory();
        RegisterCatalogWrites(services, localCoordination);
        if (role == CadenzaHostRole.Interactive)
        {
            RegisterInteractive(services, configuration, connectionString, localCoordination, settingsPath);
        }
    }

    private static void RegisterCatalogWrites(IServiceCollection services, string coordinationDirectory)
    {
        services.AddSingleton(_ => new WindowsCatalogWriterProfile(coordinationDirectory));
        services.AddSingleton<ICatalogWriterAdmission, SqlCatalogWriterAdmission>();
        services.AddSingleton<IAudioLocationOperationLock>(_ => new WindowsAudioLocationOperationLock(coordinationDirectory));
        services.AddSingleton<IAudioLocationOperationAdmission, AudioLocationOperationAdmission>();
        services.AddSingleton<IAudioFolderOperationRepository, AudioFolderOperationRepository>();
        services.AddSingleton<AudioFileLocationRepository>();
        services.AddSingleton<IAudioFileLocationRepository>(provider => provider.GetRequiredService<AudioFileLocationRepository>());
        services.AddSingleton<IAudioStorageRootReader>(provider => provider.GetRequiredService<AudioFileLocationRepository>());
        services.AddSingleton<IAudioLocationSnapshot, AudioLocationSnapshot>();
        services.AddSingleton<IAudioLocationSnapshotPublisher, AudioLocationSnapshotPublisher>();
        services.AddSingleton<IGenreStore, GenreStore>();
        services.AddSingleton<GenreCatalog>();
        services.AddSingleton<IGenreConfigurationStore, GenreConfigurationStore>();
        services.AddSingleton<IGenreConfigurationFile, GenreConfigurationCsv>();
        services.AddSingleton<GenreConfigurationWorkflow>();
        services.AddSingleton<IMusicImportService, CsvMusicImportService>();
        services.AddSingleton<ICadenzaBackupService, CadenzaBackupService>();
        services.AddSingleton<CadenzaBackupOperations>();
        services.AddScoped<IMusicDatabaseMigrator, EfCoreMusicDatabaseMigrator>();
        services.AddScoped<IStartupImportFilePathProvider, WpfStartupImportFilePathProvider>();
    }

    private static void RegisterInteractive(
        IServiceCollection services, IConfiguration configuration, string connectionString,
        string coordinationDirectory, string? settingsPath)
    {
        services.Configure<CadenzaImportOptions>(options => CadenzaConfiguration.BindImportOptions(configuration, options));
        var audioStorage = configuration.GetSection(AudioStorageOptions.SectionName);
        services.Configure<AudioStorageOptions>(options => options.StagingBasePath =
            audioStorage[nameof(AudioStorageOptions.StagingBasePath)] ?? LegacyDefaultStagingBasePath);

        services.AddSingleton<IDiscRepository, DiscRepository>();
        services.AddSingleton<IDiscReader>(provider => provider.GetRequiredService<IDiscRepository>());
        services.AddSingleton<InteractiveAudioStorage>();
        services.AddSingleton(provider => provider.GetRequiredService<InteractiveAudioStorage>().Result
            ?? throw new InvalidOperationException("Audio storage must be initialized before opening the workspace."));
        services.AddSingleton<ILibraryViewRowSource, EfCoreLibraryViewRowSource>();
        services.AddSingleton<MusicIndexTrackPositionStore>();
        services.AddSingleton<IAudioStorageRootSynchronizer, AudioStorageRootSynchronizer>();
        services.AddSingleton<IAudioSourceAdoption, AudioSourceAdoptionStore>();
        services.AddSingleton<IAudioSourceAvailability, WindowsAudioSourceAvailability>();
        services.AddSingleton<IAudioFilesystemReader, WindowsAudioFilesystemReader>();
        services.AddSingleton<IAudioLocationScanService, AudioLocationScanService>();
        services.AddSingleton<IAudioDiscGenreRepository, AudioDiscGenreRepository>();
        services.AddSingleton<AudioDiscGenreSynchronizer>();
        services.AddSingleton<IStartupAudioScanWorkerLauncher>(provider => new StartupAudioScanWorkerLauncher(
            connectionString, coordinationDirectory, provider.GetRequiredService<WindowsCatalogWriterProfile>()));
        services.AddSingleton<IAudioLocationStartupScanService, OutOfProcessAudioLocationStartupScanService>();
        services.AddSingleton<IAudioFolderTransformationInspector, WindowsAudioFolderTransformationInspector>();
        services.AddSingleton<IAudioFolderMutationAdapter, WindowsAudioFolderMutationAdapter>();
        services.AddSingleton<IAudioFolderTransformationExecutionService, AudioFolderTransformationExecutionService>();
        services.AddSingleton<IExternalProcessLauncher, WindowsExternalProcessLauncher>();
        services.AddSingleton<IFileAssociationExecutableResolver, WindowsFileAssociationExecutableResolver>();
        services.AddSingleton<IPathRevealService, WindowsPathRevealService>();
        services.AddSingleton<IExternalAudioPlayerService, DefaultMusicPlayerService>();
        services.AddSingleton<AudioTrackFileNameParser>();
        services.AddSingleton<ManagedNotesDocumentRenderer>();
        services.AddSingleton<IManagedNotesFileStore, WindowsManagedNotesFileStore>();
        services.AddSingleton<IManagedNotesService, ManagedNotesService>();
        services.AddScoped<ICadenzaInitializer, CadenzaInitializer>();
        services.AddSingleton<ICadenzaQueryService>(provider => new CadenzaQueryService(
            provider.GetRequiredService<IDiscReader>(),
            provider.GetRequiredService<ILibraryViewRowSource>(),
            () => provider.GetRequiredService<AudioLocationPresentationService>().Current,
            scopedIndexReadEnabled: provider.GetRequiredService<AudioSourceStartupState>().CommittedBindings is not null,
            getGenres: () => provider.GetRequiredService<GenreCatalog>().Current));
        services.AddSingleton<ICadenzaEditingService, CadenzaEditingService>();
        services.AddSingleton<IUserSettingsStore>(_ => settingsPath is null
            ? new JsonUserSettingsStore()
            : new JsonUserSettingsStore(Path.GetDirectoryName(Path.GetFullPath(settingsPath))!));
        services.AddSingleton<ILibraryBackupActions, WpfLibraryBackupActions>();
        services.AddSingleton<IWorkstationSettingsActions, WpfWorkstationSettingsActions>();
        services.AddSingleton<IGenreManagementActions, WpfGenreManagementActions>();
        services.AddSingleton<IApplicationHelpActions, WpfApplicationHelpActions>();
        RegisterDesktopWorkspace(services, useConfiguredScopes: true);
    }

    private static void RegisterUiTest(IServiceCollection services)
    {
        services.AddSingleton<ICadenzaInitializer, UiTestCadenzaInitializer>();
        services.AddSingleton<ICadenzaQueryService, UiTestCadenzaQueryService>();
        services.AddSingleton<ICadenzaEditingService, UiTestCadenzaEditingService>();
        services.AddSingleton<IUserSettingsStore, UiTestUserSettingsStore>();
        services.AddSingleton<UiTestAudioLocationState>();
        services.AddSingleton<IAudioLocationSnapshot>(provider => provider.GetRequiredService<UiTestAudioLocationState>());
        services.AddSingleton<IAudioFileLocationRepository>(provider => provider.GetRequiredService<UiTestAudioLocationState>());
        services.AddSingleton<IAudioLocationSnapshotPublisher, AudioLocationSnapshotPublisher>();
        services.AddSingleton<IAudioLocationOperationAdmission, UiTestAudioLocationOperationAdmission>();
        services.AddSingleton<IAudioLocationScanService, UiTestAudioLocationScanService>();
        services.AddSingleton<IAudioLocationStartupScanService, CompletedAudioLocationStartupScanService>();
        services.AddSingleton<IAudioFolderTransformationInspector, UiTestAudioFolderTransformationInspector>();
        services.AddSingleton<IAudioFolderTransformationExecutionService, UiTestAudioFolderTransformationExecutionService>();
        services.AddSingleton<IPathRevealService, UiTestPathRevealService>();
        services.AddSingleton<IExternalAudioPlayerService, UiTestExternalAudioPlayerService>();
        services.AddSingleton<IManagedNotesService, UiTestManagedNotesService>();
        services.AddSingleton<IGenreManagementActions, UiTestGenreManagementActions>();
        services.AddSingleton<IGenreConfigurationFile, GenreConfigurationCsv>();
        RegisterDesktopWorkspace(services, useConfiguredScopes: false);
    }

    private static void RegisterDesktopWorkspace(IServiceCollection services, bool useConfiguredScopes)
    {
        services.AddSingleton<AudioFolderNameParser>();
        services.AddSingleton<AudioFolderNameFormatter>();
        services.AddSingleton<AudioFolderTransformationPlanner>();
        services.AddSingleton<IAudioFolderTransformationPlanningService, AudioFolderTransformationPlanningService>();
        services.AddSingleton<IAudioLocationMaintenanceService, AudioLocationMaintenanceService>();
        services.AddSingleton<IAudioLocationScanBatchGate, AudioLocationScanBatchGate>();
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
            provider.GetService<ILibraryBackupActions>(),
            provider.GetService<IWorkstationSettingsActions>(),
            provider.GetService<IApplicationHelpActions>(),
            provider.GetService<AudioLocationPresentationService>(),
            provider.GetService<IPathRevealService>(),
            provider.GetService<IExternalAudioPlayerService>(),
            useConfiguredScopes ? provider.GetService<IAudioLocationSnapshotPublisher>() : null,
            useConfiguredScopes
                ? AudioGenreStorageCatalog.GetEnabledDataScopes(provider.GetRequiredService<AudioSourceStartupState>().EffectiveRoots)
                : null,
            provider.GetService<AudioSourceStartupState>(),
            provider.GetService<GenreCatalog>()?.Current,
            () => provider.GetRequiredService<GenreCatalog>().Current,
            provider.GetService<IGenreManagementActions>()));
        services.AddSingleton<MainWindow>();
    }
}

// Records whether the host resolved a catalog connection so startup can request setup when needed.
internal sealed record ConfiguredCatalogConnection(bool IsConfigured);

// Carries the verified storage result from catalog initialization to interactive workspace construction.
internal sealed class InteractiveAudioStorage
{
    public AudioSourceStartupState? Result { get; set; }
}
