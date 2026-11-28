using FluentAssertions;
using Cadenza.Application.Models;
using Cadenza.Presentation.ViewModels;

namespace Cadenza.Tests;

// Checks that typed jump uses the configured group or flat label and returns the first visible match.
public sealed class TypedJumpRuleTests
{
    [Fact]
    public void Grouped_typed_jump_matches_first_category_from_top()
    {
        var bartok = Row(1, "Bartok, Bela", "Concerto for Orchestra");
        var beethoven = Row(2, "Beethoven, Ludwig van", "Symphony No. 5");
        var mozart = Row(3, "Mozart, Wolfgang Amadeus", "Piano Concerto");
        var rows = new[] { bartok, beethoven, mozart };

        LibraryRowTypedJump.FindFirstMatch(
                rows,
                "beethoven",
                useCategory: true,
                flatColumnName: null)
            .Should().BeSameAs(beethoven);

        LibraryRowTypedJump.FindFirstMatch(
                rows,
                "bartok",
                useCategory: true,
                flatColumnName: null)
            .Should().BeSameAs(bartok);
    }

    [Fact]
    public void Flat_typed_jump_matches_first_visible_column()
    {
        var first = Row(1, "Category", "Alpha", performedBy: "Zebra");
        var second = Row(2, "Category", "Beta", performedBy: "Kempff");

        LibraryRowTypedJump.FindFirstMatch(
                new[] { first, second },
                "kem",
                useCategory: false,
                flatColumnName: LibraryGridLayout.PerformedByColumnName)
            .Should().BeSameAs(second);
    }

    [Fact]
    public void Typed_jump_returns_first_matching_row_when_categories_repeat()
    {
        var first = Row(1, "Bach, Johann Sebastian", "Brandenburg Concerto");
        var second = Row(2, "Bach, Johann Sebastian", "Goldberg Variations");

        LibraryRowTypedJump.FindFirstMatch(
                new[] { first, second },
                "bach",
                useCategory: true,
                flatColumnName: null)
            .Should().BeSameAs(first);
    }

    private static LibraryViewRow Row(
        int discId,
        string category,
        string title,
        string? performedBy = null)
    {
        return new LibraryViewRow(
            discId,
            discId * 10,
            discId,
            title,
            category,
            null,
            title,
            null,
            null,
            null,
            performedBy,
            "classic");
    }
}
