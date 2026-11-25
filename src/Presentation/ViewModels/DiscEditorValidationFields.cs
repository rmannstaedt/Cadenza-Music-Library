namespace Cadenza.Presentation.ViewModels;

// Maps Application validation messages to the editor fields that should be highlighted.
internal static class DiscEditorValidationFields
{
    public const string DiscTitle = "DiscTitle";
    public const string DiscIndex = "DiscIndex";
    public const string DiscMedia = "DiscMedia";
    public const string DiscLabel = "DiscLabel";
    public const string DiscQuality = "DiscQuality";
    public const string DiscFiledUnder = "DiscFiledUnder";
    public const string DiscFileFormat = "DiscFileFormat";
    public const string DiscFileSampleRate = "DiscFileSampleRate";
    public const string DiscFileBitDepth = "DiscFileBitDepth";
    public const string DiscFileCodec = "DiscFileCodec";
    public const string DiscFileBitRate = "DiscFileBitRate";
    public const string TrackGenre = "TrackGenre";
    public const string TrackComposer = "TrackComposer";
    public const string TrackTitle = "TrackTitle";
    public const string TrackOpus = "TrackOpus";
    public const string TrackConductor = "TrackConductor";
    public const string TrackOrchestra = "TrackOrchestra";
    public const string TrackPerformedBy = "TrackPerformedBy";

    // Collects unique UI field keys from the rules reported by a failed save.
    public static HashSet<string> FromErrors(IEnumerable<string> errors)
    {
        return errors
            .SelectMany(GetValidationFields)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static IEnumerable<string> GetValidationFields(string error)
    {
        if (error.StartsWith("Disc title", StringComparison.OrdinalIgnoreCase))
        {
            yield return DiscTitle;
        }

        if (error.StartsWith("Disc media", StringComparison.OrdinalIgnoreCase))
        {
            yield return DiscMedia;
        }

        if (error.StartsWith("Disc label", StringComparison.OrdinalIgnoreCase))
        {
            yield return DiscLabel;
        }

        if (error.StartsWith("Disc quality", StringComparison.OrdinalIgnoreCase))
        {
            yield return DiscQuality;
        }

        if (error.StartsWith("Disc filed under", StringComparison.OrdinalIgnoreCase))
        {
            yield return DiscFiledUnder;
        }

        if (error.StartsWith("Disc file format", StringComparison.OrdinalIgnoreCase))
        {
            yield return DiscFileFormat;
        }

        if (error.StartsWith("Disc file sample rate", StringComparison.OrdinalIgnoreCase))
        {
            yield return DiscFileSampleRate;
        }

        if (error.StartsWith("Disc file bit depth", StringComparison.OrdinalIgnoreCase))
        {
            yield return DiscFileBitDepth;
        }

        if (error.StartsWith("Disc file codec", StringComparison.OrdinalIgnoreCase))
        {
            yield return DiscFileCodec;
        }

        if (error.StartsWith("Disc file bit rate", StringComparison.OrdinalIgnoreCase))
        {
            yield return DiscFileBitRate;
        }

        if (error.Contains("CD index", StringComparison.OrdinalIgnoreCase)
            || error.Contains("Disc id", StringComparison.OrdinalIgnoreCase))
        {
            yield return DiscIndex;
        }

        if (!error.StartsWith("Track ", StringComparison.OrdinalIgnoreCase))
        {
            yield break;
        }

        if (error.Contains("composer or performed by", StringComparison.OrdinalIgnoreCase))
        {
            yield return TrackComposer;
            yield return TrackPerformedBy;
            yield break;
        }

        if (error.Contains("genre", StringComparison.OrdinalIgnoreCase))
        {
            yield return TrackGenre;
        }

        if (error.Contains("composer", StringComparison.OrdinalIgnoreCase))
        {
            yield return TrackComposer;
        }

        if (error.Contains("title", StringComparison.OrdinalIgnoreCase))
        {
            yield return TrackTitle;
        }

        if (error.Contains("opus", StringComparison.OrdinalIgnoreCase))
        {
            yield return TrackOpus;
        }

        if (error.Contains("conductor", StringComparison.OrdinalIgnoreCase))
        {
            yield return TrackConductor;
        }

        if (error.Contains("orchestra", StringComparison.OrdinalIgnoreCase))
        {
            yield return TrackOrchestra;
        }

        if (error.Contains("performed by", StringComparison.OrdinalIgnoreCase))
        {
            yield return TrackPerformedBy;
        }
    }
}
