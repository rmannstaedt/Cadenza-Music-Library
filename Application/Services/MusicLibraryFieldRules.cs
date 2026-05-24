using MusicLibrary.Domain.Enums;

namespace MusicLibrary.Application.Services;

public static class MusicLibraryFieldRules
{
    public const int DiscTitleMaxLength = 256;
    public const int DiscLabelMaxLength = 256;
    public const int TrackComposerMaxLength = 256;
    public const int TrackOpusMaxLength = 128;
    public const int TrackTitleMaxLength = 256;
    public const int TrackConductorMaxLength = 256;
    public const int TrackOrchestraMaxLength = 256;
    public const int TrackFiledUnderMaxLength = 256;
    public const int TrackPerformedByMaxLength = 1024;

    public static bool IsUserSelectableTrackGenre(TrackGenre genre)
    {
        return genre != TrackGenre.Unknown && genre != TrackGenre.Other;
    }

    public static bool CanOmitComposerOrPerformer(TrackGenre genre)
    {
        return genre == TrackGenre.SoundsOther;
    }
}
