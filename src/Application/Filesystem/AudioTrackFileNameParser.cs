using System.Globalization;
using System.Text.RegularExpressions;

namespace Cadenza.Application.Filesystem;

// Extracts physical track numbers from supported filenames for scans and filename matching.
public sealed class AudioTrackFileNameParser
{
    private static readonly Regex TrackPattern = new(
        "^(?<trackIndex>[0-9]{2,}) - .+\\.flac$",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.IgnoreCase);

    // Reads the anchored numeric prefix using invariant parsing so physical order is stable across locales.
    public bool TryParseTrackIndex(string? fileName, out int trackIndex)
    {
        trackIndex = default;

        if (string.IsNullOrWhiteSpace(fileName))
        {
            return false;
        }

        var match = TrackPattern.Match(fileName);
        return match.Success
            && int.TryParse(
                match.Groups["trackIndex"].Value,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out trackIndex)
            && trackIndex > 0;
    }
}
