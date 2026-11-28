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

    private static readonly IReadOnlyDictionary<TrackGenre, string> GenreLabels = new Dictionary<TrackGenre, string>
    {
        [TrackGenre.Unknown] = string.Empty,
        [TrackGenre.Compilations] = "Modern Compilations",
        [TrackGenre.HeavyMetal] = "Heavy Metal",
        [TrackGenre.JazzNeo] = "Jazz & Neo",
        [TrackGenre.MusicalPlays] = "Musical & Plays",
        [TrackGenre.NewAge] = "New Age",
        [TrackGenre.SingerSongwriter] = "Singer-Songwriter",
        [TrackGenre.SoundsOther] = "Sounds & Other",
        [TrackGenre.ClassicCompilations] = "Classical Compilations",
    };

    private static readonly TrackGenre[] LegacyTrackGenreValues =
    [
        TrackGenre.Unknown,
        TrackGenre.Romantic,
        TrackGenre.Contemporary,
        TrackGenre.Opera,
        TrackGenre.Vocal,
        TrackGenre.Chamber,
        TrackGenre.Other
    ];

    private static readonly IReadOnlyDictionary<string, TrackGenre> TrackGenreSpellings =
        CreateTrackGenreSpellings();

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
        return GenreLabels.GetValueOrDefault(genre, genre.Key);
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

    // Reads the stable key from storage, translating the spellings older catalogs accepted.
    public static TrackGenre ToTrackGenre(string? value)
    {
        return TryParseTrackGenre(value, out var genre)
            ? genre
            : new TrackGenre(value!);
    }

    // Recognizes historical genre names and keeps blank imports distinct from invalid spellings.
    public static bool TryParseTrackGenre(string? value, out TrackGenre genre)
    {
        genre = TrackGenre.Unknown;

        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        return TrackGenreSpellings.TryGetValue(value.Trim(), out genre);
    }

    private static Dictionary<string, TrackGenre> CreateTrackGenreSpellings()
    {
        var spellings = new Dictionary<string, TrackGenre>(StringComparer.OrdinalIgnoreCase)
        {
            ["Classic"] = TrackGenre.Classical,
            ["classic compilations"] = TrackGenre.ClassicCompilations,
            ["classicalcompilations"] = TrackGenre.ClassicCompilations,
            ["moderncompilations"] = TrackGenre.Compilations,
            ["musical"] = TrackGenre.MusicalPlays,
            ["musical and plays"] = TrackGenre.MusicalPlays,
        };

        foreach (var genre in UserSelectableTrackGenreValues.Concat(LegacyTrackGenreValues))
        {
            spellings[genre.Key] = genre;
            spellings[FromTrackGenre(genre)] = genre;
        }

        return spellings;
    }
}
