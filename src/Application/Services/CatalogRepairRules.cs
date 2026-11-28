using Cadenza.Domain.Entities;
using Cadenza.Application.Models;
using Cadenza.Domain.Enums;

namespace Cadenza.Application.Services;

// Extracts repairable catalog metadata problems for imports and verified physical genre moves.
public static class CatalogRepairRules
{
    // Shares the durable disc metadata checks between restore preparation and later repair views.
    internal static IEnumerable<string> GetDiscProblems(Disc disc)
    {
        if (string.IsNullOrWhiteSpace(disc.Title))
        {
            yield return "Enter a disc title.";
        }

        if (disc.Media == DiscMedia.Unknown)
        {
            yield return "Choose a disc media type.";
        }

        if (!CadenzaFieldRules.IsAllowedFileSampleRate(disc.FileSampleRate))
        {
            yield return "Correct the file sample rate.";
        }

        if (!CadenzaFieldRules.IsAllowedFileBitDepth(disc.FileBitDepth))
        {
            yield return "Correct the file bit depth.";
        }

        if (!CadenzaFieldRules.IsAllowedFileCodec(disc.FileCodec))
        {
            yield return "Correct the file codec.";
        }

        if (!CadenzaFieldRules.IsAllowedFileBitRate(disc.FileBitRate))
        {
            yield return "Correct the file bit rate.";
        }
    }

    // Returns track problems that can be preserved and shown after the catalog operation completes.
    public static IEnumerable<string> GetTrackProblems(
        string? title, TrackGenre genre, string? composer, string? performedBy, GenreCatalogSnapshot? catalog = null)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            yield return "Enter a track title.";
        }

        if (GetGenreProblem(genre, composer, performedBy, catalog) is { } genreProblem)
        {
            yield return genreProblem;
        }
    }

    // Checks whether the destination genre and supplied credits satisfy the catalog's genre rules.
    public static string? GetGenreProblem(
        TrackGenre genre, string? composer, string? performedBy, GenreCatalogSnapshot? catalog = null)
    {
        if (!CadenzaFieldRules.IsUserSelectableTrackGenre(genre, catalog))
        {
            return "Choose a genre for this track.";
        }

        return string.IsNullOrWhiteSpace(composer) && string.IsNullOrWhiteSpace(performedBy)
            && !CadenzaFieldRules.CanOmitComposerOrPerformer(genre, catalog)
            ? "Enter a composer or performer for this genre."
            : null;
    }
}
