using FluentAssertions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Services;

namespace Cadenza.Tests;

// Verifies the filename matcher's confidence, tie handling, and recognition of real classical naming variants.
public sealed class CatalogAudioFileCandidateMatcherTests
{
    [Fact]
    public void Clicked_file_matches_its_catalog_work_independently_of_the_physical_track_number()
    {
        var first = Track("Haydn", "Symphony no. 91 in E flat major");
        var second = Track("Haydn", "Symphony no. 104 in D major") with { TrackId = 11, TrackIndex = 2 };
        var file = new CatalogAudioFileCandidate("01 - Haydn Symphony no. 104 in D major - Allegro.flac", 1);

        CatalogAudioFileCandidateMatcher.FindUniqueBestTrack([first, second], file).Should().Be(second);
    }

    [Fact]
    public void Clicked_file_with_equally_credible_works_leaves_the_catalog_track_unresolved()
    {
        var first = Track("Haydn", "Symphony no. 104 in D major");
        var sameWork = first with { TrackId = 11, TrackIndex = 2 };
        var file = new CatalogAudioFileCandidate("02 - Haydn Symphony no. 104 in D major - Allegro.flac", 2);

        CatalogAudioFileCandidateMatcher.FindUniqueBestTrack([first, sameWork], file).Should().BeNull();
    }

    [Fact]
    public void Handel_examples_select_the_expected_work_starts()
    {
        var candidates = Candidates(
            "01 - Concerto grosso op. 6 no. 7 in B-Dur- Largo.flac",
            "02 - Concerto grosso op. 6 no. 7 in B-Dur- Allegro.flac",
            "06 - Feuerwerksmusik Concerto grosso D-Dur in D major- Ouverture.flac",
            "07 - Feuerwerksmusik Concerto grosso D-Dur in D major- Bourree.flac",
            "12 - Concerto grosso op. 6 no. 8 in e-Moll- Allemande.flac",
            "18 - Sinfonia e-Moll in E minor (aus Messias).flac");

        Match(Track("Händel, Georg Friedrich", "Concerto Grosso in D major \"Fireworks music\""), candidates)
            .Should().Be(2);
        Match(Track("Händel, Georg Friedrich", "Concerto Grosso no. 7 in B flat major", "6.7"), candidates)
            .Should().Be(0);
        Match(Track("Händel, Georg Friedrich", "Sinfonia in E minor (from \"Messiah\")"), candidates)
            .Should().Be(5);
    }

    [Theory]
    [InlineData("Brandenburg Concerto no. 1 in F major", "BWV 1046", 0)]
    [InlineData("Brandenburg Concerto no. 2 in F major", "BWV 1047", 4)]
    [InlineData("Brandenburg Concerto no. 3 in G major", "BWV 1048", 7)]
    public void Brandenburg_examples_select_the_first_movement_of_the_requested_concerto(
        string title,
        string opus,
        int expectedIndex)
    {
        var candidates = Candidates(
            "01 - Brandenburg Concerto No.1 in F Major-I Allegro.flac",
            "02 - Brandenburg Concerto No.1 in F Major-II Adagio.flac",
            "03 - Brandenburg Concerto No.1 in F Major-III Allegro.flac",
            "04 - Brandenburg Concerto No.1 in F Major-IV Menuetto.flac",
            "05 - Brandenburg Concerto No.2 in F Major-I Allegro.flac",
            "06 - Brandenburg Concerto No.2 in F Major-II Andante.flac",
            "07 - Brandenburg Concerto No.2 in F Major-III Allegro Assai.flac",
            "08 - Brandenburg Concerto No.3 in G Major-I Allegro.flac",
            "09 - Brandenburg Concerto No.3 in G Major-II Adagio.flac",
            "10 - Brandenburg Concerto No.3 in G Major-III Allegro.flac");

        Match(Track("Bach, J. S.", title, opus), candidates).Should().Be(expectedIndex);
    }

    [Theory]
    [InlineData("Violin Suite in A major", 0)]
    [InlineData("Violin Suite no. 1 in A minor", 6)]
    [InlineData("Violin Suite no. 2 in A major", 10)]
    [InlineData("Violin Suite no. 3 in B flat major", 14)]
    [InlineData("Violin Suite no. 4 in C major", 18)]
    [InlineData("Violin Suite no. 5 in D minor", 22)]
    [InlineData("Violin Suite no. 6 in D major", 26)]
    public void Westhoff_examples_select_the_first_movement_of_the_requested_suite(
        string title,
        int expectedIndex)
    {
        var candidates = Enumerable.Range(1, 30)
            .Select(index => index switch
            {
                <= 6 => $"{index:D2} - Johann Paul von Westhoff Violin Suite in A major - movement {index}.flac",
                <= 10 => $"{index:D2} - Johann Paul von Westhoff Violin Suite No. 1 in A Minor - movement {index - 6}.flac",
                <= 14 => $"{index:D2} - Johann Paul von Westhoff Violin Suite No. 2 in A Major - movement {index - 10}.flac",
                <= 18 => $"{index:D2} - Johann Paul von Westhoff Violin Suite No. 3 in B-Flat Major - movement {index - 14}.flac",
                <= 22 => $"{index:D2} - Johann Paul von Westhoff Violin Suite No. 4 in C Major - movement {index - 18}.flac",
                <= 26 => $"{index:D2} - Johann Paul von Westhoff Violin Suite No. 5 in D Minor - movement {index - 22}.flac",
                _ => $"{index:D2} - Johann Paul von Westhoff Violin Suite No. 6 in D Major - movement {index - 26}.flac"
            })
            .Select((path, index) => new CatalogAudioFileCandidate(path, index + 1))
            .ToArray();

        Match(Track("Westhoff, Johann Paul von", title), candidates).Should().Be(expectedIndex);
    }

    [Fact]
    public void Beethoven_example_combines_reordered_title_composer_work_number_key_and_opus()
    {
        var candidates = Candidates(
            "01 - Beethoven - Piano Concerto No.1 in C major, op.15 - 1. Allegro con brio.flac",
            "02 - Beethoven - Piano Concerto No.1 in C major, op.15 - 2. Largo.flac",
            "03 - Beethoven - Piano Concerto No.1 in C major, op.15 - 3. Rondo. Allegro.flac");

        Match(
                Track(
                    "Beethoven, Ludwig van",
                    "Concerto for Piano and Orchestra no. 1 in C major",
                    "15"),
                candidates)
            .Should().Be(0);
    }

    [Fact]
    public void Beethoven_sonata_example_recognizes_a_bare_work_number_after_the_work_type()
    {
        var candidates = Candidates(
            "056 - Beethoven - Sonata 15 'Pastorale' mov.1 in D - Allegro; Kovacevich.flac",
            "072 - Beethoven - Sonata 20 mov.1 - Allegro ma non troppo; Kovacevich.flac",
            "073 - Beethoven - Sonata 20 mov.2 - Tempo di menuetto; Kovacevich.flac");

        Match(
                Track(
                    "Beethoven, Ludwig van",
                    "Sonata no. 20 in G major",
                    "49.2"),
                candidates)
            .Should().Be(1);
    }

    [Fact]
    public void A_different_bare_work_number_after_the_same_work_type_is_a_conflict()
    {
        CatalogAudioFileCandidateMatcher.FindBestMatch(
                Track("Beethoven, Ludwig van", "Sonata no. 20 in G major", "49.2"),
                Candidates("056 - Beethoven - Sonata 15 'Pastorale' mov.1 in D.flac"))
            .Should().BeNull();
    }

    [Fact]
    public void Zero_padded_labeled_work_numbers_compare_by_numeric_value()
    {
        var candidates = new[]
        {
            new CatalogAudioFileCandidate(
                "01 - Beethoven - Sonata No. 01 in F minor, Op 2.1 - 1. Allegro; Daniel Barenboim.flac",
                1),
            new CatalogAudioFileCandidate(
                "07 - Beethoven - Sonata No. 07 in D major, Op 10.3 - 1. Presto; Daniel Barenboim.flac",
                7)
        };

        Match(
                Track("Beethoven, Ludwig van", "Sonata no. 7 in D major", "10.3"),
                candidates)
            .Should().Be(1);
    }

    [Theory]
    [InlineData("07 Beethoven - Sonata No. 07 in D major.flac")]
    [InlineData("07. Beethoven - Sonata No. 07 in D major.flac")]
    [InlineData("07_Beethoven - Sonata No. 07 in D major.flac")]
    [InlineData("07Beethoven - Sonata No. 07 in D major.flac")]
    public void Leading_physical_number_does_not_require_a_dash_separator(string filename)
    {
        Match(
                Track("Beethoven, Ludwig van", "Sonata no. 7 in D major"),
                [new CatalogAudioFileCandidate(filename, 7)])
            .Should().Be(0);
    }

    [Fact]
    public void Zero_padded_bare_work_numbers_compare_by_numeric_value()
    {
        Match(
                Track("Beethoven, Ludwig van", "Sonata no. 7 in D major"),
                [new CatalogAudioFileCandidate(
                    "07 Beethoven - Sonata 007 mov.1 in D major.flac",
                    7)])
            .Should().Be(0);
    }

    [Fact]
    public void German_compound_sonata_and_dotted_opus_select_the_expected_gulda_work()
    {
        var candidates = new[]
        {
            new CatalogAudioFileCandidate(
                "01 - Konzert für Klavier und Orchester Nr. 1 C-Dur op.15 - I. Allegro assai.flac",
                1),
            new CatalogAudioFileCandidate(
                "05 - Klaviersonate Nr. 5 c-moll op. 10.1 - I. Allegro molto e con brio.flac",
                5),
            new CatalogAudioFileCandidate(
                "06 - Klaviersonate Nr. 5 c-moll op. 10.1 - II. Adagio molto.flac",
                6),
            new CatalogAudioFileCandidate(
                "07 - Klaviersonate Nr. 5 c-moll op. 10.1 - III. Finale- Prestissimo.flac",
                7)
        };

        Match(
                Track("Beethoven, Ludwig van", "Sonata no. 5 in C minor", "10.1"),
                candidates)
            .Should().Be(1);
    }

    [Fact]
    public void Dotted_candidate_opus_subnumber_matches_the_catalog_opus()
    {
        Match(
                Track(null, "Music", "10.1"),
                [new CatalogAudioFileCandidate("01 Music op. 10.1.flac", 1)])
            .Should().Be(0);
    }

    [Fact]
    public void Movement_after_an_opus_is_not_treated_as_an_opus_subnumber()
    {
        CatalogAudioFileCandidateMatcher.FindBestMatch(
                Track(null, "Music", "15.1"),
                [new CatalogAudioFileCandidate("01 Music op.15 - 1. Allegro.flac", 1)])
            .Should().BeNull();
    }

    [Fact]
    public void Separated_roman_movement_after_catalog_number_keeps_the_first_movement()
    {
        var candidates = new[]
        {
            new CatalogAudioFileCandidate(
                "05 - Schubert - Piano Sonata No. 20 in A major, D 959 I. Allegro.flac",
                5),
            new CatalogAudioFileCandidate(
                "06 - Schubert - Piano Sonata No. 20 in A major, D 959 II. Andantino.flac",
                6),
            new CatalogAudioFileCandidate(
                "07 - Schubert - Piano Sonata No. 20 in A major, D 959 III. Scherzo. Allegro vivace.flac",
                7),
            new CatalogAudioFileCandidate(
                "08 - Schubert - Piano Sonata No. 20 in A major, D 959 IV. Rondo. Allegretto.flac",
                8)
        };

        Match(
                Track("Schubert, Franz", "Sonata in A major", "D 959"),
                candidates)
            .Should().Be(0);
    }

    [Fact]
    public void Attached_catalog_number_letter_suffix_remains_significant()
    {
        Match(
                Track(null, "Music", "D 959a"),
                [new CatalogAudioFileCandidate("01 Music D 959a.flac", 1)])
            .Should().Be(0);

        CatalogAudioFileCandidateMatcher.FindBestMatch(
                Track(null, "Music", "D 959a"),
                [new CatalogAudioFileCandidate("01 Music D 959b.flac", 1)])
            .Should().BeNull();
    }

    [Theory]
    [InlineData("12.2", "12_2")]
    [InlineData("23.2", "23-2")]
    [InlineData("20.6", "20,6")]
    public void Direct_punctuation_may_join_catalog_number_components(
        string catalogOpus,
        string filenameOpus)
    {
        Match(
                Track(null, "Music", catalogOpus),
                [new CatalogAudioFileCandidate($"01 Music op. {filenameOpus}.flac", 1)])
            .Should().Be(0);
    }

    [Fact]
    public void Comma_opus_subnumber_rejects_the_previous_haydn_quartet_and_selects_the_first_movement()
    {
        var catalogTrack = Track(
            "Haydn, Joseph",
            "String Quartet in A hob. III:36",
            "20.6");
        var previousQuartetFinale = new CatalogAudioFileCandidate(
            "04 - String Quartet op.20,5 in f, Hob.III-35 - 4 Finale- Fuga a 2 soggetti.flac",
            4);
        var selectedQuartetFirstMovement = new CatalogAudioFileCandidate(
            "05 - String Quartet op.20,6 in A, Hob.III-36 - 1 Allegro di molto e scherzando.flac",
            5);

        CatalogAudioFileCandidateMatcher.FindBestMatch(
                catalogTrack,
                [previousQuartetFinale])
            .Should().BeNull();
        Match(
                catalogTrack,
                [previousQuartetFinale, selectedQuartetFirstMovement])
            .Should().Be(1);
    }

    [Theory]
    [InlineData("OP. 6 NO. 7")]
    [InlineData("op 6 no 7")]
    [InlineData("Op. 6 NR. 7")]
    [InlineData("oP 6 nr 7")]
    [InlineData("6 NR. 7")]
    public void Explicit_subnumber_labels_are_case_insensitive_and_allow_optional_punctuation(
        string filenameOpus)
    {
        Match(
                Track(null, "Music", "6.7"),
                [new CatalogAudioFileCandidate($"01 Music {filenameOpus}.flac", 1)])
            .Should().Be(0);
    }

    [Theory]
    [InlineData("6.7", "OP. 6 NOS. 7-9")]
    [InlineData("6.8", "op 6 nos 7-9")]
    [InlineData("6.9", "Op. 6 NRS. 7-9")]
    [InlineData("6.8", "6 nos 7-9")]
    public void Explicit_plural_subnumber_range_contains_each_catalog_work(
        string catalogOpus,
        string filenameOpus)
    {
        Match(
                Track(null, "Music", catalogOpus),
                [new CatalogAudioFileCandidate($"01 Music {filenameOpus}.flac", 1)])
            .Should().Be(0);
    }

    [Fact]
    public void Explicit_plural_subnumber_range_rejects_a_work_outside_the_range()
    {
        CatalogAudioFileCandidateMatcher.FindBestMatch(
                Track(null, "Music", "6.10"),
                [new CatalogAudioFileCandidate("01 Music Op 6 Nos 7-9.flac", 1)])
            .Should().BeNull();
    }

    [Fact]
    public void Whitespace_after_a_catalog_number_ends_its_identity()
    {
        CatalogAudioFileCandidateMatcher.FindBestMatch(
                Track(null, "Music", "12.2"),
                [new CatalogAudioFileCandidate("01 Music op. 12 2. Allegro.flac", 1)])
            .Should().BeNull();
    }

    [Fact]
    public void Roman_catalog_value_is_complete_before_a_separated_movement()
    {
        Match(
                Track(null, "Music", "Hob. XV"),
                [new CatalogAudioFileCandidate("01 Music Hob. XV - I. Andante.flac", 1)])
            .Should().Be(0);

        CatalogAudioFileCandidateMatcher.FindBestMatch(
                Track(null, "Music", "Hob. XV"),
                [new CatalogAudioFileCandidate("01 Music Hob. XVI - I. Andante.flac", 1)])
            .Should().BeNull();
    }

    [Fact]
    public void Whitespace_after_roman_catalog_value_ends_catalog_identity_too()
    {
        Match(
                Track(null, "Music", "Hob. XV 7"),
                [new CatalogAudioFileCandidate("01 Music Hob. XV - I. Andante.flac", 1)])
            .Should().Be(0);
    }

    [Theory]
    [InlineData("Albinoni, Tomaso", "Adagio for Organ and Strings", null, 0)]
    [InlineData("Mozart, Wolfgang Amadeus", "Clarinet Quintet in A major (1st mov.)", null, 1)]
    [InlineData("Chopin, Fryderyk", "Fantasie Impromptu in C sharp minor", null, 2)]
    [InlineData("Boccherini, Luigi", "Minuet", null, 3)]
    [InlineData("Gluck, Christoph Willibald", "Dance of the Blessed Spirits", null, 4)]
    [InlineData("Elgar, Sir Edward", "Enigma Variations 'Nimrod'", "36", 5)]
    [InlineData("Debussy, Claude", "Clair de Lune", null, 6)]
    [InlineData("Bach, J. S.", "Brandenburg Concerto no. 5 in D major", null, 7)]
    [InlineData("Tchaikovsky, Peter I.", "'The Nutcracker' Suite", "71a", 8)]
    public void Compilation_examples_use_composer_title_and_opus(
        string composer,
        string title,
        string? opus,
        int expectedIndex)
    {
        var candidates = Candidates(
            "01 - Albinoni - Adagio for Organ and Strings; Baroque Ensemble of Vienna.flac",
            "02 - Mozart - Clarinet Quintet in A Major (1st Movement); Bernhard Paumgartner.flac",
            "03 - Chopin - Fantasie Impromptu in C Sharp Minor, Op 66 No.4.flac",
            "04 - Boccherini - Minuet; Baroque Ensemble of Vienna.flac",
            "05 - Gluck - Dance of The Blessed Spirits; Baroque Ensemble of Vienna.flac",
            "06 - Elgar - 'Nimrod' from Enigma Variations, Op 36.flac",
            "07 - Debussy - Clair de Lune.flac",
            "08 - Bach - Brandenburg Concerto No.5 in D Major.flac",
            "09 - Tchaikovsky - 'The Nutcracker' Suite, Op 71a.flac");

        Match(Track(composer, title, opus), candidates).Should().Be(expectedIndex);
    }

    [Fact]
    public void Explicit_work_number_conflict_disqualifies_an_otherwise_similar_candidate()
    {
        var match = CatalogAudioFileCandidateMatcher.FindBestMatch(
            Track("Bach, J. S.", "Brandenburg Concerto no. 1 in F major"),
            Candidates("01 - Brandenburg Concerto no. 2 in F major.flac"));

        match.Should().BeNull();
    }

    [Fact]
    public void Letter_first_work_number_conflicts_with_a_numeric_work_number()
    {
        var match = CatalogAudioFileCandidateMatcher.FindBestMatch(
            Track("Haydn, Joseph", "Piano Trio no. 10 in C major", "Hob. XV 10"),
            Candidates("04 - Piano Trio no. C1 in C major Hob XV - 1. Allegro Moderato.flac"));

        match.Should().BeNull();
    }

    [Theory]
    [InlineData("C1", "c1")]
    [InlineData("f1", "F1")]
    public void Letter_first_work_numbers_match_case_insensitively(
        string catalogNumber,
        string filenameNumber)
    {
        Match(
                Track("Haydn, Joseph", $"Piano Trio no. {catalogNumber} in C major", "Hob. XV"),
                Candidates($"04 - Piano Trio no. {filenameNumber} in C major Hob XV - I. Allegro.flac"))
            .Should().Be(0);
    }

    [Fact]
    public void Confident_key_conflict_disqualifies_an_otherwise_matching_work()
    {
        var match = CatalogAudioFileCandidateMatcher.FindBestMatch(
            Track("Haydn, Joseph", "Piano Trio no. 10 in E flat major", "Hob. XV 10"),
            Candidates("04 - Piano Trio no. 10 in C major Hob XV - 1. Allegro Moderato.flac"));

        match.Should().BeNull();
    }

    [Theory]
    [InlineData("B flat major", "B-Dur")]
    [InlineData("B flat minor", "B-Moll")]
    [InlineData("B major", "H-Dur")]
    [InlineData("B minor", "H-Moll")]
    public void German_keys_match_their_english_equivalents(
        string catalogKey,
        string filenameKey)
    {
        Match(
                Track("Händel, Georg Friedrich", $"Concerto Grosso no. 7 in {catalogKey}", "6.7"),
                Candidates($"01 - Concerto grosso op. 6 no. 7 in {filenameKey} - Largo.flac"))
            .Should().Be(0);
    }

    [Fact]
    public void Missing_filename_key_does_not_disqualify_matching_structured_evidence()
    {
        Match(
                Track("Haydn, Joseph", "Piano Trio no. 10 in E flat major", "Hob. XV 10"),
                Candidates("04 - Piano Trio no. 10 Hob XV - 1. Allegro Moderato.flac"))
            .Should().Be(0);
    }

    [Fact]
    public void Explicit_opus_conflict_disqualifies_an_otherwise_similar_candidate()
    {
        var match = CatalogAudioFileCandidateMatcher.FindBestMatch(
            Track("Beethoven, Ludwig van", "Piano Concerto in C major", "15"),
            Candidates("01 - Beethoven - Piano Concerto in C major, op. 36.flac"));

        match.Should().BeNull();
    }

    [Fact]
    public void A_filename_may_be_more_opus_specific_than_the_catalog_without_conflicting()
    {
        Match(
                Track("Chopin, Fryderyk", "Fantasie Impromptu in C sharp minor", "66"),
                Candidates("03 - Chopin - Fantasie Impromptu in C Sharp Minor, Op 66 No.4.flac"))
            .Should().Be(0);
    }

    [Fact]
    public void A_different_explicit_opus_subnumber_still_conflicts()
    {
        CatalogAudioFileCandidateMatcher.FindBestMatch(
                Track("Composer", "Concerto no. 7", "6.7"),
                Candidates("01 - Concerto no. 7, op. 6 no. 8.flac"))
            .Should().BeNull();
    }

    [Fact]
    public void Leading_physical_number_is_not_treated_as_the_catalog_work_number()
    {
        var candidates = Candidates(
            "05 - Symphony no. 4 in C minor.flac",
            "09 - Symphony no. 5 in C minor.flac");

        Match(Track("Composer", "Symphony no. 5 in C minor"), candidates).Should().Be(1);
    }

    [Fact]
    public void Missing_catalog_details_or_generic_overlap_do_not_force_a_match()
    {
        CatalogAudioFileCandidateMatcher.FindBestMatch(
                Track(null, "Concerto"),
                Candidates("01 - Concerto - Allegro.flac"))
            .Should().BeNull();

        CatalogAudioFileCandidateMatcher.FindBestMatch(
                Track("Bach, J. S.", "Unknown work"),
                Candidates("01 - Bach - Different work.flac"))
            .Should().BeNull();
    }

    [Fact]
    public void Equal_movement_matches_keep_the_existing_physical_order()
    {
        var candidates = Candidates(
            "05 - Vivaldi - Violin Concerto no. 2 - II Largo.flac",
            "06 - Vivaldi - Violin Concerto no. 2 - I Allegro.flac");

        Match(Track("Vivaldi, Antonio", "Violin Concerto no. 2"), candidates).Should().Be(0);
    }

    [Fact]
    public void Matching_is_case_and_diacritic_insensitive()
    {
        Match(
                Track("Händel, Georg Friedrich", "Water Music"),
                Candidates("01 - HANDEL - WATER MUSIC - OVERTURE.flac"))
            .Should().Be(0);
    }

    [Fact]
    public void A_large_disc_can_select_a_late_credible_candidate()
    {
        var candidates = Enumerable.Range(1, 500)
            .Select(index => new CatalogAudioFileCandidate(
                index == 500
                    ? "500 - Debussy - Clair de Lune.flac"
                    : $"{index:D3} - Unrelated work {index}.flac",
                index))
            .ToArray();

        Match(Track("Debussy, Claude", "Clair de Lune"), candidates).Should().Be(499);
    }

    private static int? Match(
        AudioCatalogTrack track,
        IReadOnlyList<CatalogAudioFileCandidate> candidates) =>
        CatalogAudioFileCandidateMatcher.FindBestMatch(track, candidates)?.CandidateIndex;

    private static AudioCatalogTrack Track(string? composer, string title, string? opus = null) =>
        new(1, 1, "Disc", 10, 1, title, "Classical", composer, Opus: opus);

    private static CatalogAudioFileCandidate[] Candidates(params string[] paths) =>
        paths.Select((path, index) => new CatalogAudioFileCandidate(path, index + 1)).ToArray();
}
