using MusicLibrary.Domain.Enums;

namespace MusicLibrary.Application.Models;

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

    public static string FromDiscQuality(DiscQuality quality)
    {
        return quality == DiscQuality.Unknown ? string.Empty : quality.ToString();
    }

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

    public static string FromDiscFileFormat(DiscFileFormat format)
    {
        return format == DiscFileFormat.Unknown ? string.Empty : format.ToString();
    }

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

    public static IReadOnlyCollection<string> TrackGenreDisplayNames()
    {
        return UserSelectableTrackGenreValues
            .Select(FromTrackGenre)
            .ToArray();
    }

    public static DiscQuality ToDiscQuality(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? DiscQuality.Unknown
            : Enum.Parse<DiscQuality>(value, ignoreCase: true);
    }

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

    public static DiscFileFormat ToDiscFileFormat(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? DiscFileFormat.Unknown
            : Enum.Parse<DiscFileFormat>(value, ignoreCase: true);
    }

    public static TrackGenre ToTrackGenre(string? value)
    {
        return TryParseTrackGenre(value, out var genre)
            ? genre
            : Enum.Parse<TrackGenre>(value!, ignoreCase: true);
    }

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
