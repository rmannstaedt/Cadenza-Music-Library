using System.Windows;
using FluentAssertions;
using Cadenza.Presentation.Services;

namespace Cadenza.Tests;

// Verifies that saved windows fit the current virtual screen and keep separate editor placement.
public sealed class WindowBoundsPlacementTests
{
    [Fact]
    public void Manage_genres_size_fits_the_current_work_area_and_rejects_invalid_state()
    {
        var workArea = new Size(840, 620);

        WindowBoundsPlacement.FitSizeToWorkArea(new StoredWindowSize(1050, 550), workArea, 710, 420)
            .Should().Be(new StoredWindowSize(840, 550));
        WindowBoundsPlacement.FitSizeToWorkArea(new StoredWindowSize(690, 500), workArea, 710, 420)
            .Should().BeNull();
        WindowBoundsPlacement.FitSizeToWorkArea(new StoredWindowSize(810, double.PositiveInfinity), workArea, 710, 420)
            .Should().BeNull();
    }

    [Fact]
    public void Closing_window_captures_size_position_and_maximized_state_for_persistence()
    {
        var existingState = new StoredUiState
        {
            SelectedView = new StoredSelectedView("Music", "performed by", null)
        };
        var restoreBounds = new Rect(120, 80, 1280, 780);

        var result = WindowBoundsPlacement.CaptureWindowBounds(
            existingState,
            restoreBounds,
            isMaximized: true);

        result.Should().BeSameAs(existingState);
        result.SelectedView.Should().Be(new StoredSelectedView("Music", "performed by", null));
        result.WindowBounds.Should().Be(new StoredWindowBounds(120, 80, 1280, 780, true));
    }

    [Fact]
    public void Closing_editor_window_captures_size_position_and_maximized_state_for_persistence()
    {
        var existingState = new StoredUiState
        {
            SelectedView = new StoredSelectedView("Music", "performed by", null),
            WindowBounds = new StoredWindowBounds(10, 20, 1280, 780, false)
        };
        var restoreBounds = new Rect(220, 140, 1120, 620);

        var result = WindowBoundsPlacement.CaptureEditorWindowBounds(
            existingState,
            restoreBounds,
            isMaximized: true);

        result.Should().BeSameAs(existingState);
        result.SelectedView.Should().Be(new StoredSelectedView("Music", "performed by", null));
        result.WindowBounds.Should().Be(new StoredWindowBounds(10, 20, 1280, 780, false));
        result.EditorWindowBounds.Should().Be(new StoredWindowBounds(220, 140, 1120, 620, true));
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
    public void Saved_editor_window_bounds_partially_off_screen_are_moved_onto_current_screen()
    {
        var virtualScreen = new Rect(0, 0, 1920, 1080);
        var savedBounds = new StoredWindowBounds(1800, 1000, 1120, 620, false);

        var result = WindowBoundsPlacement.FitToVirtualScreen(
            savedBounds,
            virtualScreen,
            WindowBoundsPlacement.EditorMinimumWidth,
            WindowBoundsPlacement.EditorMinimumHeight);

        result.Should().Be(new StoredWindowBounds(800, 460, 1120, 620, false));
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

    [Fact]
    public void Saved_editor_window_bounds_smaller_than_editor_minimum_are_not_restored()
    {
        var virtualScreen = new Rect(0, 0, 1920, 1080);
        var savedBounds = new StoredWindowBounds(100, 100, 900, 500, false);

        var result = WindowBoundsPlacement.FitToVirtualScreen(
            savedBounds,
            virtualScreen,
            WindowBoundsPlacement.EditorMinimumWidth,
            WindowBoundsPlacement.EditorMinimumHeight);

        result.Should().BeNull();
    }
}
