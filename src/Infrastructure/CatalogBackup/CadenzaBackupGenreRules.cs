using Cadenza.Application.Models;
using Cadenza.Domain.Enums;

namespace Cadenza.Infrastructure.Backup;

// Keeps compatibility checks for historical genre spellings confined to native backup import.
internal static class CadenzaBackupGenreRules
{
    // Identifies legacy Sounds & Other rows by the exported genre and the field pattern old backups wrote.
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
