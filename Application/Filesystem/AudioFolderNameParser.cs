using System.Globalization;
using System.Text.RegularExpressions;

namespace MusicLibrary.Application.Filesystem;

/// <summary>
/// Parses only the anchored catalog tokens approved for audio-folder identity.
/// Root policy decides whether the historical parenthetical form is eligible.
/// </summary>
public sealed class AudioFolderNameParser
{
    private static readonly Regex LeadingPattern = new(
        "^(?<discIndex>[0-9]{4})(?<segment>[a-z]?) (?<title>.+)$",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture);

    private static readonly Regex TrailingHashPattern = new(
        "^(?<title>.+) #(?<discIndex>[0-9]{4})(?<segment>[a-z]?)$",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture);

    private static readonly Regex LegacyParentheticalPattern = new(
        "^(?<title>.+) \\((?<discIndex>[0-9]{4})(?<segment>[a-z]?)\\)$",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture);

    private static readonly Regex EmbeddedHashTokenPattern = new(
        " #[0-9]{4}[a-z]?(?: |$)",
        RegexOptions.CultureInvariant);

    public AudioFolderIdentityParseResult Parse(
        string? folderName,
        bool allowLegacyParenthetical = false)
    {
        if (string.IsNullOrEmpty(folderName)
            || folderName.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]) >= 0)
        {
            return AudioFolderIdentityParseResult.Unrecognized();
        }

        var matches = new List<PatternMatch>();
        AddMatch(matches, LeadingPattern.Match(folderName), AudioFolderNamingFormat.Leading);
        AddMatch(matches, TrailingHashPattern.Match(folderName), AudioFolderNamingFormat.TrailingHash);

        if (allowLegacyParenthetical)
        {
            AddMatch(
                matches,
                LegacyParentheticalPattern.Match(folderName),
                AudioFolderNamingFormat.LegacyParenthetical);
        }

        if (matches.Count == 0)
        {
            return AudioFolderIdentityParseResult.Unrecognized();
        }

        if (matches.Count > 1 || HasEmbeddedHashIdentity(matches))
        {
            return AudioFolderIdentityParseResult.Ambiguous(
                matches.Where(match => match.Identity is not null)
                    .Select(match => match.Identity!)
                    .ToArray(),
                "The folder name exposes more than one catalog identity token.");
        }

        var match = matches[0];
        if (match.Identity is null)
        {
            return AudioFolderIdentityParseResult.Invalid(match.Error!);
        }

        return AudioFolderIdentityParseResult.Parsed(match.Identity);
    }

    private static void AddMatch(
        ICollection<PatternMatch> matches,
        Match match,
        AudioFolderNamingFormat format)
    {
        if (!match.Success)
        {
            return;
        }

        var title = match.Groups["title"].Value;
        if (string.IsNullOrWhiteSpace(title))
        {
            matches.Add(new PatternMatch(null, "The descriptive folder title is empty."));
            return;
        }

        if (!int.TryParse(
                match.Groups["discIndex"].Value,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var discIndex)
            || discIndex < 1)
        {
            matches.Add(new PatternMatch(null, "Disc index must contain four digits and be greater than zero."));
            return;
        }

        var segmentText = match.Groups["segment"].Value;
        char? segmentSuffix = segmentText.Length == 0 ? null : segmentText[0];
        matches.Add(new PatternMatch(
            new AudioFolderIdentity(discIndex, title, segmentSuffix, format),
            null));
    }

    private static bool HasEmbeddedHashIdentity(IReadOnlyCollection<PatternMatch> matches)
    {
        var trailingMatch = matches.SingleOrDefault(
            match => match.Identity?.Format == AudioFolderNamingFormat.TrailingHash);

        return trailingMatch?.Identity is not null
            && EmbeddedHashTokenPattern.IsMatch(trailingMatch.Identity.Title);
    }

    private sealed record PatternMatch(AudioFolderIdentity? Identity, string? Error);
}
