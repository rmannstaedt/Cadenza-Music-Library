using MusicLibrary.Application.Models;
using MusicLibrary.Domain.Enums;

namespace MusicLibrary.Application.Services;

public static class MusicLibraryFieldRules
{
    public const int DiscTitleMaxLength = 256;
    public const int DiscLabelMaxLength = 256;
    public const int DiscFiledUnderMaxLength = 256;
    public const int DiscFileMetadataMaxLength = 32;
    public const int TrackComposerMaxLength = 256;
    public const int TrackOpusMaxLength = 128;
    public const int TrackTitleMaxLength = 256;
    public const int TrackConductorMaxLength = 256;
    public const int TrackOrchestraMaxLength = 256;
    public const int TrackPerformedByMaxLength = 1024;

    public static bool IsUserSelectableTrackGenre(TrackGenre genre)
    {
        return EnumDisplay.UserSelectableTrackGenres.Contains(genre);
    }

    public static bool CanOmitComposerOrPerformer(TrackGenre genre)
    {
        return genre == TrackGenre.SoundsOther;
    }

    public static bool IsAllowedFileSampleRate(string? value)
    {
        return IsBlankOrAllowed(value, FileSampleRates);
    }

    public static bool IsAllowedFileBitDepth(string? value)
    {
        return IsBlankOrAllowed(value, FileBitDepths);
    }

    public static bool IsAllowedFileCodec(string? value)
    {
        return IsBlankOrAllowed(value, FileCodecs);
    }

    public static bool IsAllowedFileBitRate(string? value)
    {
        return IsBlankOrAllowed(value, FileBitRates);
    }

    public static readonly IReadOnlyCollection<string> FileSampleRates =
    [
        "44.1 kHz",
        "48 kHz",
        "88.2 kHz",
        "96 kHz",
        "176.4 kHz",
        "192 kHz",
        "300+ kHz"
    ];

    public static readonly IReadOnlyCollection<string> FileBitDepths =
    [
        "16 bit",
        "24 bit",
        "32 bit"
    ];

    public static readonly IReadOnlyCollection<string> FileCodecs =
    [
        "MP3",
        "AAC",
        "M4A",
        "Ogg Vorbis",
        "Opus",
        "WMA",
        "<other>"
    ];

    public static readonly IReadOnlyCollection<string> FileBitRates =
    [
        "128 kbps",
        "160 kbps",
        "192 kbps",
        "224 kbps",
        "256 kbps",
        "320 kbps",
        "384 kbps",
        "500+ kbps"
    ];

    private static bool IsBlankOrAllowed(string? value, IReadOnlyCollection<string> allowedValues)
    {
        return string.IsNullOrWhiteSpace(value)
            || allowedValues.Contains(value, StringComparer.OrdinalIgnoreCase);
    }
}
