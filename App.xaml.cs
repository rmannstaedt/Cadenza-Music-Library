using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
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
        private readonly IHost host;

        public App()
        {
            host = Host.CreateDefaultBuilder()
                .ConfigureAppConfiguration(configuration =>
                {
                    configuration.SetBasePath(AppContext.BaseDirectory);
                    configuration.AddJsonFile("appsettings.json", optional: false, reloadOnChange: false);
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
                        ?? throw new InvalidOperationException("The 'MusicLibrary' connection string is missing.");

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
            await host.StartAsync();

            using var scope = host.Services.CreateScope();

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

            var mainWindow = host.Services.GetRequiredService<MainWindow>();
            mainWindow.Show();

            base.OnStartup(e);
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
            await host.StopAsync();
            host.Dispose();
            base.OnExit(e);
        }

        private static bool IsUiTestMode()
        {
            return string.Equals(
                Environment.GetEnvironmentVariable("MUSICLIBRARY_UI_TEST_MODE"),
                "1",
                StringComparison.Ordinal);
        }
    }
}
