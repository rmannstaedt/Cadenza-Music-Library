using System.Windows.Controls;
using FluentAssertions;
using Cadenza.Application.Filesystem;
using Cadenza.Presentation.Services;

namespace Cadenza.Tests;

// Checks that JSON settings preserve previous data, stable view keys, and usable column widths.
public sealed class JsonUserSettingsStoreTests
{
    [Fact]
    public void Manage_genres_window_size_round_trips_alongside_the_saved_view()
    {
        using var temp = new TemporaryDirectory();
        var store = new JsonUserSettingsStore(temp.Path);
        var view = new StoredSelectedView("Music", "index", null);
        var size = new StoredWindowSize(890, 550);

        store.SaveUiState(new StoredUiState { SelectedView = view });
        var state = store.LoadUiState()!;
        state.ManageGenresWindowSize.Should().BeNull();
        state.ManageGenresWindowSize = size;
        store.SaveUiState(state);

        var reopened = new JsonUserSettingsStore(temp.Path).LoadUiState()!;
        reopened.ManageGenresWindowSize.Should().Be(size);
        reopened.SelectedView.Should().Be(view);
    }

    [Fact]
    public void SaveColumnWidths_writes_to_current_settings_directory()
    {
        using var temp = new TemporaryDirectory();
        var currentDirectory = Path.Combine(temp.Path, "visualtech.dk", "Cadenza");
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
        var currentDirectory = Path.Combine(temp.Path, "visualtech.dk", "Cadenza");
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
        var currentDirectory = Path.Combine(temp.Path, "visualtech.dk", "Cadenza");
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
        var currentDirectory = Path.Combine(temp.Path, "visualtech.dk", "Cadenza");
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
    public void Data_scope_round_trips_as_a_stable_name()
    {
        using var temp = new TemporaryDirectory();
        var currentDirectory = Path.Combine(temp.Path, "visualtech.dk", "Cadenza");
        var store = new JsonUserSettingsStore(currentDirectory);
        var state = new StoredUiState();
        LibraryDataScopeSettings.Store(state, LibraryDataScope.SecondSort);

        store.SaveUiState(state);

        var loaded = store.LoadUiState();
        loaded!.SelectedDataScope.Should().Be("SecondSort");
        LibraryDataScopeSettings.Resolve(loaded).Should().Be(LibraryDataScope.SecondSort);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("FutureScope")]
    [InlineData("999")]
    public void Missing_or_unknown_data_scope_defaults_to_all(string? storedValue)
    {
        var state = new StoredUiState { SelectedDataScope = storedValue };

        LibraryDataScopeSettings.Resolve(state).Should().Be(LibraryDataScope.All);
    }

    [Fact]
    public void Interaction_settings_round_trip_as_stable_names()
    {
        using var temp = new TemporaryDirectory();
        var currentDirectory = Path.Combine(temp.Path, "visualtech.dk", "Cadenza");
        var store = new JsonUserSettingsStore(currentDirectory);
        var state = new StoredUiState();
        UserInteractionSettings.Store(
            state,
            CatalogRowDoubleClickAction.OpenInEditor,
            MediaKeyHandlingMode.Alternate);

        store.SaveUiState(state);

        var loaded = store.LoadUiState();
        loaded!.DoubleClickAction.Should().Be("OpenInEditor");
        loaded.MediaKeyHandling.Should().Be("Alternate");
        UserInteractionSettings.ResolveDoubleClickAction(loaded)
            .Should().Be(CatalogRowDoubleClickAction.OpenInEditor);
        UserInteractionSettings.ResolveMediaKeyHandling(loaded)
            .Should().Be(MediaKeyHandlingMode.Alternate);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("FutureAction")]
    [InlineData("1")]
    [InlineData("999")]
    public void Missing_or_unknown_interaction_settings_use_compatibility_defaults(string? storedValue)
    {
        var state = new StoredUiState
        {
            DoubleClickAction = storedValue,
            MediaKeyHandling = storedValue
        };

        UserInteractionSettings.ResolveDoubleClickAction(state)
            .Should().Be(CatalogRowDoubleClickAction.PlayDisc);
        UserInteractionSettings.ResolveMediaKeyHandling(state)
            .Should().Be(MediaKeyHandlingMode.Standard);
    }

    [Fact]
    public void LoadUiState_ignores_the_removed_legacy_player_path()
    {
        using var temp = new TemporaryDirectory();
        var currentDirectory = Path.Combine(temp.Path, "visualtech.dk", "Cadenza");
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
        var currentDirectory = Path.Combine(temp.Path, "visualtech.dk", "Cadenza");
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
        var currentDirectory = Path.Combine(temp.Path, "visualtech.dk", "Cadenza");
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

    // Owns the temporary settings directory for file migration and failed-publication tests.
    private sealed class TemporaryDirectory : IDisposable
    {
        public TemporaryDirectory()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "CadenzaTests",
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
