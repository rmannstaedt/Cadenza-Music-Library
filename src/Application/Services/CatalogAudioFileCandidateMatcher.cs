using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Services;

// Keeps physical path and track-prefix evidence for comparison with a catalog track.
public sealed record CatalogAudioFileCandidate(
    string RelativeFilePath,
    int? PhysicalTrackIndex);

// Returns the position and confidence score within the caller's candidate order.
public sealed record CatalogAudioFileCandidateMatch(
    int CandidateIndex,
    int Score);

// Compares catalog text and filename evidence for playback, editor navigation, and tier confidence.
public static class CatalogAudioFileCandidateMatcher
{
    private const double ApproximateTokenThreshold = 0.68;
    private const string CatalogValuePattern = @"(?:[0-9]+[A-Za-z]?|[IVXLCDM]+)";
    private const string CatalogLabeledSecondaryPattern =
        @"\s+(?:nos?|nrs?|numbers?)\s*\.?\s*(?<secondary>" + CatalogValuePattern
        + @")(?:-(?<secondaryEnd>" + CatalogValuePattern + @"))?";
    private const string CatalogSecondaryPattern =
        @"(?:(?:[.,_:/-](?<secondary>" + CatalogValuePattern
        + @"))|(?:" + CatalogLabeledSecondaryPattern + @"))?";

    private static readonly ConcurrentDictionary<string, Regex> CandidateCatalogNumberPatterns =
        new(StringComparer.Ordinal);

    private static readonly Regex CatalogOpusWithSchemePattern = new(
        @"^\s*(?<scheme>\p{L}+)\s*\.?\s*(?<primary>" + CatalogValuePattern + ")"
        + CatalogSecondaryPattern
        + @"(?:\s.*)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private static readonly Regex CatalogOpusWithoutSchemePattern = new(
        @"^\s*(?<primary>" + CatalogValuePattern + ")"
        + CatalogSecondaryPattern
        + @"\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private static readonly Regex SchemeLessExplicitOpusPattern = new(
        @"(?:^|[^\p{L}\p{Nd}])(?<primary>" + CatalogValuePattern + ")"
        + CatalogLabeledSecondaryPattern,
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private static readonly HashSet<string> GenericTitleTokens = new(StringComparer.Ordinal)
    {
        "a", "an", "and", "aus", "by", "concerto", "concertos", "der", "die", "for",
        "from", "grosso", "in", "major", "minor", "moll", "movement", "mov", "music",
        "no", "nr", "number", "of", "op", "opus", "orchestra", "suite", "suites", "the",
        "to", "und", "with"
    };

    private static readonly HashSet<string> ComposerParticles = new(StringComparer.Ordinal)
    {
        "de", "del", "der", "di", "la", "le", "of", "van", "von"
    };

    // Finds the strongest credible file for one track and retains the caller's ordering on equal scores.
    public static CatalogAudioFileCandidateMatch? FindBestMatch(
        AudioCatalogTrack catalogTrack,
        IReadOnlyList<CatalogAudioFileCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(catalogTrack);
        ArgumentNullException.ThrowIfNull(candidates);

        if (candidates.Count == 0 || string.IsNullOrWhiteSpace(catalogTrack.Title))
        {
            return null;
        }

        return FindBestMatch(catalogTrack, PrepareCandidates(candidates));
    }

    // A tie leaves the clicked file's catalog track unresolved.
    public static AudioCatalogTrack? FindUniqueBestTrack(
        IReadOnlyCollection<AudioCatalogTrack> catalogTracks,
        CatalogAudioFileCandidate file)
    {
        var evidence = PreparedCatalogAudioFileCandidate.Create(file).Evidence;
        var matches = catalogTracks.Where(track => !string.IsNullOrWhiteSpace(track.Title))
            .Select(track => (Track: track, Score: ScoreCandidate(CatalogEvidence.Create(track), evidence)))
            .Where(match => match.Score.HasValue)
            .OrderByDescending(match => match.Score)
            .Take(2)
            .ToArray();
        return matches.Length switch
        {
            1 => matches[0].Track,
            2 when matches[0].Score > matches[1].Score => matches[0].Track,
            _ => null
        };
    }

    // Normalizes candidate filenames once so bulk tier matching can reuse their parsed evidence.
    internal static PreparedCatalogAudioFileCandidate[] PrepareCandidates(
        IReadOnlyList<CatalogAudioFileCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        var prepared = new PreparedCatalogAudioFileCandidate[candidates.Count];
        for (var index = 0; index < candidates.Count; index++)
        {
            prepared[index] = PreparedCatalogAudioFileCandidate.Create(candidates[index]);
        }

        return prepared;
    }

    // Scores prepared candidates and keeps the earliest highest-scoring eligible file.
    internal static CatalogAudioFileCandidateMatch? FindBestMatch(
        AudioCatalogTrack catalogTrack,
        IReadOnlyList<PreparedCatalogAudioFileCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(catalogTrack);
        ArgumentNullException.ThrowIfNull(candidates);

        if (candidates.Count == 0 || string.IsNullOrWhiteSpace(catalogTrack.Title))
        {
            return null;
        }

        var catalog = CatalogEvidence.Create(catalogTrack);
        CatalogAudioFileCandidateMatch? best = null;

        for (var index = 0; index < candidates.Count; index++)
        {
            var score = ScoreCandidate(catalog, candidates[index].Evidence);

            if (!score.HasValue || best is not null && score.Value <= best.Score)
            {
                continue;
            }

            best = new CatalogAudioFileCandidateMatch(index, score.Value);
        }

        return best;
    }

    // Vetoes incompatible work numbers, opus, and keys, then scores text only after the evidence is credible.
    private static int? ScoreCandidate(CatalogEvidence catalog, CandidateEvidence candidate)
    {
        var candidateWorkNumber = FindWorkNumber(
            candidate,
            catalog.WorkNumberAnchor);
        if (catalog.WorkNumber is not null
            && candidateWorkNumber is not null
            && !string.Equals(catalog.WorkNumber, candidateWorkNumber, StringComparison.Ordinal))
        {
            return null;
        }

        var opusComparison = CompareOpus(catalog.Opus, candidate);
        if (opusComparison == StructuredComparison.Conflict)
        {
            return null;
        }

        var composerMatch = MatchesComposer(catalog.ComposerSurname, candidate.Text.Tokens);
        var titleContains = candidate.Text.Compact.Contains(catalog.Title.Compact, StringComparison.Ordinal);
        var meaningfulMatches = CountMeaningfulTitleMatches(catalog.MeaningfulTitleTokens, candidate.Text.Tokens);
        var meaningfulCoverage = catalog.MeaningfulTitleTokens.Count == 0
            ? 0d
            : (double)meaningfulMatches / catalog.MeaningfulTitleTokens.Count;
        var genericMatches = catalog.Title.Tokens
            .Where(GenericTitleTokens.Contains)
            .Distinct(StringComparer.Ordinal)
            .Count(candidate.Text.TokenSet.Contains);
        var workNumberMatch = catalog.WorkNumber is not null
            && string.Equals(catalog.WorkNumber, candidateWorkNumber, StringComparison.Ordinal);
        var keyComparison = CompareKeys(catalog.Key, candidate.Key);
        if (keyComparison == StructuredComparison.Conflict)
        {
            return null;
        }

        var opusMatch = opusComparison == StructuredComparison.Match;
        var contextualCompoundMatch = HasContextualCompoundMatch(
            catalog.Title.Tokens,
            candidate.Text.Tokens);
        var compoundSuffixMatch = HasApproximateCompoundSuffixMatch(
            catalog.MeaningfulTitleTokens,
            candidate.Text.Tokens);
        var hasMeaningfulTitle = catalog.MeaningfulTitleTokens.Count > 0;
        var strongTitleEvidence = hasMeaningfulTitle && meaningfulCoverage >= 0.6;
        var structuredMatchCount = (workNumberMatch ? 1 : 0)
            + (opusMatch ? 1 : 0)
            + (keyComparison == StructuredComparison.Match ? 1 : 0);
        var exactGenericTitleWithAnchor = titleContains
            && !hasMeaningfulTitle
            && (composerMatch || workNumberMatch || opusMatch || keyComparison == StructuredComparison.Match);
        var credible = titleContains && hasMeaningfulTitle
            || exactGenericTitleWithAnchor
            || opusMatch && (strongTitleEvidence || workNumberMatch || genericMatches >= 2)
            || workNumberMatch && (strongTitleEvidence || genericMatches >= 2)
            || composerMatch && strongTitleEvidence
            || strongTitleEvidence && (keyComparison == StructuredComparison.Match || genericMatches > 0)
            || compoundSuffixMatch && structuredMatchCount >= 2
            || contextualCompoundMatch
                && keyComparison == StructuredComparison.Match
                && genericMatches >= 2;

        if (!credible)
        {
            return null;
        }

        var score = meaningfulMatches * 20 + genericMatches * 2;
        score += titleContains ? 45 : 0;
        score += composerMatch ? 24 : 0;
        score += workNumberMatch ? 35 : 0;
        score += opusMatch ? 40 : 0;
        score += keyComparison == StructuredComparison.Match ? 16 : 0;
        score += contextualCompoundMatch ? 8 : 0;
        score += compoundSuffixMatch ? 12 : 0;
        return score;
    }

    // Recognizes a near-matching title suffix inside a longer compound word for use with corroborating evidence.
    private static bool HasApproximateCompoundSuffixMatch(
        IReadOnlyCollection<string> catalogTokens,
        IReadOnlyList<string> candidateTokens) =>
        catalogTokens.Any(catalogToken =>
            catalogToken.Length >= 5
            && candidateTokens.Any(candidateToken =>
                candidateToken.Length > catalogToken.Length
                && CalculateBigramDice(
                    catalogToken,
                    candidateToken[^catalogToken.Length..]) >= ApproximateTokenThreshold));

    // Checks joined adjacent title words so a filename compound can support a structured key match.
    private static bool HasContextualCompoundMatch(
        IReadOnlyList<string> catalogTokens,
        IReadOnlyList<string> candidateTokens)
    {
        for (var index = 0; index < catalogTokens.Count - 1; index++)
        {
            if (GenericTitleTokens.Contains(catalogTokens[index])
                && GenericTitleTokens.Contains(catalogTokens[index + 1]))
            {
                continue;
            }

            var compound = catalogTokens[index] + catalogTokens[index + 1];
            if (compound.Length < 8)
            {
                continue;
            }

            if (candidateTokens.Any(token =>
                    token.Length >= 8
                    && CalculateBigramDice(compound, token) >= 0.4))
            {
                return true;
            }
        }

        return false;
    }

    private static int CountMeaningfulTitleMatches(
        IReadOnlyCollection<string> catalogTokens,
        IReadOnlyList<string> candidateTokens)
    {
        var matches = 0;

        foreach (var catalogToken in catalogTokens)
        {
            if (candidateTokens.Contains(catalogToken, StringComparer.Ordinal))
            {
                matches++;
                continue;
            }

            if (catalogToken.Length >= 5
                && candidateTokens.Any(candidateToken =>
                    candidateToken.Length >= 5
                    && CalculateBigramDice(catalogToken, candidateToken) >= ApproximateTokenThreshold))
            {
                matches++;
            }
        }

        return matches;
    }

    private static bool MatchesComposer(string? catalogSurname, IReadOnlyList<string> candidateTokens)
    {
        if (string.IsNullOrEmpty(catalogSurname))
        {
            return false;
        }

        return candidateTokens.Contains(catalogSurname, StringComparer.Ordinal)
            || catalogSurname.Length >= 5
            && candidateTokens.Any(candidateToken =>
                candidateToken.Length >= 5
                && CalculateBigramDice(catalogSurname, candidateToken) >= 0.8);
    }

    // Treats an explicit incompatible opus as a conflict while keeping missing opus evidence neutral.
    private static StructuredComparison CompareOpus(
        OpusIdentity? catalogOpus,
        CandidateEvidence candidate)
    {
        if (catalogOpus is null)
        {
            return StructuredComparison.Missing;
        }

        var candidateOpus = FindCandidateOpus(candidate, catalogOpus.Scheme);
        if (candidateOpus is null)
        {
            return StructuredComparison.Missing;
        }

        if (!string.Equals(catalogOpus.Primary, candidateOpus.Primary, StringComparison.Ordinal))
        {
            return StructuredComparison.Conflict;
        }

        if (catalogOpus.Secondary is null)
        {
            return StructuredComparison.Match;
        }

        if (candidateOpus.Secondary is null)
        {
            return StructuredComparison.Missing;
        }

        if (catalogOpus.SecondaryEnd is not null)
        {
            return string.Equals(
                    catalogOpus.Secondary,
                    candidateOpus.Secondary,
                    StringComparison.Ordinal)
                && string.Equals(
                    catalogOpus.SecondaryEnd,
                    candidateOpus.SecondaryEnd,
                    StringComparison.Ordinal)
                ? StructuredComparison.Match
                : StructuredComparison.Conflict;
        }

        return CandidateSecondaryContains(candidateOpus, catalogOpus.Secondary)
            ? StructuredComparison.Match
            : StructuredComparison.Conflict;
    }

    // Checks whether an explicit opus subnumber or labeled range contains the requested subnumber.
    private static bool CandidateSecondaryContains(
        OpusIdentity candidateOpus,
        string catalogSecondary)
    {
        if (string.Equals(
                catalogSecondary,
                candidateOpus.Secondary,
                StringComparison.Ordinal))
        {
            return true;
        }

        return candidateOpus.SecondaryEnd is not null
            && int.TryParse(
                candidateOpus.Secondary,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var rangeStart)
            && int.TryParse(
                candidateOpus.SecondaryEnd,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var rangeEnd)
            && int.TryParse(
                catalogSecondary,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var catalogValue)
            && catalogValue >= rangeStart
            && catalogValue <= rangeEnd;
    }

    private static OpusIdentity? FindCandidateOpus(
        CandidateEvidence candidate,
        string catalogScheme) =>
        candidate.FindOpus(catalogScheme);

    // Searches for the catalog's specific opus scheme before considering an allowed default-scheme shorthand.
    private static OpusIdentity? FindStructuredCandidateOpus(
        string value,
        string catalogScheme)
    {
        var pattern = CandidateCatalogNumberPatterns.GetOrAdd(
            catalogScheme,
            CreateCandidateCatalogNumberPattern);
        var match = pattern.Match(value);
        if (match.Success)
        {
            return CreateOpusIdentity(catalogScheme, match);
        }

        match = catalogScheme == "op"
            ? SchemeLessExplicitOpusPattern.Match(value)
            : Match.Empty;
        return match.Success ? CreateOpusIdentity(catalogScheme, match) : null;
    }

    private static Regex CreateCandidateCatalogNumberPattern(string catalogScheme)
    {
        var schemePattern = catalogScheme == "op"
            ? "(?:op|opus)"
            : Regex.Escape(catalogScheme);
        return new Regex(
            @"(?:^|[^\p{L}\p{Nd}])"
            + schemePattern
            + @"\s*\.?\s*(?<primary>"
            + CatalogValuePattern
            + ")"
            + CatalogSecondaryPattern,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    }

    private static OpusIdentity? ParseCatalogOpus(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var match = CatalogOpusWithSchemePattern.Match(value);
        if (match.Success)
        {
            var scheme = match.Groups["scheme"].Value.ToLowerInvariant();
            return CreateOpusIdentity(
                scheme is "op" or "opus" ? "op" : scheme,
                match);
        }

        match = CatalogOpusWithoutSchemePattern.Match(value);
        return match.Success ? CreateOpusIdentity("op", match) : null;
    }

    private static OpusIdentity CreateOpusIdentity(string scheme, Match match)
    {
        var primary = NormalizeCatalogNumberComponent(match.Groups["primary"].Value);
        var secondary = match.Groups["secondary"].Success
            ? NormalizeCatalogNumberComponent(match.Groups["secondary"].Value)
            : null;
        var secondaryEnd = match.Groups["secondaryEnd"].Success
            ? NormalizeCatalogNumberComponent(match.Groups["secondaryEnd"].Value)
            : null;
        return new OpusIdentity(scheme, primary, secondary, secondaryEnd);
    }

    private static string NormalizeCatalogNumberComponent(string value)
    {
        var numericLength = 0;
        while (numericLength < value.Length && char.IsDigit(value[numericLength]))
        {
            numericLength++;
        }

        if (numericLength == 0)
        {
            return value.ToLowerInvariant();
        }

        return NormalizeNumericToken(value[..numericLength])
            + value[numericLength..].ToLowerInvariant();
    }

    // Reads explicit work numbers and permits a bare number only beside an evidenced work-type anchor.
    private static string? FindWorkNumber(
        IReadOnlyList<string> tokens,
        string? bareNumberAnchor = null)
    {
        for (var index = 0; index < tokens.Count - 1; index++)
        {
            if (tokens[index] is not ("no" or "nr" or "number"))
            {
                continue;
            }

            if (!TryReadWorkNumber(tokens, index + 1, out var number))
            {
                continue;
            }

            return number;
        }

        if (string.IsNullOrEmpty(bareNumberAnchor))
        {
            return null;
        }

        for (var index = 0; index < tokens.Count - 1; index++)
        {
            if (!string.Equals(tokens[index], bareNumberAnchor, StringComparison.Ordinal)
                || !TryReadWorkNumber(tokens, index + 1, out var number))
            {
                continue;
            }

            return number;
        }

        return null;
    }

    private static string? FindWorkNumber(
        CandidateEvidence candidate,
        string? bareNumberAnchor)
    {
        if (candidate.ExplicitWorkNumber is not null)
        {
            return candidate.ExplicitWorkNumber;
        }

        return !string.IsNullOrEmpty(bareNumberAnchor)
            && candidate.WorkNumbersByAnchor.TryGetValue(bareNumberAnchor, out var workNumber)
                ? workNumber
                : null;
    }

    private static IReadOnlyDictionary<string, string> FindWorkNumbersByAnchor(
        IReadOnlyList<string> tokens)
    {
        var workNumbers = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var index = 0; index < tokens.Count - 1; index++)
        {
            if (TryReadWorkNumber(tokens, index + 1, out var workNumber))
            {
                workNumbers.TryAdd(tokens[index], workNumber);
            }
        }

        return workNumbers;
    }

    // Normalizes numeric and letter-first work numbers while keeping nearby key letters out of the suffix.
    private static bool TryReadWorkNumber(
        IReadOnlyList<string> tokens,
        int index,
        out string workNumber)
    {
        workNumber = string.Empty;
        if (index >= tokens.Count)
        {
            return false;
        }

        if (IsNumericToken(tokens[index]))
        {
            workNumber = NormalizeNumericToken(tokens[index]);
            if (index + 1 < tokens.Count
                && IsSingleLetterToken(tokens[index + 1])
                && !IsMusicalKeyAt(tokens, index + 1))
            {
                workNumber += tokens[index + 1];
            }

            return true;
        }

        if (IsSingleLetterToken(tokens[index])
            && index + 1 < tokens.Count
            && IsNumericToken(tokens[index + 1]))
        {
            workNumber = tokens[index] + NormalizeNumericToken(tokens[index + 1]);
            return true;
        }

        return false;
    }

    private static string? FindWorkNumberAnchor(IReadOnlyList<string> tokens)
    {
        for (var index = 1; index < tokens.Count - 1; index++)
        {
            if (tokens[index] is not ("no" or "nr" or "number")
                || !TryReadWorkNumber(tokens, index + 1, out _))
            {
                continue;
            }

            var anchor = tokens[index - 1];
            if (anchor.All(char.IsLetter) && anchor is not ("op" or "opus"))
            {
                return anchor;
            }
        }

        return null;
    }

    // Recognizes supported key spellings and maps German letter conventions to the same identity as English ones.
    private static MusicalKey? FindKey(IReadOnlyList<string> tokens)
    {
        for (var index = 0; index < tokens.Count; index++)
        {
            var letter = tokens[index];
            if (letter.Length != 1 || letter[0] is < 'a' or > 'h')
            {
                continue;
            }

            var accidental = string.Empty;
            var modeIndex = index + 1;
            if (modeIndex < tokens.Count && tokens[modeIndex] is "flat" or "sharp")
            {
                accidental = tokens[modeIndex];
                modeIndex++;
            }

            if (modeIndex >= tokens.Count)
            {
                continue;
            }

            var modeToken = tokens[modeIndex];
            var mode = modeToken switch
            {
                "dur" => "major",
                "moll" => "minor",
                "major" or "minor" => modeToken,
                _ => null
            };

            if (mode is not null)
            {
                if (letter == "h")
                {
                    letter = "b";
                }
                else if (letter == "b"
                    && accidental.Length == 0
                    && modeToken is "dur" or "moll")
                {
                    accidental = "flat";
                }

                return new MusicalKey(letter, accidental, mode);
            }
        }

        return null;
    }

    private static StructuredComparison CompareKeys(MusicalKey? catalog, MusicalKey? candidate)
    {
        if (catalog is null || candidate is null)
        {
            return StructuredComparison.Missing;
        }

        return catalog == candidate
            ? StructuredComparison.Match
            : StructuredComparison.Conflict;
    }

    // Measures overlapping bigrams with multiplicity so near-matches in long tokens can be compared consistently.
    private static double CalculateBigramDice(string left, string right)
    {
        if (string.Equals(left, right, StringComparison.Ordinal))
        {
            return 1;
        }

        if (left.Length < 2 || right.Length < 2)
        {
            return 0;
        }

        var rightBigrams = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var index = 0; index < right.Length - 1; index++)
        {
            var bigram = right.Substring(index, 2);
            rightBigrams[bigram] = rightBigrams.GetValueOrDefault(bigram) + 1;
        }

        var intersection = 0;
        for (var index = 0; index < left.Length - 1; index++)
        {
            var bigram = left.Substring(index, 2);
            if (!rightBigrams.TryGetValue(bigram, out var count) || count == 0)
            {
                continue;
            }

            intersection++;
            rightBigrams[bigram] = count - 1;
        }

        return 2d * intersection / (left.Length + right.Length - 2);
    }

    private static bool IsNumericToken(string token) => token.All(char.IsDigit);

    private static string NormalizeNumericToken(string token)
    {
        var normalized = token.TrimStart('0');
        return normalized.Length == 0 ? "0" : normalized;
    }

    private static bool IsSingleLetterToken(string token) =>
        token.Length == 1 && char.IsLetter(token[0]);

    private static bool IsMusicalKeyAt(IReadOnlyList<string> tokens, int letterIndex)
    {
        var modeIndex = letterIndex + 1;
        if (modeIndex < tokens.Count && tokens[modeIndex] is "flat" or "sharp")
        {
            modeIndex++;
        }

        return modeIndex < tokens.Count
            && tokens[modeIndex] is "dur" or "moll" or "major" or "minor";
    }

    private static string? ExtractComposerSurname(string? composer)
    {
        if (string.IsNullOrWhiteSpace(composer))
        {
            return null;
        }

        var commaIndex = composer.IndexOf(',');
        var surnameText = commaIndex >= 0 ? composer[..commaIndex] : composer;
        var tokens = NormalizedText.Create(surnameText).Tokens
            .Where(token => token.Length > 1 && !ComposerParticles.Contains(token))
            .ToArray();

        if (tokens.Length > 0)
        {
            return commaIndex >= 0 ? tokens[0] : tokens[^1];
        }

        tokens = NormalizedText.Create(composer).Tokens
            .Where(token => token.Length > 1 && !ComposerParticles.Contains(token))
            .ToArray();
        return tokens.LastOrDefault();
    }

    // Captures the structured and textual evidence computed once for the track being scored.
    private sealed record CatalogEvidence(
        NormalizedText Title,
        IReadOnlyCollection<string> MeaningfulTitleTokens,
        string? ComposerSurname,
        string? WorkNumber,
        string? WorkNumberAnchor,
        OpusIdentity? Opus,
        MusicalKey? Key)
    {
        // Separates meaningful title terms from generic words before extracting work, key, and composer evidence.
        public static CatalogEvidence Create(AudioCatalogTrack track)
        {
            var title = NormalizedText.Create(track.Title);
            return new CatalogEvidence(
                title,
                title.Tokens
                    .Where(token => token.Length > 1 && !GenericTitleTokens.Contains(token) && !IsNumericToken(token))
                    .Distinct(StringComparer.Ordinal)
                    .ToArray(),
                ExtractComposerSurname(track.Composer),
                FindWorkNumber(title.Tokens),
                FindWorkNumberAnchor(title.Tokens),
                ParseCatalogOpus(track.Opus),
                FindKey(title.Tokens));
        }
    }

    // Wraps normalized file evidence so repeated track comparisons can reuse one preparation.
    internal sealed class PreparedCatalogAudioFileCandidate
    {
        private PreparedCatalogAudioFileCandidate(CandidateEvidence evidence)
        {
            Evidence = evidence;
        }

        internal CandidateEvidence Evidence { get; }

        internal static PreparedCatalogAudioFileCandidate Create(
            CatalogAudioFileCandidate candidate) =>
            new(CandidateEvidence.Create(candidate));
    }

    // Keeps both tokenized and source text because structured opus parsing depends on original punctuation.
    internal sealed class CandidateEvidence
    {
        private readonly ConcurrentDictionary<string, OpusLookupResult> opusByScheme =
            new(StringComparer.Ordinal);

        private CandidateEvidence(
            NormalizedText text,
            string sourceText,
            MusicalKey? key,
            string? explicitWorkNumber,
            IReadOnlyDictionary<string, string> workNumbersByAnchor)
        {
            Text = text;
            SourceText = sourceText;
            Key = key;
            ExplicitWorkNumber = explicitWorkNumber;
            WorkNumbersByAnchor = workNumbersByAnchor;
        }

        internal NormalizedText Text { get; }

        internal string SourceText { get; }

        internal MusicalKey? Key { get; }

        internal string? ExplicitWorkNumber { get; }

        internal IReadOnlyDictionary<string, string> WorkNumbersByAnchor { get; }

        // Separates the physical prefix from musical text before deriving normalized title and work evidence.
        public static CandidateEvidence Create(CatalogAudioFileCandidate candidate)
        {
            var stem = Path.GetFileNameWithoutExtension(candidate.RelativeFilePath);
            var sourceText = StripLeadingPhysicalTrackNumber(stem, candidate.PhysicalTrackIndex);
            var text = NormalizedText.Create(sourceText);
            return new CandidateEvidence(
                text,
                sourceText,
                FindKey(text.Tokens),
                FindWorkNumber(text.Tokens),
                FindWorkNumbersByAnchor(text.Tokens));
        }

        // Caches both matches and misses per opus scheme for repeated comparisons against the same file.
        internal OpusIdentity? FindOpus(string catalogScheme) =>
            opusByScheme.GetOrAdd(
                catalogScheme,
                scheme => new OpusLookupResult(
                    FindStructuredCandidateOpus(SourceText, scheme))).Value;

        // Consumes separators after the observed physical number while preserving digits that belong to a title.
        private static string StripLeadingPhysicalTrackNumber(string value, int? physicalTrackIndex)
        {
            var index = 0;
            while (index < value.Length && char.IsWhiteSpace(value[index]))
            {
                index++;
            }

            var numberStart = index;
            while (index < value.Length && char.IsDigit(value[index]))
            {
                index++;
            }

            if (index == numberStart
                || !int.TryParse(value[numberStart..index], out var parsedNumber)
                || physicalTrackIndex.HasValue && parsedNumber != physicalTrackIndex.Value)
            {
                return value;
            }

            while (index < value.Length && !char.IsLetterOrDigit(value[index]))
            {
                index++;
            }

            return index < value.Length ? value[index..] : value;
        }

        // Represents a cached opus lookup, including a lookup that found no structured evidence.
        private sealed record OpusLookupResult(OpusIdentity? Value);
    }

    // Stores token, membership, and compact forms used by the matcher's different text checks.
    internal sealed record NormalizedText(
        IReadOnlyList<string> Tokens,
        HashSet<string> TokenSet,
        string Compact)
    {
        // Folds case and accents, then builds tokenized and compact forms for exact and approximate matching.
        public static NormalizedText Create(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return new NormalizedText([], new HashSet<string>(StringComparer.Ordinal), string.Empty);
            }

            var folded = FoldDiacritics(value);
            var tokens = new List<string>();
            var current = new StringBuilder();
            CharacterKind previousKind = CharacterKind.None;

            foreach (var character in folded)
            {
                var kind = char.IsLetter(character)
                    ? CharacterKind.Letter
                    : char.IsDigit(character)
                        ? CharacterKind.Digit
                        : CharacterKind.None;

                if (kind == CharacterKind.None)
                {
                    AddCurrentToken(tokens, current);
                    previousKind = CharacterKind.None;
                    continue;
                }

                if (previousKind != CharacterKind.None && previousKind != kind)
                {
                    AddCurrentToken(tokens, current);
                }

                current.Append(char.ToLowerInvariant(character));
                previousKind = kind;
            }

            AddCurrentToken(tokens, current);
            return new NormalizedText(
                tokens,
                tokens.ToHashSet(StringComparer.Ordinal),
                string.Concat(tokens));
        }

        private static string FoldDiacritics(string value)
        {
            var decomposed = value.Normalize(NormalizationForm.FormD);
            var result = new StringBuilder(decomposed.Length);

            foreach (var character in decomposed)
            {
                var category = CharUnicodeInfo.GetUnicodeCategory(character);
                if (category is UnicodeCategory.NonSpacingMark
                    or UnicodeCategory.SpacingCombiningMark
                    or UnicodeCategory.EnclosingMark)
                {
                    continue;
                }

                result.Append(character switch
                {
                    'ß' => "ss",
                    'Æ' or 'æ' => "ae",
                    'Œ' or 'œ' => "oe",
                    'Ø' or 'ø' => "o",
                    'Ł' or 'ł' => "l",
                    _ => character.ToString()
                });
            }

            return result.ToString().Normalize(NormalizationForm.FormC);
        }

        private static void AddCurrentToken(List<string> tokens, StringBuilder current)
        {
            if (current.Length == 0)
            {
                return;
            }

            tokens.Add(current.ToString());
            current.Clear();
        }
    }

    // Represents the scheme, primary value, and optional subnumber or range of a structured opus.
    internal sealed record OpusIdentity(
        string Scheme,
        string Primary,
        string? Secondary,
        string? SecondaryEnd);

    // Makes equivalent key spellings comparable as a letter, accidental, and mode.
    internal sealed record MusicalKey(string Letter, string Accidental, string Mode);

    // Distinguishes missing structured evidence from an explicit match or conflict.
    private enum StructuredComparison
    {
        Missing,
        Match,
        Conflict
    }

    // Tracks letter and digit runs so adjacent catalog-number components form the intended tokens.
    private enum CharacterKind
    {
        None,
        Letter,
        Digit
    }
}
