using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Data.SqlClient;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Infrastructure.Configuration;
using Cadenza.Infrastructure.Import;
using Cadenza.Infrastructure.Persistence;
using Cadenza.Presentation.Services;
using Cadenza.Presentation.ViewModels;

namespace Cadenza
{
    // Owns WPF process startup and shutdown, including role selection and coordination of the interactive workspace.
    public partial class App : System.Windows.Application
    {
        private const string ProductionInstanceMutexName = @"Local\visualtech.dk.Cadenza.SingleInstance";
        private const string LegacyProductionInstanceMutexName = @"Local\visualtech.dk.MusicLibrary.SingleInstance";
        private const string UiTestInstanceMutexName = @"Local\visualtech.dk.Cadenza.UiTest.SingleInstance";
        private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(8);
        private readonly SingleInstanceApplicationGate? singleInstanceGate;
        private readonly CadenzaHostRole role;
        private IHost? host;
        private Task? startupWork;
        private ResourceDictionary? highContrastPalette;

        // Selects the process role and acquires the appropriate session gate before host initialization.
        public App()
        {
            role = CadenzaHostFactory.SelectRole(Environment.GetCommandLineArgs(), IsUiTestMode());
            if (role == CadenzaHostRole.StartupScanWorker)
            {
                return;
            }

            singleInstanceGate = role == CadenzaHostRole.UiTest
                ? new SingleInstanceApplicationGate(UiTestInstanceMutexName)
                : new SingleInstanceApplicationGate(ProductionInstanceMutexName, LegacyProductionInstanceMutexName);

            if (singleInstanceGate.IsPrimaryInstance && role != CadenzaHostRole.UiTest)
            {
                UserSettingsDirectory.MigrateLegacySettings();
            }
        }

        // Starts the selected role, admits interactive catalog access, and schedules background maintenance after showing the workspace.
        protected override async void OnStartup(StartupEventArgs e)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            base.OnStartup(e);

            if (role == CadenzaHostRole.StartupScanWorker)
            {
                Shutdown(await Task.Run(StartupAudioScanWorkerHost.RunAsync));
                return;
            }

            if (singleInstanceGate?.IsPrimaryInstance != true)
            {
                MessageBox.Show(
                    "Cadenza is already running.",
                    "Cadenza",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                Shutdown();
                return;
            }

            ApplyHighContrastPalette();
            SystemParameters.StaticPropertyChanged += OnSystemAppearanceChanged;

            while (true)
            {
                try
                {
                    var currentHost = host ??= CadenzaHostFactory.Build(role);
                    await currentHost.StartAsync();

                    var textSizeState = currentHost.Services.GetService<IUserSettingsStore>()?.LoadUiState();
                    TypographyResources.Apply(
                        Resources,
                        Math.Clamp(
                            textSizeState?.TextSizeOffset ?? 0,
                            TextSizeSettingsViewModel.MinimumOffset,
                            TextSizeSettingsViewModel.MaximumOffset));

                    using var scope = currentHost.Services.CreateScope();

                    if (role == CadenzaHostRole.DatabaseSetup)
                    {
                        new WpfDatabaseSetup(currentHost.Services.GetRequiredService<SqlConnectionSettings>()).TryConfigure();
                        Shutdown();
                        return;
                    }

                    if (role != CadenzaHostRole.UiTest
                        && !currentHost.Services.GetRequiredService<ConfiguredCatalogConnection>().IsConfigured)
                    {
                        var setup = new WpfDatabaseSetup(currentHost.Services.GetRequiredService<SqlConnectionSettings>());
                        await StopAndDisposeHostAsync();

                        if (!setup.TryConfigure(
                            "Select the SQL Server database Cadenza should use. The values shown are only a suggestion."))
                        {
                            Shutdown();
                            return;
                        }

                        continue;
                    }

                    if (role == CadenzaHostRole.ReplaceFromFile)
                    {
                        await ReplaceDatabaseFromImportFileAsync(scope.ServiceProvider);
                        Shutdown();
                        return;
                    }

                    if (role == CadenzaHostRole.VerifyImportEncoding)
                    {
                        await VerifyImportEncodingAsync(scope.ServiceProvider);
                        Shutdown();
                        return;
                    }

                    var initializer = scope.ServiceProvider.GetRequiredService<ICadenzaInitializer>();
                    var stopping = currentHost.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping;
                    var initialized = await initializer.InitializeAsync(stopping);
                    var storage = initialized.Storage;
                    if (storage is not null)
                    {
                        currentHost.Services.GetRequiredService<InteractiveAudioStorage>().Result = storage;
                    }

                    var mainWindow = currentHost.Services.GetRequiredService<MainWindow>();
                    MainWindow = mainWindow;
                    ShutdownMode = ShutdownMode.OnMainWindowClose;
                    mainWindow.Show();
                    if (initialized.Replacement is { Issues.Count: > 0 } replacement)
                    {
                        WpfLibraryBackupActions.ShowReplacementResult(replacement);
                    }
                    var startupScan = currentHost.Services.GetRequiredService<IAudioLocationStartupScanService>();
                    if (storage is null || storage.CommittedBindings is not null)
                    {
                        startupScan.Start(stopping);
                    }
                    startupWork = Task.WhenAll(startupScan.Completion,
                        RebuildMusicIndexPositionsAsync(mainWindow, currentHost.Services, stopping));
                    return;
                }
                catch (CatalogWriterAdmissionException exception)
                {
                    if (role is not CadenzaHostRole.Interactive and not CadenzaHostRole.UiTest)
                    {
                        Console.Error.WriteLine(exception.Message);
                    }
                    else
                    {
                        MessageBox.Show(exception.Message, "Cadenza", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }

                    Shutdown(1);
                    return;
                }
                catch (Exception exception) when ((exception is InvalidDataException or CadenzaReplacementExpiredException)
                    && (role is CadenzaHostRole.Interactive or CadenzaHostRole.ReplaceFromFile))
                {
                    MessageBox.Show(exception.Message, "Replace Library From File", MessageBoxButton.OK, MessageBoxImage.Error);
                    Shutdown(1);
                    return;
                }
                catch (Exception exception) when (WpfDatabaseSetup.IsConnectionFailure(exception))
                {
                    var message = WpfDatabaseSetup.DescribeFailure(exception);
                    var databaseSettings = host?.Services.GetService<SqlConnectionSettings>();
                    await StopAndDisposeHostAsync();

                    if (role != CadenzaHostRole.Interactive)
                    {
                        Console.Error.WriteLine(message);
                        Shutdown(1);
                        return;
                    }

                    databaseSettings ??= new SqlConnectionSettings(new UserConfigurationFile(UserConfigurationPaths.AppSettingsPath));
                    if (!new WpfDatabaseSetup(databaseSettings).TryConfigure(message))
                    {
                        Shutdown();
                        return;
                    }
                }
            }
        }

        // Waits for the first workspace and an idle dispatcher turn before filling saved Music index positions.
        private static async Task RebuildMusicIndexPositionsAsync(
            MainWindow window, IServiceProvider services, CancellationToken stopping)
        {
            if (services.GetService<MusicIndexTrackPositionStore>() is not { } store)
            {
                return;
            }

            try
            {
                // Initial or culture-change repairs can wait for publication and the next idle turn.
                await window.InitialWorkspaceLoaded.WaitAsync(stopping).ConfigureAwait(false);
                var culture = await window.Dispatcher.InvokeAsync(() => window.MusicIndexComparisonCulture,
                    DispatcherPriority.ApplicationIdle, stopping).Task.ConfigureAwait(false);
                await store.RebuildMissingAsync(culture, stopping).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested)
            {
            }
            catch (Exception exception)
            {
                services.GetRequiredService<ILogger<App>>().LogWarning(exception,
                    "Could not refresh saved Music index display positions.");
            }
        }

        private static async Task ReplaceDatabaseFromImportFileAsync(IServiceProvider serviceProvider)
        {
            var databaseMigrator = serviceProvider.GetRequiredService<IMusicDatabaseMigrator>();
            var backupOperations = serviceProvider.GetRequiredService<CadenzaBackupOperations>();
            var importFilePathProvider = serviceProvider.GetRequiredService<IStartupImportFilePathProvider>();

            await databaseMigrator.MigrateAsync();

            var filePath = await importFilePathProvider.SelectImportFilePathAsync();

            if (string.IsNullOrWhiteSpace(filePath))
            {
                return;
            }

            var result = await backupOperations.ReplaceFromImportFileAsync(filePath);
            if (result.Issues.Count > 0)
            {
                WpfLibraryBackupActions.ShowReplacementResult(result);
            }
            if (result.Publication.WarningMessage is not null)
            {
                Console.Error.WriteLine(result.Publication.WarningMessage);
            }
        }

        private static async Task VerifyImportEncodingAsync(IServiceProvider serviceProvider)
        {
            var diagnostic = serviceProvider.GetRequiredService<MusicImportEncodingDiagnostic>();
            foreach (var match in await diagnostic.ReadSamplesAsync())
            {
                Console.WriteLine($"{match.Composer} | {match.Orchestra}");
            }
        }

        private void OnSystemAppearanceChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(SystemParameters.HighContrast))
            {
                _ = Dispatcher.InvokeAsync(ApplyHighContrastPalette);
            }
        }

        // The contrast palette takes precedence over the brand palette while Windows contrast themes are active.
        private void ApplyHighContrastPalette()
        {
            if (SystemParameters.HighContrast == (highContrastPalette is not null))
            {
                return;
            }

            if (highContrastPalette is null)
            {
                highContrastPalette = new ResourceDictionary
                {
                    Source = new Uri("/Cadenza;component/Themes/CadenzaHighContrastPalette.xaml", UriKind.Relative)
                };
                Resources.MergedDictionaries.Add(highContrastPalette);
                return;
            }

            Resources.MergedDictionaries.Remove(highContrastPalette);
            highContrastPalette = null;
        }

        protected override void OnExit(ExitEventArgs e)
        {
            SystemParameters.StaticPropertyChanged -= OnSystemAppearanceChanged;
            try
            {
                if (host is not null)
                {
                    using var deadline = new CancellationTokenSource(ShutdownTimeout);
                    host.Services.GetRequiredService<IHostApplicationLifetime>().StopApplication();
                    Task.Run(async () =>
                    {
                        try
                        {
                            if (startupWork is not null)
                            {
                                await startupWork.WaitAsync(deadline.Token);
                            }
                        }
                        finally
                        {
                            await StopAndDisposeHostAsync(deadline.Token);
                        }
                    }).GetAwaiter().GetResult();
                }
            }
            catch (OperationCanceledException)
            {
                // The worker job still enforces process lifetime when a shutdown deadline expires.
            }
            finally
            {
                singleInstanceGate?.Dispose();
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

        private async Task StopAndDisposeHostAsync(CancellationToken cancellationToken = default)
        {
            if (host is null)
            {
                return;
            }

            try
            {
                await host.StopAsync(cancellationToken);
            }
            finally
            {
                host.Dispose();
                host = null;
                SqlConnection.ClearAllPools();
            }
        }

    }
}
