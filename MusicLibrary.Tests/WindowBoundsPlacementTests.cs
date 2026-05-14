using System.Windows;
using FluentAssertions;
using MusicLibrary.Presentation.Services;

namespace MusicLibrary.Tests;

public sealed class WindowBoundsPlacementTests
{
    [Fact]
    public void Closing_window_captures_size_position_and_maximized_state_for_persistence()
    {
        var existingState = new StoredUiState
        {
            SelectedView = new StoredSelectedView("Music", "artist", null)
        };
        var restoreBounds = new Rect(120, 80, 1280, 780);

        var result = WindowBoundsPlacement.CaptureWindowBounds(
            existingState,
            restoreBounds,
            isMaximized: true);

        result.Should().BeSameAs(existingState);
        result.SelectedView.Should().Be(new StoredSelectedView("Music", "artist", null));
        result.WindowBounds.Should().Be(new StoredWindowBounds(120, 80, 1280, 780, true));
    }

    [Fact]
    public void Saved_window_bounds_inside_current_screen_are_restored_unchanged()
    {
        var virtualScreen = new Rect(0, 0, 1920, 1080);
        var savedBounds = new StoredWindowBounds(120, 80, 1280, 780, false);

        var result = WindowBoundsPlacement.FitToVirtualScreen(savedBounds, virtualScreen);

        result.Should().Be(savedBounds);
    }

    [Fact]
    public void Saved_maximized_state_is_preserved_when_bounds_are_restored()
    {
        var virtualScreen = new Rect(0, 0, 1920, 1080);
        var savedBounds = new StoredWindowBounds(120, 80, 1280, 780, true);

        var result = WindowBoundsPlacement.FitToVirtualScreen(savedBounds, virtualScreen);

        result.Should().NotBeNull();
        result!.IsMaximized.Should().BeTrue();
    }

    [Fact]
    public void Saved_window_bounds_partially_off_screen_are_moved_onto_current_screen()
    {
        var virtualScreen = new Rect(0, 0, 1920, 1080);
        var savedBounds = new StoredWindowBounds(1600, 900, 1280, 780, false);

        var result = WindowBoundsPlacement.FitToVirtualScreen(savedBounds, virtualScreen);

        result.Should().Be(new StoredWindowBounds(640, 300, 1280, 780, false));
    }

    [Fact]
    public void Saved_window_bounds_from_larger_monitor_are_shrunk_to_current_screen_when_needed()
    {
        var virtualScreen = new Rect(0, 0, 1366, 768);
        var savedBounds = new StoredWindowBounds(0, 0, 2560, 1440, false);

        var result = WindowBoundsPlacement.FitToVirtualScreen(savedBounds, virtualScreen);

        result.Should().Be(new StoredWindowBounds(0, 0, 1366, 768, false));
    }

    [Fact]
    public void Saved_window_bounds_smaller_than_minimum_are_not_restored()
    {
        var virtualScreen = new Rect(0, 0, 1920, 1080);
        var savedBounds = new StoredWindowBounds(100, 100, 800, 500, false);

        var result = WindowBoundsPlacement.FitToVirtualScreen(savedBounds, virtualScreen);

        result.Should().BeNull();
    }
}
