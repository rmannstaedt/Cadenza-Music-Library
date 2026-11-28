using Cadenza.Application.Models;
using Cadenza.Domain.Enums;

namespace Cadenza.Application.Services;

// Checks editor drafts against catalog identity, field, and genre rules before they reach persistence.
internal static class CadenzaValidation
{
    // Collects all the draft's actionable validation problems so the editor can report them together.
    public static void Validate(DiscEditorModel disc, GenreCatalogSnapshot catalog)
    {
        var errors = new List<string>();

        Require(disc.Title, "Disc title is required.", errors);
        if (disc.DiscIndex <= 0)
        {
            errors.Add("CD index must be a positive number.");
        }
        MaxLength(disc.Title, CadenzaFieldRules.DiscTitleMaxLength, "Disc title", errors);
        MaxLength(disc.Label, CadenzaFieldRules.DiscLabelMaxLength, "Disc label", errors);
        MaxLength(disc.FiledUnder, CadenzaFieldRules.DiscFiledUnderMaxLength, "Disc filed under", errors);
        ValidateDiscMedia(disc, errors);

        if (disc.Tracks.Count == 0)
        {
            errors.Add("At least one track is required.");
        }

        if (!string.IsNullOrWhiteSpace(disc.Quality)
            && !TryParseDefined(disc.Quality, out DiscQuality _))
        {
            errors.Add("Disc quality is invalid.");
        }

        for (var index = 0; index < disc.Tracks.Count; index++)
        {
            var track = disc.Tracks[index];
            var trackName = $"Track {index + 1}";

            MaxLength(track.Composer, CadenzaFieldRules.TrackComposerMaxLength, $"{trackName} composer", errors);
            MaxLength(track.Opus, CadenzaFieldRules.TrackOpusMaxLength, $"{trackName} opus", errors);
            Require(track.Title, $"{trackName} title is required.", errors);
            MaxLength(track.Title, CadenzaFieldRules.TrackTitleMaxLength, $"{trackName} title", errors);
            MaxLength(track.Conductor, CadenzaFieldRules.TrackConductorMaxLength, $"{trackName} conductor", errors);
            MaxLength(track.Orchestra, CadenzaFieldRules.TrackOrchestraMaxLength, $"{trackName} orchestra", errors);
            MaxLength(track.PerformedBy, CadenzaFieldRules.TrackPerformedByMaxLength, $"{trackName} performed by", errors);
            var parsedGenre = catalog.Resolve(track.Genre);
            var hasValidGenre = CadenzaFieldRules.IsUserSelectableTrackGenre(parsedGenre, catalog);

            if (string.IsNullOrWhiteSpace(track.Composer)
                && string.IsNullOrWhiteSpace(track.PerformedBy)
                && !CadenzaFieldRules.CanOmitComposerOrPerformer(parsedGenre, catalog))
            {
                errors.Add($"{trackName} composer or performed by is required.");
            }

            if (!hasValidGenre)
            {
                errors.Add($"{trackName} genre is required.");
            }
        }

        if (errors.Count > 0)
        {
            throw new CadenzaValidationException(errors);
        }
    }

    private static bool TryParseDefined<TEnum>(string? value, out TEnum result)
        where TEnum : struct, Enum
    {
        return Enum.TryParse(value, ignoreCase: true, out result)
            && Enum.IsDefined(result);
    }

    private static void ValidateDiscMedia(DiscEditorModel disc, ICollection<string> errors)
    {
        DiscMedia media;

        try
        {
            media = EnumDisplay.ToDiscMedia(disc.Media);
        }
        catch
        {
            errors.Add("Disc media is invalid.");
            return;
        }

        if (media == DiscMedia.Unknown)
        {
            errors.Add("Disc media is invalid.");
            return;
        }

        if (!DiscMediaMetadataRules.SupportsAudioFormatMetadata(media))
        {
            return;
        }

        DiscFileFormat fileFormat;

        try
        {
            fileFormat = EnumDisplay.ToDiscFileFormat(disc.FileFormat);
        }
        catch
        {
            errors.Add("Disc file format is invalid.");
            return;
        }

        if (fileFormat == DiscFileFormat.Unknown)
        {
            return;
        }

        MaxLength(disc.FileSampleRate, CadenzaFieldRules.DiscFileMetadataMaxLength, "Disc file sample rate", errors);
        MaxLength(disc.FileBitDepth, CadenzaFieldRules.DiscFileMetadataMaxLength, "Disc file bit depth", errors);
        MaxLength(disc.FileCodec, CadenzaFieldRules.DiscFileMetadataMaxLength, "Disc file codec", errors);
        MaxLength(disc.FileBitRate, CadenzaFieldRules.DiscFileMetadataMaxLength, "Disc file bit rate", errors);

        if (!CadenzaFieldRules.IsAllowedFileSampleRate(disc.FileSampleRate))
        {
            errors.Add("Disc file sample rate is invalid.");
        }

        if (fileFormat == DiscFileFormat.Lossless
            && !CadenzaFieldRules.IsAllowedFileBitDepth(disc.FileBitDepth))
        {
            errors.Add("Disc file bit depth is invalid.");
        }

        if (fileFormat == DiscFileFormat.Lossy
            && !CadenzaFieldRules.IsAllowedFileCodec(disc.FileCodec))
        {
            errors.Add("Disc file codec is invalid.");
        }

        if (fileFormat == DiscFileFormat.Lossy
            && !CadenzaFieldRules.IsAllowedFileBitRate(disc.FileBitRate))
        {
            errors.Add("Disc file bit rate is invalid.");
        }
    }

    private static void Require(string? value, string message, ICollection<string> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            errors.Add(message);
        }
    }

    private static void MaxLength(string? value, int maxLength, string displayName, ICollection<string> errors)
    {
        if (value?.Length > maxLength)
        {
            errors.Add($"{displayName} must be {maxLength} characters or fewer.");
        }
    }
}
