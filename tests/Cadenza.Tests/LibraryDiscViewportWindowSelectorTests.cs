using FluentAssertions;
using Cadenza.Application.Models;

namespace Cadenza.Tests;

// Checks that editor-follow positioning keeps the saved track visible and maximizes context from its disc.
public sealed class LibraryDiscViewportWindowSelectorTests
{
    [Fact]
    public void Select_maximizes_rows_from_the_target_disc_and_prefers_the_later_window()
    {
        var rows = new[]
        {
            Row(1, 10),
            Row(2, 20),
            Row(2, 21),
            Row(2, 22),
            Row(2, 23),
            Row(2, 24),
            Row(3, 30)
        };

        var result = LibraryDiscViewportWindowSelector.Select(rows, rows[3], visibleItemCapacity: 3);

        result.Should().NotBeNull();
        result!.StartIndex.Should().Be(3);
        result.AnchorRow.TrackId.Should().Be(22);
        result.TargetRow.TrackId.Should().Be(22);
    }

    [Fact]
    public void Select_keeps_the_target_in_the_window_when_later_disc_rows_are_preferred()
    {
        var rows = Enumerable.Range(1, 8)
            .Select(trackId => Row(2, trackId))
            .ToArray();

        var result = LibraryDiscViewportWindowSelector.Select(rows, rows[1], visibleItemCapacity: 4);

        result.Should().NotBeNull();
        result!.StartIndex.Should().Be(1);
        result.StartIndex.Should().BeLessThanOrEqualTo(1);
        (result.StartIndex + result.VisibleItemCapacity).Should().BeGreaterThan(1);
    }

    [Fact]
    public void Select_uses_the_whole_result_when_it_fits()
    {
        var rows = new[] { Row(2, 1), Row(2, 2), Row(2, 3) };

        var result = LibraryDiscViewportWindowSelector.Select(rows, rows[1], visibleItemCapacity: 20);

        result.Should().NotBeNull();
        result!.StartIndex.Should().Be(0);
        result.VisibleItemCapacity.Should().Be(3);
    }

    [Fact]
    public void Select_returns_null_when_the_target_is_not_in_the_current_projection()
    {
        var rows = new[] { Row(2, 1), Row(2, 2) };

        LibraryDiscViewportWindowSelector.Select(rows, Row(3, 30), visibleItemCapacity: 2)
            .Should()
            .BeNull();
    }

    private static LibraryViewRow Row(int discId, int trackId)
    {
        return new LibraryViewRow(
            discId,
            trackId,
            discId,
            $"Disc {discId}",
            string.Empty,
            null,
            $"Track {trackId}",
            null,
            null,
            null,
            null,
            "Classical");
    }
}
