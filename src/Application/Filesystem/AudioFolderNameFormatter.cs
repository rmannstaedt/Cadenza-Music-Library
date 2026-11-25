using System.Globalization;

namespace Cadenza.Application.Filesystem;

// Converts a parsed disc identity into the requested folder name for a preview or reverse plan.
/// <summary>
/// Formats the two approved folder-name forms.
/// </summary>
public sealed class AudioFolderNameFormatter
{
    // Preserves the catalog number, title, and segment while applying the requested naming convention.
    public string Format(
        AudioFolderIdentity identity,
        AudioFolderTransformationTarget target)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ValidateIdentity(identity);

        var token = identity.DiscIndex.ToString("D4", CultureInfo.InvariantCulture)
            + identity.SegmentSuffix;

        return target switch
        {
            AudioFolderTransformationTarget.TrailingHash => $"{identity.Title} #{token}",
            AudioFolderTransformationTarget.Leading => $"{token} {identity.Title}",
            _ => throw new ArgumentOutOfRangeException(nameof(target), target, null)
        };
    }

    private static void ValidateIdentity(AudioFolderIdentity identity)
    {
        if (identity.DiscIndex is < 1 or > 9999)
        {
            throw new ArgumentOutOfRangeException(
                nameof(identity),
                "Disc index must fit the approved four-digit folder token.");
        }

        if (string.IsNullOrWhiteSpace(identity.Title))
        {
            throw new ArgumentException("A non-empty descriptive folder title is required.", nameof(identity));
        }

        if (identity.Title.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]) >= 0)
        {
            throw new ArgumentException("The descriptive title must be a leaf folder name.", nameof(identity));
        }

        if (identity.SegmentSuffix is { } suffix && (suffix < 'a' || suffix > 'z'))
        {
            throw new ArgumentException("Segment suffix must be a lowercase ASCII letter.", nameof(identity));
        }
    }
}
