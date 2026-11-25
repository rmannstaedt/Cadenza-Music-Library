using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;

namespace Cadenza.Application.Models;

// Supplies initial definitions for a new catalog.
public static class BuiltInGenres
{
    private static readonly HashSet<TrackGenre> CompositionGenres =
    [
        TrackGenre.Baroque,
        TrackGenre.Classical,
        TrackGenre.ClassicCompilations,
        TrackGenre.Gregorian,
        TrackGenre.Neoclassical
    ];

    public static IReadOnlyList<GenreDefinition> Definitions { get; } =
        Array.AsReadOnly(EnumDisplay.UserSelectableTrackGenres.Select(genre => new GenreDefinition(
            genre, EnumDisplay.FromTrackGenre(genre),
            CompositionGenres.Contains(genre) ? GenreType.Composition : GenreType.Disc,
            GenreCreditPolicy.RequireComposerOrPerformer)).ToArray());
}
