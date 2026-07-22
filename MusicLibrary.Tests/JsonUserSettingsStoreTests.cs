using System.Windows.Controls;
using FluentAssertions;
using MusicLibrary.Presentation.Services;

namespace MusicLibrary.Tests;

public sealed class JsonUserSettingsStoreTests
{
    [Fact]
    public void SaveColumnWidths_writes_to_current_settings_directory()
    {
        using var temp = new TemporaryDirectory();
        var currentDirectory = Path.Combine(temp.Path, "visualtech.dk", "MusicLibrary");
        var store = new JsonUserSettingsStore(currentDirectory);

        store.SaveColumnWidths(new Dictionary<string, Dictionary<string, DataGridLength>>
        {
            ["Music: Classic\\index"] = new()
            {
                ["track title"] = new DataGridLength(240)
            }
        });

        File.Exists(Path.Combine(currentDirectory, "column-widths.json")).Should().BeTrue();
    }

    [Fact]
    public void LoadColumnWidths_maps_legacy_classic_view_key_to_classical()
    {
        using var temp = new TemporaryDirectory();
        var currentDirectory = Path.Combine(temp.Path, "visualtech.dk", "MusicLibrary");
        var store = new JsonUserSettingsStore(currentDirectory);

        store.SaveColumnWidths(new Dictionary<string, Dictionary<string, DataGridLength>>
        {
            ["Music: Classic\\index"] = new()
            {
                ["Title"] = new DataGridLength(240)
            }
        });

        var widths = store.LoadColumnWidths();

        widths.Should().ContainKey("Music: Classical\\index");
        widths.Should().NotContainKey("Music: Classic\\index");
    }

    [Fact]
    public void SaveUiState_writes_to_current_settings_directory()
    {
        using var temp = new TemporaryDirectory();
        var currentDirectory = Path.Combine(temp.Path, "visualtech.dk", "MusicLibrary");
        var store = new JsonUserSettingsStore(currentDirectory);

        store.SaveUiState(new StoredUiState
        {
            SelectedView = new StoredSelectedView("Music: Gregorian", "index", "Gregorian"),
            TextSizeOffset = 2
        });

        File.Exists(Path.Combine(currentDirectory, "ui-state.json")).Should().BeTrue();
    }

    [Fact]
    public void LoadUiState_reads_from_current_settings_directory()
    {
        using var temp = new TemporaryDirectory();
        var currentDirectory = Path.Combine(temp.Path, "visualtech.dk", "MusicLibrary");
        var store = new JsonUserSettingsStore(currentDirectory);

        store.SaveUiState(new StoredUiState
        {
            SelectedView = new StoredSelectedView("Music: Gregorian", "index", "Gregorian"),
            TextSizeOffset = 2
        });

        var state = store.LoadUiState();

        state.Should().NotBeNull();
        state!.SelectedView.Should().Be(new StoredSelectedView("Music: Gregorian", "index", "Gregorian"));
        state.TextSizeOffset.Should().Be(2);
    }

    [Fact]
    public void LoadUiState_ignores_the_removed_legacy_player_path()
    {
        using var temp = new TemporaryDirectory();
        var currentDirectory = Path.Combine(temp.Path, "visualtech.dk", "MusicLibrary");
        Directory.CreateDirectory(currentDirectory);
        File.WriteAllText(
            Path.Combine(currentDirectory, "ui-state.json"),
            """
            {
              "TextSizeOffset": 1,
              "ResonicPlayerExecutablePath": "C:\\Program Files\\Resonic\\Resonic.exe"
            }
            """);
        var store = new JsonUserSettingsStore(currentDirectory);

        var state = store.LoadUiState();

        state.Should().NotBeNull();
        state!.TextSizeOffset.Should().Be(1);

        store.SaveUiState(state);
        File.ReadAllText(Path.Combine(currentDirectory, "ui-state.json"))
            .Should().NotContain("ResonicPlayerExecutablePath");
    }

    [Fact]
    public void Malformed_noncritical_settings_are_treated_as_missing()
    {
        using var temp = new TemporaryDirectory();
        var currentDirectory = Path.Combine(temp.Path, "visualtech.dk", "MusicLibrary");
        Directory.CreateDirectory(currentDirectory);
        File.WriteAllText(Path.Combine(currentDirectory, "column-widths.json"), "{not valid json");
        File.WriteAllText(Path.Combine(currentDirectory, "ui-state.json"), "{not valid json");
        var store = new JsonUserSettingsStore(currentDirectory);

        var widths = store.LoadColumnWidths();
        var state = store.LoadUiState();

        widths.Should().BeEmpty();
        state.Should().BeNull();
    }

    [Fact]
    public void Failed_ui_state_replacement_preserves_the_previous_complete_file()
    {
        using var temp = new TemporaryDirectory();
        var currentDirectory = Path.Combine(temp.Path, "visualtech.dk", "MusicLibrary");
        var settingsPath = Path.Combine(currentDirectory, "ui-state.json");
        var store = new JsonUserSettingsStore(currentDirectory);
        store.SaveUiState(new StoredUiState
        {
            SelectedView = new StoredSelectedView("Music: Classical", "index", "Classical"),
            TextSizeOffset = 1
        });

        using (File.Open(settingsPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var save = () => store.SaveUiState(new StoredUiState
            {
                SelectedView = new StoredSelectedView("Music: Gregorian", "composer", "Gregorian"),
                TextSizeOffset = 3
            });

            var exception = Record.Exception(save);
            Assert.True(
                exception is IOException or UnauthorizedAccessException,
                $"Expected a filesystem replacement failure, but got {exception?.GetType().Name ?? "no exception"}.");
        }

        var state = store.LoadUiState();
        state.Should().NotBeNull();
        state!.SelectedView.Should().Be(new StoredSelectedView("Music: Classical", "index", "Classical"));
        state.TextSizeOffset.Should().Be(1);
        Directory.GetFiles(currentDirectory, ".*.tmp").Should().BeEmpty();
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "MusicLibraryTests",
                Guid.NewGuid().ToString("N"));

            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
    }
}
