using System.Text.Json;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Services;
using Cadenza.Infrastructure.Import;
using Cadenza.Infrastructure.Persistence;
using Cadenza.Presentation.ViewModels;

namespace Cadenza.Tests;

// Verifies that startup switches select role-specific service graphs and keep UI-only dependencies isolated.
public sealed class CadenzaHostCompositionTests
{
    [Fact]
    public async Task Fresh_interactive_startup_keeps_historical_sources_disabled_even_with_legacy_profile_paths()
    {
        var token = TestContext.Current.CancellationToken;
        var directory = Directory.CreateTempSubdirectory("CadenzaFreshSources-");
        var settings = Path.Combine(directory.FullName, "appsettings.json");
        var connection = $@"Server=(localdb)\MSSQLLocalDB;Database=Cadenza_FreshSources_{Guid.NewGuid():N};Integrated Security=True";
        try
        {
            await File.WriteAllTextAsync(settings, JsonSerializer.Serialize(new
            {
                ConnectionStrings = new { Cadenza = connection },
                AudioStorage = new { CuratedBasePath = @"D:\LegacyPrime", StagingBasePath = @"D:\LegacyNew" },
                CadenzaImport = new { ImportOnStartupWhenDatabaseIsEmpty = false }
            }), token);
            using var host = CadenzaHostFactory.Build(CadenzaHostRole.Interactive, settings, Path.Combine(directory.FullName, "coordination"));
            await using var scope = host.Services.CreateAsyncScope();
            var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<CadenzaDbContext>>();
            await using var database = await factory.CreateDbContextAsync(token);
            try
            {
                var initializer = scope.ServiceProvider.GetRequiredService<ICadenzaInitializer>();
                var first = await initializer.InitializeAsync(token);
                first.Storage!.FailureMessage.Should().BeNull();
                first.Storage.CommittedBindings.Should().NotBeNull().And.OnlyContain(binding => !binding.IsEnabled);
                (await database.Genres.CountAsync(token)).Should().Be(18);
                (await initializer.InitializeAsync(token)).Storage!.EffectiveRoots.Should().BeEmpty();
            }
            finally
            {
                await database.Database.EnsureDeletedAsync(token);
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("--configure-database", "DatabaseSetup")]
    [InlineData("--replace-from-file", "ReplaceFromFile")]
    [InlineData("--replace-from-csv", "ReplaceFromFile")]
    [InlineData("--verify-import-encoding", "VerifyImportEncoding")]
    [InlineData("--startup-audio-scan-worker", "StartupScanWorker")]
    public void Existing_startup_switches_select_explicit_roles(string argument, string expected)
    {
        CadenzaHostFactory.SelectRole([argument], uiTestMode: false).ToString().Should().Be(expected);
    }

    [Fact]
    public async Task Desktop_and_maintenance_resolve_only_their_configured_dependencies()
    {
        var token = TestContext.Current.CancellationToken;
        var directory = Directory.CreateTempSubdirectory("CadenzaComposition-");
        var settings = Path.Combine(directory.FullName, "appsettings.json");
        var coordination = Path.Combine(directory.FullName, "coordination");
        await File.WriteAllTextAsync(settings,
            """{"ConnectionStrings":{"Cadenza":"Server=(localdb)\\MSSQLLocalDB;Database=Cadenza_CompositionFixture;Integrated Security=True"}}""",
            token);
        try
        {
            using var interactive = CadenzaHostFactory.Build(CadenzaHostRole.Interactive, settings, coordination);
            using var replacement = CadenzaHostFactory.Build(CadenzaHostRole.ReplaceFromFile, settings, coordination);
            using var verification = CadenzaHostFactory.Build(CadenzaHostRole.VerifyImportEncoding, settings, coordination);
            using var setup = CadenzaHostFactory.Build(CadenzaHostRole.DatabaseSetup, settings, coordination);
            using var uiTest = CadenzaHostFactory.Build(CadenzaHostRole.UiTest, settings, coordination);

            var newSource = Path.Combine(directory.FullName, "Applied", "-incoming-");
            interactive.Services.GetRequiredService<InteractiveAudioStorage>().Result = new AudioSourceStartupState(
                [new AudioStorageBinding(new AudioStorageRoot("test-source", "NEW", newSource,
                    AudioStorageRootRole.Staging, 2, LastFailedScanUtc: DateTime.UtcNow), true)],
                "An older source still needs review.");
            var workspace = interactive.Services.GetRequiredService<MainWindowViewModel>();
            workspace.IsPrimeDataScopeAvailable.Should().BeFalse();
            workspace.IsNewDataScopeAvailable.Should().BeTrue();
            workspace.PersistentErrors.Should().Contain("An older source still needs review.").And.Contain(newSource);
            interactive.Services.GetRequiredService<IAudioSourceAdoption>().Should().BeOfType<AudioSourceAdoptionStore>();
            interactive.Services.GetRequiredService<IAudioLocationStartupScanService>().Should()
                .BeOfType<OutOfProcessAudioLocationStartupScanService>();
            interactive.Services.GetRequiredService<IAudioFolderTransformationExecutionService>().Should()
                .BeOfType<AudioFolderTransformationExecutionService>();
            interactive.Services.GetRequiredService<IDiscReader>().Should()
                .BeSameAs(interactive.Services.GetRequiredService<IDiscRepository>());
            await using var database = await interactive.Services.GetRequiredService<IDbContextFactory<CadenzaDbContext>>()
                .CreateDbContextAsync(token);
            new SqlConnectionStringBuilder(database.Database.GetConnectionString()).InitialCatalog
                .Should().Be("Cadenza_CompositionFixture");
            using var replacementScope = replacement.Services.CreateScope();
            replacementScope.ServiceProvider.GetRequiredService<IMusicDatabaseMigrator>().Should().NotBeNull();
            replacementScope.ServiceProvider.GetRequiredService<CadenzaBackupOperations>().Should().NotBeNull();
            replacementScope.ServiceProvider.GetService<IDiscReader>().Should().BeNull();
            replacementScope.ServiceProvider.GetService<IDiscRepository>().Should().BeNull();
            replacement.Services.GetService<MainWindowViewModel>().Should().BeNull();
            replacement.Services.GetService<IAudioLocationStartupScanService>().Should().BeNull();

            verification.Services.GetRequiredService<MusicImportEncodingDiagnostic>().Should().NotBeNull();
            verification.Services.GetService<ICatalogWriterAdmission>().Should().BeNull();
            verification.Services.GetService<IAudioFolderMutationAdapter>().Should().BeNull();
            verification.Services.GetService<MainWindowViewModel>().Should().BeNull();
            setup.Services.GetService<IDbContextFactory<CadenzaDbContext>>().Should().BeNull();

            uiTest.Services.GetRequiredService<MainWindowViewModel>().Should().NotBeNull();
            uiTest.Services.GetRequiredService<IAudioFolderTransformationExecutionService>().Should()
                .BeOfType<UiTestAudioFolderTransformationExecutionService>();
            uiTest.Services.GetService<IDbContextFactory<CadenzaDbContext>>().Should().BeNull();
            uiTest.Services.GetService<IAudioFolderMutationAdapter>().Should().BeNull();
            uiTest.Services.GetService<IStartupAudioScanWorkerLauncher>().Should().BeNull();
            uiTest.Services.GetService<ICatalogWriterAdmission>().Should().BeNull();
            CadenzaHostFactory.SelectRole(["--replace-from-file"], uiTestMode: true).Should().Be(CadenzaHostRole.UiTest);
            Directory.Exists(coordination).Should().BeFalse();

            FluentActions.Invoking(() => CadenzaHostFactory.Build(CadenzaHostRole.StartupScanWorker, settings, coordination))
                .Should().Throw<ArgumentException>().WithMessage("*private channel*");
        }
        finally
        {
            File.Delete(settings);
            directory.Delete();
        }
    }
}
