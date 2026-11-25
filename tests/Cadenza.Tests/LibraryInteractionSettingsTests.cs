using FluentAssertions;
using Cadenza.Presentation.Services;
using Cadenza.Presentation.ViewModels;

namespace Cadenza.Tests;

// Verifies interaction defaults and persistence for catalog double-click and media-key settings.
public sealed class LibraryInteractionSettingsTests
{
    [Fact]
    public void Missing_settings_use_compatibility_defaults()
    {
        var settings = new LibraryInteractionSettingsViewModel(new MemoryUserSettingsStore());

        settings.DoubleClickAction.Should().Be(CatalogRowDoubleClickAction.PlayDisc);
        settings.IsPlayDiscSelected.Should().BeTrue();
        settings.IsOpenInEditorSelected.Should().BeFalse();
        settings.UseAlternateMediaKeyHandling.Should().BeFalse();
    }

    [Fact]
    public void Commands_persist_real_changes_and_preserve_other_ui_state()
    {
        var selectedView = new StoredSelectedView("Music: Baroque", "index", "Baroque");
        var store = new MemoryUserSettingsStore
        {
            State = new StoredUiState { SelectedView = selectedView }
        };
        var settings = new LibraryInteractionSettingsViewModel(store);
        var changedProperties = new List<string?>();
        settings.PropertyChanged += (_, eventArgs) => changedProperties.Add(eventArgs.PropertyName);

        settings.SelectPlayDiscCommand.Execute(null);
        store.SaveCount.Should().Be(0);

        settings.SelectOpenInEditorCommand.Execute(null);
        settings.SelectOpenInEditorCommand.Execute(null);

        settings.DoubleClickAction.Should().Be(CatalogRowDoubleClickAction.OpenInEditor);
        settings.IsOpenInEditorSelected.Should().BeTrue();
        settings.IsPlayDiscSelected.Should().BeFalse();
        store.SaveCount.Should().Be(1);
        store.State!.DoubleClickAction.Should().Be("OpenInEditor");
        store.State.MediaKeyHandling.Should().Be("Standard");
        store.State.SelectedView.Should().Be(selectedView);
        changedProperties.Should().Contain(nameof(LibraryInteractionSettingsViewModel.DoubleClickAction));
        changedProperties.Should().Contain(nameof(LibraryInteractionSettingsViewModel.IsOpenInEditorSelected));
        changedProperties.Should().Contain(nameof(LibraryInteractionSettingsViewModel.IsPlayDiscSelected));

        settings.ToggleAlternateMediaKeyHandlingCommand.Execute(null);

        settings.UseAlternateMediaKeyHandling.Should().BeTrue();
        store.SaveCount.Should().Be(2);
        store.State.MediaKeyHandling.Should().Be("Alternate");
        changedProperties.Should().Contain(nameof(LibraryInteractionSettingsViewModel.UseAlternateMediaKeyHandling));
    }

    [Fact]
    public void Persisted_settings_are_loaded()
    {
        var store = new MemoryUserSettingsStore
        {
            State = new StoredUiState
            {
                DoubleClickAction = "OpenInEditor",
                MediaKeyHandling = "Alternate"
            }
        };

        var settings = new LibraryInteractionSettingsViewModel(store);

        settings.IsOpenInEditorSelected.Should().BeTrue();
        settings.UseAlternateMediaKeyHandling.Should().BeTrue();
    }

    // Observes interaction settings saves while retaining unrelated state in memory.
    private sealed class MemoryUserSettingsStore : IUserSettingsStore
    {
        public StoredUiState? State { get; set; }

        public int SaveCount { get; private set; }

        public Dictionary<string, Dictionary<string, System.Windows.Controls.DataGridLength>> LoadColumnWidths() => new();

        public void SaveColumnWidths(
            Dictionary<string, Dictionary<string, System.Windows.Controls.DataGridLength>> columnWidths)
        {
        }

        public StoredUiState? LoadUiState() => State;

        public void SaveUiState(StoredUiState state)
        {
            State = state;
            SaveCount++;
        }
    }
}
