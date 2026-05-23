using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.Data.SqlClient;
using System.Data.Common;
using System.IO;
using System.Windows;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Options;
using MusicLibrary.Application.Services;
using MusicLibrary.Infrastructure.Import;
using MusicLibrary.Infrastructure.Persistence;
using MusicLibrary.Presentation.Services;
using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary
{
    public partial class App : System.Windows.Application
    {
        private IHost? host;

        public App()
        {
            host = BuildHost();
        }

        private static IHost BuildHost()
        {
            return Host.CreateDefaultBuilder()
                .ConfigureAppConfiguration(configuration =>
                {
                    configuration.SetBasePath(AppContext.BaseDirectory);
                    configuration.AddJsonFile("appsettings.json", optional: true, reloadOnChange: false);
                    configuration.AddJsonFile(UserConfigurationPaths.AppSettingsPath, optional: true, reloadOnChange: false);
                })
                .ConfigureServices((context, services) =>
                {
                    if (IsUiTestMode())
                    {
                        services.AddSingleton<IMusicLibraryInitializer, UiTestMusicLibraryInitializer>();
                        services.AddSingleton<IMusicLibraryQueryService, UiTestMusicLibraryQueryService>();
                        services.AddSingleton<IMusicLibraryEditingService, UiTestMusicLibraryEditingService>();
                        services.AddSingleton<IUserSettingsStore, UiTestUserSettingsStore>();
                        services.AddSingleton<IUiRenderScheduler, WpfUiRenderScheduler>();
                        services.AddSingleton<LibraryRowsLoader>();
                        services.AddSingleton<IEditorSelectionChangePrompt, WpfEditorSelectionChangePrompt>();
                        services.AddSingleton<IDeleteConfirmationPrompt, WpfDeleteConfirmationPrompt>();
                        services.AddSingleton<MainWindowViewModel>();
                        services.AddSingleton<MainWindow>();
                        return;
                    }

                    var connectionString = context.Configuration.GetConnectionString("MusicLibrary")
                        ?? DatabaseConnectionDefaults.ConnectionString;

                    services.Configure<MusicLibraryImportOptions>(
                        context.Configuration.GetSection(MusicLibraryImportOptions.SectionName));

                    services.AddDbContextFactory<MusicLibraryDbContext>(options =>
                    {
                        options.UseSqlServer(
                            connectionString,
                            sqlServerOptions => sqlServerOptions.EnableRetryOnFailure());
                    });

                    services.AddScoped<IMusicDatabaseMigrator, EfCoreMusicDatabaseMigrator>();
                    services.AddSingleton<IDiscRepository, DiscRepository>();
                    services.AddScoped<IMusicImportService, CsvMusicImportService>();
                    services.AddScoped<IStartupCsvImportPathProvider, WpfStartupCsvImportPathProvider>();
                    services.AddScoped<IMusicLibraryInitializer, MusicLibraryInitializer>();
                    services.AddSingleton<IMusicLibraryQueryService, MusicLibraryQueryService>();
                    services.AddSingleton<IMusicLibraryEditingService, MusicLibraryEditingService>();
                    services.AddSingleton<IUserSettingsStore, JsonUserSettingsStore>();
                    services.AddSingleton<IUiRenderScheduler, WpfUiRenderScheduler>();
                    services.AddSingleton<LibraryRowsLoader>();
                    services.AddSingleton<IEditorSelectionChangePrompt, WpfEditorSelectionChangePrompt>();
                    services.AddSingleton<IDeleteConfirmationPrompt, WpfDeleteConfirmationPrompt>();
                    services.AddSingleton<MainWindowViewModel>();
                    services.AddSingleton<MainWindow>();
                })
                .Build();
        }

        protected override async void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            while (true)
            {
                var currentHost = host ??= BuildHost();

                try
                {
                    await currentHost.StartAsync();

                    using var scope = currentHost.Services.CreateScope();

                    if (e.Args.Contains("--configure-database", StringComparer.OrdinalIgnoreCase))
                    {
                        var currentConnectionString = currentHost.Services
                            .GetRequiredService<IConfiguration>()
                            .GetConnectionString("MusicLibrary")
                            ?? DatabaseConnectionDefaults.ConnectionString;

                        TryConfigureDatabaseConnection(currentConnectionString, initialMessage: null);
                        Shutdown();
                        return;
                    }

                    if (e.Args.Contains("--replace-from-csv", StringComparer.OrdinalIgnoreCase))
                    {
                        await ReplaceDatabaseFromCsvAsync(scope.ServiceProvider);
                        Shutdown();
                        return;
                    }

                    if (e.Args.Contains("--verify-import-encoding", StringComparer.OrdinalIgnoreCase))
                    {
                        await VerifyImportEncodingAsync(scope.ServiceProvider);
                        Shutdown();
                        return;
                    }

                    var initializer = scope.ServiceProvider.GetRequiredService<IMusicLibraryInitializer>();
                    await initializer.InitializeAsync();

                    var mainWindow = currentHost.Services.GetRequiredService<MainWindow>();
                    mainWindow.Show();
                    return;
                }
                catch (Exception exception) when (ShouldPromptForDatabaseSetup(exception, e.Args))
                {
                    var currentConnectionString = currentHost.Services
                        .GetRequiredService<IConfiguration>()
                        .GetConnectionString("MusicLibrary")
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

        private static async Task ReplaceDatabaseFromCsvAsync(IServiceProvider serviceProvider)
        {
            var databaseMigrator = serviceProvider.GetRequiredService<IMusicDatabaseMigrator>();
            var importService = serviceProvider.GetRequiredService<IMusicImportService>();
            var discRepository = serviceProvider.GetRequiredService<IDiscRepository>();
            var importOptions = serviceProvider.GetRequiredService<IOptions<MusicLibraryImportOptions>>().Value;

            await databaseMigrator.MigrateAsync();

            var csvPath = Path.IsPathRooted(importOptions.SourceCsvPath)
                ? importOptions.SourceCsvPath
                : Path.Combine(AppContext.BaseDirectory, importOptions.SourceCsvPath);

            var discs = await importService.ImportAsync(csvPath);
            await discRepository.ReplaceAllAsync(discs);
        }

        private static async Task VerifyImportEncodingAsync(IServiceProvider serviceProvider)
        {
            var dbContextFactory = serviceProvider.GetRequiredService<IDbContextFactory<MusicLibraryDbContext>>();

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
            await StopAndDisposeHostAsync();
            base.OnExit(e);
        }

        private static bool IsUiTestMode()
        {
            return string.Equals(
                Environment.GetEnvironmentVariable("MUSICLIBRARY_UI_TEST_MODE"),
                "1",
                StringComparison.Ordinal);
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
            return args.Contains("--configure-database", StringComparer.OrdinalIgnoreCase)
                || args.Contains("--replace-from-csv", StringComparer.OrdinalIgnoreCase)
                || args.Contains("--verify-import-encoding", StringComparer.OrdinalIgnoreCase);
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
                UserConfigurationWriter.SaveMusicLibraryConnectionString(dialog.ConnectionString);
                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(
                    $"Music Library could not save the database settings.\n\n{exception.Message}",
                    "Database Setup",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                return false;
            }
        }

        private static string BuildDatabaseSetupMessage(Exception exception)
        {
            var databaseException = FindDatabaseException(exception) ?? exception;
            return $"Music Library could not connect to the configured SQL database.\n\n{databaseException.Message}";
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
