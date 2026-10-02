using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Options;
using Cadenza.Infrastructure.Backup;
using Cadenza.Infrastructure.Filesystem;
using Cadenza.Presentation.Services;

namespace Cadenza.Tests;

public sealed class CadenzaRenameCompatibilityTests
{
    [Fact]
    public void Legacy_settings_are_copied_without_changing_the_connection_or_preferences()
    {
        using var temp = new TemporaryDirectory();
        var legacy = Path.Combine(temp.Path, "visualtech.dk", UserSettingsDirectory.LegacyApplicationName);
        Directory.CreateDirectory(legacy);
        var connection = @"Server=existing-server;Database=MusicLibrary;Trusted_Connection=True";
        var json = JsonSerializer.Serialize(new
        {
            ConnectionStrings = new Dictionary<string, string> { ["MusicLibrary"] = connection },
            AudioStorage = new { CuratedBasePath = @"D:\Existing\MUSIC" }
        });
        File.WriteAllText(Path.Combine(legacy, "appsettings.json"), json);
        var legacyStore = new JsonUserSettingsStore(legacy);
        legacyStore.SaveUiState(new StoredUiState
        {
            SelectedDataScope = "New",
            DoubleClickAction = "OpenInEditor"
        });
        File.WriteAllText(Path.Combine(legacy, "column-widths.json"), "{}");

        UserSettingsDirectory.MigrateLegacySettings(temp.Path);

        var current = UserSettingsDirectory.GetCurrentDirectoryPath(temp.Path);
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(current, "appsettings.json"))
            .Build();
        configuration.GetCadenzaConnectionString().Should().Be(connection);
        configuration["AudioStorage:CuratedBasePath"].Should().Be(@"D:\Existing\MUSIC");
        var loaded = new JsonUserSettingsStore(current).LoadUiState();
        loaded!.SelectedDataScope.Should().Be("New");
        loaded.DoubleClickAction.Should().Be("OpenInEditor");
        foreach (var name in new[] { "appsettings.json", "column-widths.json", "ui-state.json" })
        {
            File.ReadAllBytes(Path.Combine(current, name))
                .Should().Equal(File.ReadAllBytes(Path.Combine(legacy, name)));
        }
        Directory.GetFiles(current, "*.tmp").Should().BeEmpty();
    }

    [Fact]
    public void Repeated_migration_preserves_existing_Cadenza_settings_and_legacy_files()
    {
        using var temp = new TemporaryDirectory();
        var legacy = Path.Combine(temp.Path, "visualtech.dk", UserSettingsDirectory.LegacyApplicationName);
        var current = UserSettingsDirectory.GetCurrentDirectoryPath(temp.Path);
        Directory.CreateDirectory(legacy);
        Directory.CreateDirectory(current);
        File.WriteAllText(Path.Combine(legacy, "ui-state.json"), "{\"SelectedDataScope\":\"New\"}");
        File.WriteAllText(Path.Combine(current, "ui-state.json"), "{\"SelectedDataScope\":\"Prime\"}");
        File.WriteAllText(Path.Combine(legacy, "unrelated.txt"), "Leave this file alone");

        UserSettingsDirectory.MigrateLegacySettings(temp.Path);
        UserSettingsDirectory.MigrateLegacySettings(temp.Path);

        new JsonUserSettingsStore(current).LoadUiState()!.SelectedDataScope.Should().Be("Prime");
        File.ReadAllText(Path.Combine(legacy, "ui-state.json")).Should().Contain("New");
        File.Exists(Path.Combine(current, "unrelated.txt")).Should().BeFalse();
        Directory.GetFiles(current, "*.tmp").Should().BeEmpty();
    }

    [Fact]
    public void A_fresh_profile_has_no_legacy_migration_side_effect()
    {
        using var temp = new TemporaryDirectory();

        UserSettingsDirectory.MigrateLegacySettings(temp.Path);

        Directory.Exists(UserSettingsDirectory.GetCurrentDirectoryPath(temp.Path)).Should().BeFalse();
    }

    [Theory]
    [InlineData(null, "legacy")]
    [InlineData("current", "current")]
    public void Cadenza_connection_takes_precedence_with_legacy_fallback(string? current, string expected)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["ConnectionStrings:MusicLibrary"] = "legacy",
                ["ConnectionStrings:Cadenza"] = current
            }).Build();

        configuration.GetCadenzaConnectionString().Should().Be(expected);
    }

    [Fact]
    public void Legacy_import_options_are_read_before_explicit_Cadenza_overrides()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["MusicLibraryImport:ImportOnStartupWhenDatabaseIsEmpty"] = "false",
                ["MusicLibraryImport:ReplaceDatabaseFromCsvOnStartup"] = "true",
                ["CadenzaImport:ReplaceDatabaseFromCsvOnStartup"] = "false"
            }).Build();
        var options = new CadenzaImportOptions();

        CadenzaConfiguration.BindImportOptions(configuration, options);

        options.ImportOnStartupWhenDatabaseIsEmpty.Should().BeFalse();
        options.ReplaceDatabaseFromCsvOnStartup.Should().BeFalse();
    }

    [Fact]
    public void A_running_legacy_instance_blocks_Cadenza_without_leaking_the_new_mutex()
    {
        var currentName = $@"Local\Cadenza.RenameTests.{Guid.NewGuid():N}";
        var legacyName = currentName + ".legacy";
        using (var legacy = new SingleInstanceApplicationGate(legacyName))
        {
            using var blocked = new SingleInstanceApplicationGate(currentName, legacyName);
            blocked.IsPrimaryInstance.Should().BeFalse();
            using var independentCurrent = new SingleInstanceApplicationGate(currentName);
            independentCurrent.IsPrimaryInstance.Should().BeTrue();
        }

        using var replacement = new SingleInstanceApplicationGate(currentName, legacyName);
        replacement.IsPrimaryInstance.Should().BeTrue();
    }

    [Fact]
    public void Cadenza_holds_both_instance_identities_until_it_exits()
    {
        var currentName = $@"Local\Cadenza.RenameTests.{Guid.NewGuid():N}";
        var legacyName = currentName + ".legacy";
        using (var current = new SingleInstanceApplicationGate(currentName, legacyName))
        {
            current.IsPrimaryInstance.Should().BeTrue();
            using var blockedLegacy = new SingleInstanceApplicationGate(legacyName);
            using var blockedCurrent = new SingleInstanceApplicationGate(currentName);
            blockedLegacy.IsPrimaryInstance.Should().BeFalse();
            blockedCurrent.IsPrimaryInstance.Should().BeFalse();
        }

        using var legacyAfterExit = new SingleInstanceApplicationGate(legacyName);
        legacyAfterExit.IsPrimaryInstance.Should().BeTrue();
    }

    [Theory]
    [InlineData(3)]
    [InlineData(6)]
    public void Legacy_native_JSON_keeps_its_supported_schema_and_source_identity(int version)
    {
        var legacyJson = JsonSerializer.Serialize(new
        {
            FormatVersion = version,
            ExportedAtUtc = DateTime.UtcNow,
            ApplicationName = "Music Library",
            ApplicationVersion = "2.4.2",
            NextDiscIndex = 1,
            Discs = Array.Empty<object>(),
            AudioStorageRoots = Array.Empty<object>(),
            DiscFileLocations = Array.Empty<object>(),
            AudioFileLocations = Array.Empty<object>()
        });

        var document = JsonSerializer.Deserialize<CadenzaBackupDocument>(legacyJson)!;
        var validate = () => CadenzaBackupValidator.ValidateDocument(document, 6, validateReplacementRows: true);

        validate.Should().NotThrow();
        document.ApplicationName.Should().Be("Music Library");
    }

    [Theory]
    [InlineData("MusicLibrary Notes.md")]
    [InlineData("Cadenza Notes.md")]
    public async Task Legacy_managed_notes_are_recognized_and_replaced_only_after_preview(string fileName)
    {
        using var temp = new TemporaryDirectory();
        var target = Path.Combine(temp.Path, fileName);
        var original = ManagedNotesContract.LegacyMarker + "\nLegacy notes";
        File.WriteAllText(target, original);
        var store = new WindowsManagedNotesFileStore();
        var inspection = await store.InspectAsync(temp.Path, TestContext.Current.CancellationToken);
        inspection.IsManaged.Should().BeTrue();
        inspection.TargetPath.Should().Be(target);
        File.ReadAllText(target).Should().Be(original);

        var currentContent = ManagedNotesContract.Marker + "\nCadenza notes";
        var result = await store.WriteAsync(
            new ManagedNotesWriteRequest(target, currentContent, inspection.ContentHash),
            TestContext.Current.CancellationToken);

        result.Succeeded.Should().BeTrue();
        File.ReadAllText(target).Should().Be(currentContent);
        Directory.GetFiles(temp.Path).Should().ContainSingle();
    }

    [Fact]
    public async Task Unmanaged_legacy_notes_block_creation_of_a_duplicate_Cadenza_file()
    {
        using var temp = new TemporaryDirectory();
        var legacyPath = Path.Combine(temp.Path, ManagedNotesContract.LegacyFileName);
        File.WriteAllText(legacyPath, "Human-authored notes");
        var store = new WindowsManagedNotesFileStore();

        var inspection = await store.InspectAsync(temp.Path, TestContext.Current.CancellationToken);
        var result = await store.WriteAsync(
            new ManagedNotesWriteRequest(inspection.TargetPath, ManagedNotesContract.Marker, inspection.ContentHash),
            TestContext.Current.CancellationToken);

        inspection.IsManaged.Should().BeFalse();
        result.Succeeded.Should().BeFalse();
        File.ReadAllText(legacyPath).Should().Be("Human-authored notes");
        File.Exists(Path.Combine(temp.Path, ManagedNotesContract.FileName)).Should().BeFalse();
    }

    [Fact]
    public async Task A_changed_notes_target_after_preview_cannot_overwrite_either_file()
    {
        using var temp = new TemporaryDirectory();
        var legacyPath = Path.Combine(temp.Path, ManagedNotesContract.LegacyFileName);
        var currentPath = Path.Combine(temp.Path, ManagedNotesContract.FileName);
        File.WriteAllText(legacyPath, ManagedNotesContract.LegacyMarker + "\nOriginal legacy");
        var store = new WindowsManagedNotesFileStore();
        var preview = await store.InspectAsync(temp.Path, TestContext.Current.CancellationToken);
        File.WriteAllText(currentPath, ManagedNotesContract.Marker + "\nNew current");

        var result = await store.WriteAsync(
            new ManagedNotesWriteRequest(preview.TargetPath, ManagedNotesContract.Marker, preview.ContentHash),
            TestContext.Current.CancellationToken);

        result.Succeeded.Should().BeFalse();
        File.ReadAllText(legacyPath).Should().Contain("Original legacy");
        File.ReadAllText(currentPath).Should().Contain("New current");
    }

    [Theory]
    [InlineData("MusicLibrary Notes.md")]
    [InlineData(".MusicLibrary Notes.old.tmp")]
    [InlineData("Cadenza Notes.md")]
    [InlineData(".Cadenza Notes.new.tmp")]
    public void Both_notes_identities_are_excluded_from_audio_rename_inventory(string path)
    {
        ManagedNotesContract.IsManagedNotesInventoryPath(path).Should().BeTrue();
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "CadenzaRenameTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
