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

        if (!string.IsNullOrWhiteSpace(disc.Quality)
            && !Enum.TryParse<DiscQuality>(disc.Quality, ignoreCase: true, out _))
        {
            errors.Add("Disc quality is invalid.");
        }

        for (var index = 0; index < disc.Tracks.Count; index++)
        {
            var track = disc.Tracks[index];
            var trackName = $"Track {index + 1}";

            MaxLength(track.Composer, 256, $"{trackName} composer", errors);
            MaxLength(track.Opus, 128, $"{trackName} opus", errors);
            MaxLength(track.Title, 256, $"{trackName} title", errors);
            MaxLength(track.Conductor, 256, $"{trackName} conductor", errors);
            MaxLength(track.Orchestra, 256, $"{trackName} orchestra", errors);
            MaxLength(track.Artist, 512, $"{trackName} artist", errors);
            MaxLength(track.FiledUnder, 256, $"{trackName} filed under", errors);
            MaxLength(track.PerformedBy, 1024, $"{trackName} performed by", errors);

            if (!Enum.TryParse<TrackGenre>(track.Genre, ignoreCase: true, out var parsedGenre)
                || parsedGenre == TrackGenre.Unknown)
            {
                errors.Add($"{trackName} genre is required.");
            }
        }

        if (errors.Count > 0)
        {
            throw new MusicLibraryValidationException(errors);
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
