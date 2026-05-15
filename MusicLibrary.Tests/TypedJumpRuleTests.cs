using FluentAssertions;
using MusicLibrary.Application.Models;
using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary.Tests;

public sealed class TypedJumpRuleTests
{
    [Fact]
    public void Grouped_typed_jump_matches_category_forward_without_wrapping()
    {
        var bartok = Row(1, "Bartok, Bela", "Concerto for Orchestra");
        var beethoven = Row(2, "Beethoven, Ludwig van", "Symphony No. 5");
        var mozart = Row(3, "Mozart, Wolfgang Amadeus", "Piano Concerto");
        var rows = new[] { bartok, beethoven, mozart };

        LibraryRowTypedJump.FindNextMatch(
                rows,
                bartok,
                "beethoven",
                useCategory: true,
                flatColumnName: null)
            .Should().BeSameAs(beethoven);

        LibraryRowTypedJump.FindNextMatch(
                rows,
                beethoven,
                "bartok",
                useCategory: true,
                flatColumnName: null)
            .Should().BeNull();
    }

    [Fact]
    public void Flat_typed_jump_matches_first_visible_column()
    {
        var first = Row(1, "Category", "Alpha", performedBy: "Zebra");
        var second = Row(2, "Category", "Beta", performedBy: "Kempff");

        LibraryRowTypedJump.FindNextMatch(
                new[] { first, second },
                first,
                "kem",
                useCategory: false,
                flatColumnName: LibraryGridLayout.PerformedByColumnName)
            .Should().BeSameAs(second);
    }

    [Fact]
    public void Typed_jump_without_selected_row_starts_at_top_row()
    {
        var first = Row(1, "Bach, Johann Sebastian", "Brandenburg Concerto");
        var second = Row(2, "Beethoven, Ludwig van", "Symphony No. 5");

        LibraryRowTypedJump.FindNextMatch(
                new[] { first, second },
                selectedRow: null,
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
