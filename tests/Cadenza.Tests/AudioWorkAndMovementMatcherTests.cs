using Cadenza.Application.Filesystem;
using FluentAssertions;

namespace Cadenza.Tests;

// Verifies the filename evidence required for automatic in-folder cleanup.
public sealed class AudioWorkAndMovementMatcherTests
{
    private const string Missing = @"disk 1\01 - Bruch - Violin Concerto in Gm Op.26-1. Allegro; Masur w. Accardo & Orchestra.flac";
    private const string Found = @"Work\08 - Bruch - Violin Concerto in G minor Op.26 - 1. Allegro; Masur w. Accardo.flac";

    [Theory]
    [InlineData(Found, true)]
    [InlineData("08 - Bruch - Violin Concerto in G major Op.26 - 1. Allegro; Masur w. Accardo.flac", false)]
    [InlineData("08 - Bruch - Violin Concerto in GM Op.26 - 1. Allegro; Masur w. Accardo.flac", false)]
    [InlineData("08 - Bruch - Violin Concerto in G minor Op.44 - 1. Allegro; Masur w. Accardo.flac", false)]
    [InlineData("08 - Bruch - Violin Concerto in G minor Op.26 - 2. Allegro; Masur w. Accardo.flac", false)]
    [InlineData("08 - Bruch - Violin Concerto in G minor Op.26 - 1. Allegro; Masur w. Other violinist.flac", false)]
    [InlineData("08 - Bruch - Violin Concerto in G minor Op.26 - 1. Allegro; Masur w. Accardo & Another orchestra.flac", false)]
    [InlineData("08 - Bruch - Violin Concerto in G minor Op.26 - 1. Allegro.flac", false)]
    public void Accepts_changed_numbers_and_formatting_when_work_movement_and_credits_agree(string found, bool expected)
    {
        AudioWorkAndMovementMatcher.HaveCompleteMatch([Missing], [found]).Should().Be(expected);
    }

    [Fact]
    public void Requires_a_distinct_match_for_every_missing_path()
    {
        const string otherMovement = "02 - Bruch - Violin Concerto in Gm Op.26 - 2. Adagio; Masur w. Accardo.flac";
        const string unrelated = "01 - Another work; Masur w. Accardo.flac";
        var duplicateMissing = Missing.Replace("disk 1", "disk 2", StringComparison.Ordinal);
        var duplicateFound = Found.Replace("Work\\", "Another folder\\", StringComparison.Ordinal);

        AudioWorkAndMovementMatcher.HaveCompleteMatch([Missing, otherMovement], [Found, unrelated]).Should().BeFalse();
        AudioWorkAndMovementMatcher.HaveCompleteMatch([Missing, duplicateMissing], [Found, unrelated]).Should().BeFalse();
        AudioWorkAndMovementMatcher.HaveCompleteMatch([Missing], [Found, duplicateFound]).Should().BeFalse();
    }
}
