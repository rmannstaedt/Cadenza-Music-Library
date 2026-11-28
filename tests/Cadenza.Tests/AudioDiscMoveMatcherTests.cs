using Cadenza.Application.Filesystem;
using FluentAssertions;

namespace Cadenza.Tests;

// Verifies that only complete, unambiguous track inventories match by number.
public sealed class AudioDiscMoveMatcherTests
{
    [Theory]
    [InlineData("b", 3, 4, 123, false)]
    [InlineData("b", 1, 3, 123, false)]
    [InlineData("b", null, 3, 123, false)]
    [InlineData("a", 2, 3, 123, false)]
    [InlineData(null, 2, 3, 123, false)]
    [InlineData("b", 2, 3, 124, false)]
    [InlineData("b", 2, 3, 123, true)]
    public void Matches_only_equal_complete_inventories_for_the_same_disc(
        string? secondSegment,
        int? secondNumber,
        int thirdNumber,
        int observedDiscIndex,
        bool expected)
    {
        AudioFolderTrackInventory[] source = [new(123, "a", [1, 3]), new(123, "b", [2])];
        AudioFolderTrackInventory[] destination = [new(123, "a", [1]), new(observedDiscIndex, secondSegment, [secondNumber, thirdNumber])];

        AudioDiscMoveMatcher.HaveMatchingTrackNumbers(source, destination).Should().Be(expected);
    }

    [Fact]
    public void Repeated_numbers_across_split_parts_and_partial_moves_are_ambiguous()
    {
        AudioFolderTrackInventory[] source = [new(123, "a", [1, 2]), new(123, "b", [3, 4])];

        AudioDiscMoveMatcher.HaveMatchingTrackNumbers(source,
            [new(123, "a", [1, 2]), new(123, "b", [1, 2])]).Should().BeFalse();
        AudioDiscMoveMatcher.HaveMatchingTrackNumbers(source,
            [new(123, "a", [1, 2]), new(123, "b", [3])]).Should().BeFalse();
        AudioDiscMoveMatcher.HaveMatchingTrackNumbers(source,
            [new(123, "a", [1, 2]), new(123, "b", [])]).Should().BeFalse();
    }
}
