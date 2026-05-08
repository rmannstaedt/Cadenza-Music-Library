using MusicLibrary.Domain.Enums;

namespace MusicLibrary.Application.Models;

public static class EnumDisplay
{
    public static string FromDiscQuality(DiscQuality quality)
    {
        return quality == DiscQuality.Unknown ? string.Empty : quality.ToString();
    }

    public static string FromTrackGenre(TrackGenre genre)
    {
        return genre == TrackGenre.Unknown ? string.Empty : genre.ToString();
    }

    public static DiscQuality ToDiscQuality(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? DiscQuality.Unknown
            : Enum.Parse<DiscQuality>(value, ignoreCase: true);
    }

    public static TrackGenre ToTrackGenre(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? TrackGenre.Unknown
            : Enum.Parse<TrackGenre>(value, ignoreCase: true);
    }
}
