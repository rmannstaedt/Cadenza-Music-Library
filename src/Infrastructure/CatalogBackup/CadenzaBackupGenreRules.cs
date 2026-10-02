using Cadenza.Application.Models;
using Cadenza.Domain.Enums;

namespace Cadenza.Infrastructure.Backup;

internal static class CadenzaBackupGenreRules
{
    public static bool IsLegacySoundsOtherBackupRow(
        TrackGenre genre,
        CadenzaBackupTrack track)
    {
        // Early native backups could contain Sounds & Other rows exported as Other.
        return genre == TrackGenre.Other
            && string.IsNullOrWhiteSpace(track.Composer)
            && string.IsNullOrWhiteSpace(track.PerformedBy);
    }
}
