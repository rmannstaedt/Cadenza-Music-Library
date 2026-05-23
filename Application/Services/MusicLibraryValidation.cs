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
        MaxLength(disc.Title, 256, "Disc title", errors);
        MaxLength(disc.Label, 256, "Disc label", errors);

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

            MaxLength(track.Composer, 256, $"{trackName} composer", errors);
            MaxLength(track.Opus, 128, $"{trackName} opus", errors);
            Require(track.Title, $"{trackName} title is required.", errors);
            MaxLength(track.Title, 256, $"{trackName} title", errors);
            MaxLength(track.Conductor, 256, $"{trackName} conductor", errors);
            MaxLength(track.Orchestra, 256, $"{trackName} orchestra", errors);
            MaxLength(track.FiledUnder, 256, $"{trackName} filed under", errors);
            MaxLength(track.PerformedBy, 1024, $"{trackName} performed by", errors);
            var hasValidGenre = EnumDisplay.TryParseTrackGenre(track.Genre, out var parsedGenre)
                && parsedGenre != TrackGenre.Unknown;

            if (string.IsNullOrWhiteSpace(track.Composer)
                && string.IsNullOrWhiteSpace(track.PerformedBy)
                && parsedGenre != TrackGenre.SoundsOther)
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
