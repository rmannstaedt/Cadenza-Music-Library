using FluentAssertions;
using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Tests;

public sealed class AudioFolderNameParserTests
{
    private readonly AudioFolderNameParser parser = new();
    private readonly AudioFolderNameFormatter formatter = new();

    [Theory]
    [MemberData(nameof(RecognizedFolderNames))]
    public void Parse_recognizes_anchored_real_world_fixtures(
        string folderName,
        bool allowLegacyParenthetical,
        int expectedDiscIndex,
        char? expectedSegment,
        string expectedTitle,
        AudioFolderNamingFormat expectedFormat)
    {
        var result = parser.Parse(folderName, allowLegacyParenthetical);

        result.Status.Should().Be(AudioFolderIdentityParseStatus.Parsed);
        result.Identity.Should().Be(new AudioFolderIdentity(
            expectedDiscIndex,
            expectedTitle,
            expectedSegment,
            expectedFormat));
    }

    [Theory]
    [InlineData("disk 21 op. 76")]
    [InlineData("box 1")]
    [InlineData("'1492' Conquest of Paradise - Vangelis")]
    [InlineData("Symphony No. 4 (1601)")]
    [InlineData("Album #106")]
    [InlineData("Album #0106A")]
    [InlineData("0106")]
    [InlineData("Album #0106 extra")]
    [InlineData("folder\\0106 Album")]
    public void Parse_does_not_guess_unrecognized_or_structural_names(string folderName)
    {
        parser.Parse(folderName).Status.Should().Be(AudioFolderIdentityParseStatus.Unrecognized);
    }

    [Fact]
    public void Parse_treats_parenthetical_form_as_explicit_read_compatibility_only()
    {
        const string folderName = "Den Sidste Slæderejse - Knud Møller (1796)";

        parser.Parse(folderName).Status.Should().Be(AudioFolderIdentityParseStatus.Unrecognized);
        parser.Parse(folderName, allowLegacyParenthetical: true).Status
            .Should().Be(AudioFolderIdentityParseStatus.Parsed);
    }

    [Theory]
    [InlineData("Album #0000")]
    [InlineData("0000 Album")]
    public void Parse_rejects_zero_disc_index(string folderName)
    {
        var result = parser.Parse(folderName);

        result.Status.Should().Be(AudioFolderIdentityParseStatus.Invalid);
        result.Identity.Should().BeNull();
    }

    [Theory]
    [InlineData("0106 Album #0107", false)]
    [InlineData("0106 Album #0106", false)]
    [InlineData("0106 Album (0107)", true)]
    [InlineData("Bach #0106 + Mozart #0107", false)]
    public void Parse_marks_multiple_exposed_identity_tokens_ambiguous(
        string folderName,
        bool allowLegacyParenthetical)
    {
        var result = parser.Parse(folderName, allowLegacyParenthetical);

        result.Status.Should().Be(AudioFolderIdentityParseStatus.Ambiguous);
        result.Identity.Should().BeNull();
    }

    [Fact]
    public void Formatter_moves_only_the_identity_token_and_preserves_unicode_and_suffix()
    {
        var parsed = parser.Parse("1777a Dvořák – Smyčcový kvartet").Identity!;

        var trailing = formatter.Format(parsed, AudioFolderTransformationTarget.TrailingHash);
        trailing.Should().Be("Dvořák – Smyčcový kvartet #1777a");

        var reparsed = parser.Parse(trailing).Identity!;
        formatter.Format(reparsed, AudioFolderTransformationTarget.Leading)
            .Should().Be("1777a Dvořák – Smyčcový kvartet");
    }

    [Fact]
    public void Formatter_converts_legacy_parenthetical_without_rewriting_quoted_title_numbers()
    {
        var parsed = parser.Parse(
            "'1492' Conquest of Paradise - Vangelis (0734)",
            allowLegacyParenthetical: true).Identity!;

        formatter.Format(parsed, AudioFolderTransformationTarget.TrailingHash)
            .Should().Be("'1492' Conquest of Paradise - Vangelis #0734");
    }

    [Fact]
    public void Formatter_preserves_long_descriptive_title_exactly()
    {
        var title = $"Long composer {new string('x', 220)}";
        var identity = new AudioFolderIdentity(
            418,
            title,
            null,
            AudioFolderNamingFormat.Leading);

        formatter.Format(identity, AudioFolderTransformationTarget.TrailingHash)
            .Should().Be($"{title} #0418");
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(10000, null)]
    [InlineData(106, 'A')]
    public void Formatter_rejects_identity_values_outside_the_approved_token_grammar(
        int discIndex,
        char? segment)
    {
        var identity = new AudioFolderIdentity(
            discIndex,
            "Album",
            segment,
            AudioFolderNamingFormat.Leading);

        var act = () => formatter.Format(identity, AudioFolderTransformationTarget.TrailingHash);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Location_contract_allows_staging_and_curated_observations_for_one_disc()
    {
        var curated = CreateDiscObservation("NeoclassicalMusic", AudioLocationStatus.Known);
        var staging = CreateDiscObservation("NeoclassicalCdRip", AudioLocationStatus.Unverified);

        AudioDiscLocationObservation[] observations = [curated, staging];

        observations.Should().HaveCount(2);
        observations.Select(candidate => candidate.ObservedDiscIndex)
            .Should().OnlyContain(discIndex => discIndex == 106);
    }

    private static AudioDiscLocationObservation CreateDiscObservation(
        string rootKey,
        AudioLocationStatus status) =>
        new(
            rootKey,
            "Composer\\Album #0106",
            106,
            null,
            AudioFolderNamingFormat.TrailingHash,
            status,
            CatalogDiscId: 42,
            LastSeenUtc: null,
            LastVerifiedUtc: null);

    public static TheoryData<
        string,
        bool,
        int,
        char?,
        string,
        AudioFolderNamingFormat> RecognizedFolderNames =>
        new()
        {
            {
                "1547 Gulda spielt Beethoven - Die Klaviersonaten - Die Klavierkonzerte",
                false,
                1547,
                null,
                "Gulda spielt Beethoven - Die Klaviersonaten - Die Klavierkonzerte",
                AudioFolderNamingFormat.Leading
            },
            {
                "1777c Chamber Orchestra of Europe - Harnoncourt - Beethoven",
                false,
                1777,
                'c',
                "Chamber Orchestra of Europe - Harnoncourt - Beethoven",
                AudioFolderNamingFormat.Leading
            },
            {
                "Royal Philharmonic Chamber Ensemble- Dvořák- String Quartet No. 12 [+borodin string quartet 2] #0106",
                false,
                106,
                null,
                "Royal Philharmonic Chamber Ensemble- Dvořák- String Quartet No. 12 [+borodin string quartet 2]",
                AudioFolderNamingFormat.TrailingHash
            },
            {
                "'1492' Conquest of Paradise - Vangelis #0734",
                false,
                734,
                null,
                "'1492' Conquest of Paradise - Vangelis",
                AudioFolderNamingFormat.TrailingHash
            },
            {
                "Den Sidste Slæderejse - Knud Møller (1796)",
                true,
                1796,
                null,
                "Den Sidste Slæderejse - Knud Møller",
                AudioFolderNamingFormat.LegacyParenthetical
            }
        };
}
