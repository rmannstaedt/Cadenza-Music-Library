using MusicLibrary.Application.Models;
using MusicLibrary.Domain.Enums;

namespace MusicLibrary.Infrastructure.Backup;

internal static class MusicLibraryBackupGenreRules
{
    public static bool IsLegacySoundsOtherBackupRow(
        TrackGenre genre,
        MusicLibraryBackupTrack track)
    {
        // Early native backups could contain Sounds & Other rows exported as Other.
        return genre == TrackGenre.Other
            && string.IsNullOrWhiteSpace(track.Composer)
            && string.IsNullOrWhiteSpace(track.PerformedBy);
    }
}
