using Cadenza.Domain.Enums;

namespace Cadenza.Application.Services;

// Extracts repairable catalog metadata problems for imports and verified physical genre moves.
public static class CatalogRepairRules
{
    // Returns track problems that can be preserved and shown after the catalog operation completes.
    public static IEnumerable<string> GetTrackProblems(
        string? title, TrackGenre genre, string? composer, string? performedBy)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            yield return "Enter a track title.";
        }

        if (GetGenreProblem(genre, composer, performedBy) is { } genreProblem)
        {
            yield return genreProblem;
        }
    }

    // Checks whether the destination genre and supplied credits satisfy the catalog's genre rules.
    public static string? GetGenreProblem(TrackGenre genre, string? composer, string? performedBy)
    {
        if (!CadenzaFieldRules.IsUserSelectableTrackGenre(genre))
        {
            return "Choose a genre for this track.";
        }

        return string.IsNullOrWhiteSpace(composer) && string.IsNullOrWhiteSpace(performedBy)
            && !CadenzaFieldRules.CanOmitComposerOrPerformer(genre)
            ? "Enter a composer or performer for this genre."
            : null;
    }
}
