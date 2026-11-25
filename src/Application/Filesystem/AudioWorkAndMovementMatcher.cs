using System.Text.RegularExpressions;

namespace Cadenza.Application.Filesystem;

// Matches paths reorganized within one disc folder using exact work and performer evidence.
public static class AudioWorkAndMovementMatcher
{
    private static readonly AudioTrackFileNameParser TrackFileNameParser = new();
    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.CultureInvariant);
    private static readonly Regex HyphenSpacing = new(@"\s*-\s*", RegexOptions.CultureInvariant);
    private static readonly Regex MinorKeyAbbreviation = new(
        @"\b(?i:in) ([A-Ga-g])m\b", RegexOptions.CultureInvariant);
    private static readonly Regex InstrumentationAbbreviation = new(
        @"\bfor vn\s*&\s*orch\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // Requires a unique compatible destination for every missing file before old paths can be cleared.
    public static bool HaveCompleteMatch(
        IReadOnlyCollection<string> missingPaths,
        IReadOnlyCollection<string> knownPaths)
    {
        if (missingPaths.Count == 0 || missingPaths.Count > knownPaths.Count)
        {
            return false;
        }

        var knownByWorkAndMovement = knownPaths.Select(Parse)
            .OfType<FileEvidence>()
            .ToLookup(file => file.WorkAndMovement, StringComparer.OrdinalIgnoreCase);
        var usedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var missingPath in missingPaths)
        {
            if (Parse(missingPath) is not { } missing)
            {
                return false;
            }

            var candidates = knownByWorkAndMovement[missing.WorkAndMovement]
                .Where(file => HaveCompatibleCredits(file.Performers, missing.Performers))
                .Take(2)
                .ToArray();
            if (candidates.Length != 1 || !usedPaths.Add(candidates[0].RelativePath))
            {
                return false;
            }
        }

        return true;
    }

    // Extracts the work, movement, and performer evidence while tolerating a small set of known filename variants.
    private static FileEvidence? Parse(string relativePath)
    {
        var fileName = Path.GetFileName(relativePath);
        if (!TrackFileNameParser.TryParseTrackIndex(fileName, out _))
        {
            return null;
        }

        var stem = Path.GetFileNameWithoutExtension(fileName);
        var titleStart = stem.IndexOf(" - ", StringComparison.Ordinal) + 3;
        var creditStart = stem.IndexOf(';', titleStart);
        if (creditStart < 0)
        {
            return null;
        }

        var workAndMovement = NormalizeWhitespace(stem[titleStart..creditStart]);
        var performers = NormalizeWhitespace(stem[(creditStart + 1)..]);
        if (workAndMovement.Length == 0 || performers.Length == 0)
        {
            return null;
        }

        workAndMovement = MinorKeyAbbreviation.Replace(workAndMovement, "in $1 minor");
        workAndMovement = InstrumentationAbbreviation.Replace(workAndMovement, "for Violin & Orchestra");
        workAndMovement = HyphenSpacing.Replace(workAndMovement, "-");
        return new FileEvidence(relativePath, workAndMovement, performers);
    }

    private static string NormalizeWhitespace(string text) => Whitespace.Replace(text.Trim(), " ");

    private static bool HaveCompatibleCredits(string first, string second) =>
        string.Equals(first, second, StringComparison.OrdinalIgnoreCase)
        || first.StartsWith(second + " & ", StringComparison.OrdinalIgnoreCase)
        || second.StartsWith(first + " & ", StringComparison.OrdinalIgnoreCase);

    // Keeps the normalized evidence and the destination path used to check one-to-one matching.
    private sealed record FileEvidence(string RelativePath, string WorkAndMovement, string Performers);
}
