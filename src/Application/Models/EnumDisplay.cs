using Cadenza.Domain.Enums;

namespace Cadenza.Application.Models;

// Maps stored enum values to stable catalog labels and parses the spellings accepted by imports and editors.
public static class EnumDisplay
{
    private static readonly TrackGenre[] UserSelectableTrackGenreValues =
    [
        TrackGenre.Baroque,
        TrackGenre.Christmas,
        TrackGenre.Classical,
        TrackGenre.ClassicCompilations,
        TrackGenre.Ethnic,
        TrackGenre.Folk,
        TrackGenre.Gregorian,
        TrackGenre.HeavyMetal,
        TrackGenre.JazzNeo,
        TrackGenre.Modern,
        TrackGenre.Compilations,
        TrackGenre.MusicalPlays,
        TrackGenre.Neoclassical,
        TrackGenre.NewAge,
        TrackGenre.Russian,
        TrackGenre.SingerSongwriter,
        TrackGenre.SoundsOther,
        TrackGenre.Techno
    ];

    public static IReadOnlyCollection<TrackGenre> UserSelectableTrackGenres => UserSelectableTrackGenreValues;

    // Displays an unrated disc with a blank quality field.
    public static string FromDiscQuality(DiscQuality quality)
    {
        return quality == DiscQuality.Unknown ? string.Empty : quality.ToString();
    }

    // Applies the catalog's established media labels and leaves unknown media blank.
    public static string FromDiscMedia(DiscMedia media)
    {
        return media switch
        {
            DiscMedia.Unknown => string.Empty,
            DiscMedia.BluRay => "blu-ray",
            DiscMedia.File => "file",
            _ => media.ToString()
        };
    }

    // Leaves the displayed format blank when the disc has no known file format.
    public static string FromDiscFileFormat(DiscFileFormat format)
    {
        return format == DiscFileFormat.Unknown ? string.Empty : format.ToString();
    }

    // Produces the stable genre spelling shared by navigation, import, and display.
    public static string FromTrackGenre(TrackGenre genre)
    {
        return genre switch
        {
            TrackGenre.Unknown => string.Empty,
            TrackGenre.Compilations => "Modern Compilations",
            TrackGenre.HeavyMetal => "Heavy Metal",
            TrackGenre.JazzNeo => "Jazz & Neo",
            TrackGenre.MusicalPlays => "Musical & Plays",
            TrackGenre.NewAge => "New Age",
            TrackGenre.SingerSongwriter => "Singer-Songwriter",
            TrackGenre.SoundsOther => "Sounds & Other",
            TrackGenre.ClassicCompilations => "Classical Compilations",
            _ => genre.ToString()
        };
    }

    // Supplies the curated genre list used by editor choices.
    public static IReadOnlyCollection<string> TrackGenreDisplayNames()
    {
        return UserSelectableTrackGenreValues
            .Select(FromTrackGenre)
            .ToArray();
    }

    // Parses a quality field while preserving a blank as unknown.
    public static DiscQuality ToDiscQuality(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? DiscQuality.Unknown
            : Enum.Parse<DiscQuality>(value, ignoreCase: true);
    }

    // Interprets a blank medium as the default CD and accepts the catalog's Blu-ray label.
    public static DiscMedia ToDiscMedia(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return DiscMedia.CD;
        }

        var trimmedValue = value.Trim();
        return trimmedValue.Equals("blu-ray", StringComparison.OrdinalIgnoreCase)
            ? DiscMedia.BluRay
            : Enum.Parse<DiscMedia>(trimmedValue, ignoreCase: true);
    }

    // Parses a file format while allowing a blank metadata field.
    public static DiscFileFormat ToDiscFileFormat(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? DiscFileFormat.Unknown
            : Enum.Parse<DiscFileFormat>(value, ignoreCase: true);
    }

    // Parses a genre through the catalog aliases before trying its enum spelling.
    public static TrackGenre ToTrackGenre(string? value)
    {
        return TryParseTrackGenre(value, out var genre)
            ? genre
            : Enum.Parse<TrackGenre>(value!, ignoreCase: true);
    }

    // Recognizes historical genre names and keeps blank imports distinct from invalid spellings.
    public static bool TryParseTrackGenre(string? value, out TrackGenre genre)
    {
        genre = TrackGenre.Unknown;

        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        var trimmedValue = value.Trim();

        if (trimmedValue.Equals("Classic", StringComparison.OrdinalIgnoreCase))
        {
            genre = TrackGenre.Classical;
            return true;
        }

        if (TryParseTrackGenreAlias(trimmedValue, out genre))
        {
            return true;
        }

        foreach (var candidate in Enum.GetValues<TrackGenre>())
        {
            if (candidate.ToString().Equals(trimmedValue, StringComparison.OrdinalIgnoreCase)
                || FromTrackGenre(candidate).Equals(trimmedValue, StringComparison.OrdinalIgnoreCase))
            {
                genre = candidate;
                return true;
            }
        }

        return false;
    }

    private static bool TryParseTrackGenreAlias(string value, out TrackGenre genre)
    {
        genre = value.ToLowerInvariant() switch
        {
            "classic compilations" => TrackGenre.ClassicCompilations,
            "classicalcompilations" => TrackGenre.ClassicCompilations,
            "moderncompilations" => TrackGenre.Compilations,
            "musical" => TrackGenre.MusicalPlays,
            "musical & plays" => TrackGenre.MusicalPlays,
            "musical and plays" => TrackGenre.MusicalPlays,
            _ => TrackGenre.Unknown
        };

        return genre != TrackGenre.Unknown;
    }
}
