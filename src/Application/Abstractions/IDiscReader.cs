using Cadenza.Domain.Entities;

namespace Cadenza.Application.Abstractions;

// Gives browse, notes, and startup workflows access to saved catalog aggregates.
public interface IDiscReader
{
    // Checks whether startup should consider seeding an empty catalog.
    Task<bool> HasAnyAsync(CancellationToken cancellationToken = default);

    // Loads browse and planning aggregates, with an optional track-genre filter.
    Task<IReadOnlyCollection<Disc>> GetDiscsWithTracksAsync(
        string? genreFilter,
        CancellationToken cancellationToken = default);

    // Loads a complete disc by its internal ID for editing or rendering notes.
    Task<Disc?> GetDiscWithTracksByIdAsync(
        int discId,
        CancellationToken cancellationToken = default);
}
