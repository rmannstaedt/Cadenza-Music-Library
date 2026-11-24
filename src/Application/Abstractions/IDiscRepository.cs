using Cadenza.Domain.Entities;
using Cadenza.Application.Models;

namespace Cadenza.Application.Abstractions;

public interface IDiscRepository
{
    Task<bool> HasAnyAsync(CancellationToken cancellationToken = default);

    Task AddRangeAsync(IEnumerable<Disc> discs, CancellationToken cancellationToken = default);

    Task ReplaceAllAsync(IEnumerable<Disc> discs, CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<Disc>> GetDiscsWithTracksAsync(
        string? genreFilter,
        CancellationToken cancellationToken = default);

    Task<Disc?> GetDiscWithTracksByIdAsync(
        int discId,
        CancellationToken cancellationToken = default);

    Task<bool> DiscIndexExistsAsync(
        int discIndex,
        int? excludingDiscId = null,
        CancellationToken cancellationToken = default);

    Task<int> AllocateNextDiscIndexAsync(CancellationToken cancellationToken = default);

    Task DeleteTracksAndDiscsAsync(
        IReadOnlyCollection<int> trackIds,
        IReadOnlyCollection<int> discIds,
        CancellationToken cancellationToken = default);

    // A zero DiscIndex requests allocation in the same transaction as the insert.
    Task<Disc> AddDiscAsync(
        Disc disc,
        CancellationToken cancellationToken = default);

    Task<Track> AddTrackAsync(
        int discId,
        Track track,
        CancellationToken cancellationToken = default);

    Task<Track> UpdateDiscAndAddTrackAsync(
        Disc disc,
        Track track,
        CancellationToken cancellationToken = default,
        bool allowLocationChanges = false);

    Task<Track> UpdateTrackAsync(
        int discId,
        Track track,
        CancellationToken cancellationToken = default,
        bool applyGenre = true);

    Task UpdateDiscAsync(
        Disc disc,
        CancellationToken cancellationToken = default,
        bool allowLocationChanges = false,
        IReadOnlyCollection<int>? genreTrackIds = null);

    Task<IReadOnlyCollection<SavedTrackIdentity>> UpdateDiscsAndTracksAsync(
        IReadOnlyCollection<Disc> discsToUpdate,
        IReadOnlyCollection<Track> tracks,
        Disc? discToCreate,
        CancellationToken cancellationToken = default,
        bool allowLocationChanges = false,
        bool applyGenre = true);
}
