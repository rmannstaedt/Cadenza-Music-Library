using MusicLibrary.Application.Models;
using MusicLibrary.Domain.Enums;

namespace MusicLibrary.Application.Services;

internal static class MusicLibraryValidation
{
    public static void Validate(DiscEditorModel disc)
    {
        var errors = new List<string>();

        Require(disc.Title, "Disc title is required.", errors);
        if (disc.DiscIndex <= 0)
        {
            errors.Add("CD index must be a positive number.");
        }
        MaxLength(disc.Title, MusicLibraryFieldRules.DiscTitleMaxLength, "Disc title", errors);
        MaxLength(disc.Label, MusicLibraryFieldRules.DiscLabelMaxLength, "Disc label", errors);
        MaxLength(disc.FiledUnder, MusicLibraryFieldRules.DiscFiledUnderMaxLength, "Disc filed under", errors);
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

            MaxLength(track.Composer, MusicLibraryFieldRules.TrackComposerMaxLength, $"{trackName} composer", errors);
            MaxLength(track.Opus, MusicLibraryFieldRules.TrackOpusMaxLength, $"{trackName} opus", errors);
            Require(track.Title, $"{trackName} title is required.", errors);
            MaxLength(track.Title, MusicLibraryFieldRules.TrackTitleMaxLength, $"{trackName} title", errors);
            MaxLength(track.Conductor, MusicLibraryFieldRules.TrackConductorMaxLength, $"{trackName} conductor", errors);
            MaxLength(track.Orchestra, MusicLibraryFieldRules.TrackOrchestraMaxLength, $"{trackName} orchestra", errors);
            MaxLength(track.PerformedBy, MusicLibraryFieldRules.TrackPerformedByMaxLength, $"{trackName} performed by", errors);
            var hasValidGenre = EnumDisplay.TryParseTrackGenre(track.Genre, out var parsedGenre)
                && MusicLibraryFieldRules.IsUserSelectableTrackGenre(parsedGenre);

            if (string.IsNullOrWhiteSpace(track.Composer)
                && string.IsNullOrWhiteSpace(track.PerformedBy)
                && !MusicLibraryFieldRules.CanOmitComposerOrPerformer(parsedGenre))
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
            throw new MusicLibraryValidationException(errors);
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

        if (media != DiscMedia.File)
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
            errors.Add("Disc file format is required.");
        }

        MaxLength(disc.FileSampleRate, MusicLibraryFieldRules.DiscFileMetadataMaxLength, "Disc file sample rate", errors);
        MaxLength(disc.FileBitDepth, MusicLibraryFieldRules.DiscFileMetadataMaxLength, "Disc file bit depth", errors);
        MaxLength(disc.FileCodec, MusicLibraryFieldRules.DiscFileMetadataMaxLength, "Disc file codec", errors);
        MaxLength(disc.FileBitRate, MusicLibraryFieldRules.DiscFileMetadataMaxLength, "Disc file bit rate", errors);

        if (!MusicLibraryFieldRules.IsAllowedFileSampleRate(disc.FileSampleRate))
        {
            errors.Add("Disc file sample rate is invalid.");
        }

        if (fileFormat == DiscFileFormat.Lossless
            && !MusicLibraryFieldRules.IsAllowedFileBitDepth(disc.FileBitDepth))
        {
            errors.Add("Disc file bit depth is invalid.");
        }

        if (fileFormat == DiscFileFormat.Lossy
            && !MusicLibraryFieldRules.IsAllowedFileCodec(disc.FileCodec))
        {
            errors.Add("Disc file codec is invalid.");
        }

        if (fileFormat == DiscFileFormat.Lossy
            && !MusicLibraryFieldRules.IsAllowedFileBitRate(disc.FileBitRate))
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
