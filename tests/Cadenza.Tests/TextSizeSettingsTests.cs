using FluentAssertions;
using Cadenza.Presentation.Services;
using Cadenza.Presentation.ViewModels;

namespace Cadenza.Tests;

// Verifies the text-size offset range, command availability, and persistence.
public sealed class TextSizeSettingsTests
{
    [Fact]
    public void Commands_adjust_persist_and_reset_the_text_size_offset()
    {
        var store = new MemoryUserSettingsStore
        {
            State = new StoredUiState
            {
                SelectedView = new StoredSelectedView("Music: Baroque", "index", "Baroque")
            }
        };
        var settings = new TextSizeSettingsViewModel(store);
        var changedProperties = new List<string?>();
        settings.PropertyChanged += (_, eventArgs) => changedProperties.Add(eventArgs.PropertyName);

        settings.IncreaseCommand.Execute(null);
        settings.IncreaseCommand.Execute(null);

        settings.Offset.Should().Be(2);
        settings.DisplayText.Should().Be("+2");
        store.State!.TextSizeOffset.Should().Be(2);
        store.State.SelectedView.Should().Be(new StoredSelectedView("Music: Baroque", "index", "Baroque"));
        changedProperties.Should().Contain(nameof(TextSizeSettingsViewModel.Offset));
        changedProperties.Should().NotContain("SetOffset");

        settings.ResetCommand.Execute(null);

        settings.Offset.Should().Be(0);
        settings.DisplayText.Should().Be("default");
        store.State.TextSizeOffset.Should().Be(0);
    }

    [Fact]
    public void Stored_offset_is_clamped_and_commands_stop_at_supported_limits()
    {
        var store = new MemoryUserSettingsStore
        {
            State = new StoredUiState { TextSizeOffset = 99 }
        };
        var settings = new TextSizeSettingsViewModel(store);

        settings.Offset.Should().Be(TextSizeSettingsViewModel.MaximumOffset);
        settings.IncreaseCommand.CanExecute(null).Should().BeFalse();

        while (settings.DecreaseCommand.CanExecute(null))
        {
            settings.DecreaseCommand.Execute(null);
        }

        settings.Offset.Should().Be(TextSizeSettingsViewModel.MinimumOffset);
        settings.DecreaseCommand.CanExecute(null).Should().BeFalse();
        store.State!.TextSizeOffset.Should().Be(TextSizeSettingsViewModel.MinimumOffset);
    }

    // Holds text-size settings for command tests independently of the current profile.
    private sealed class MemoryUserSettingsStore : IUserSettingsStore
    {
        public StoredUiState? State { get; set; }

        public Dictionary<string, Dictionary<string, System.Windows.Controls.DataGridLength>> LoadColumnWidths() => new();

        public void SaveColumnWidths(Dictionary<string, Dictionary<string, System.Windows.Controls.DataGridLength>> columnWidths)
        {
        }

        public StoredUiState? LoadUiState() => State;

        public void SaveUiState(StoredUiState state) => State = state;
    }
}
