using Cadenza.Domain.Entities;
using Cadenza.Application.Models;

namespace Cadenza.Application.Abstractions;

// Defines catalog persistence for loading disc aggregates, assigning numbers, and committing editor or import writes.
public interface IDiscRepository
{
    // Checks whether the catalog already has discs before startup considers seed import.
    Task<bool> HasAnyAsync(CancellationToken cancellationToken = default);

    // Persists an additive batch of complete disc and track graphs.
    Task AddRangeAsync(IEnumerable<Disc> discs, CancellationToken cancellationToken = default);

    // Replaces the existing catalog with the supplied disc and track graphs.
    Task ReplaceAllAsync(IEnumerable<Disc> discs, CancellationToken cancellationToken = default);

    // Loads browse and planning aggregates, with an optional track-genre filter.
    Task<IReadOnlyCollection<Disc>> GetDiscsWithTracksAsync(
        string? genreFilter,
        CancellationToken cancellationToken = default);

    // Loads one complete disc by its internal ID for editing or notes.
    Task<Disc?> GetDiscWithTracksByIdAsync(
        int discId,
        CancellationToken cancellationToken = default);

    // Checks user-visible number uniqueness while allowing an existing disc to retain its own number.
    Task<bool> DiscIndexExistsAsync(
        int discIndex,
        int? excludingDiscId = null,
        CancellationToken cancellationToken = default);

    // Reserves the next user-visible number using the persisted allocation state.
    Task<int> AllocateNextDiscIndexAsync(CancellationToken cancellationToken = default);

    // Commits track and disc removals together after the delete use case determines the affected identities.
    Task DeleteTracksAndDiscsAsync(
        IReadOnlyCollection<int> trackIds,
        IReadOnlyCollection<int> discIds,
        CancellationToken cancellationToken = default);

    // A zero DiscIndex requests allocation in the same transaction as the insert.
    Task<Disc> AddDiscAsync(
        Disc disc,
        CancellationToken cancellationToken = default);

    // Inserts a track under the supplied disc identity and returns its persisted record.
    Task<Track> AddTrackAsync(
        int discId,
        Track track,
        CancellationToken cancellationToken = default);

    // Saves disc metadata and inserts its new track as a single transaction.
    Task<Track> UpdateDiscAndAddTrackAsync(
        Disc disc,
        Track track,
        CancellationToken cancellationToken = default,
        bool allowLocationChanges = false);

    // Updates a track within the supplied disc and can retain its stored genre when the caller requests it.
    Task<Track> UpdateTrackAsync(
        int discId,
        Track track,
        CancellationToken cancellationToken = default,
        bool applyGenre = true);

    // Saves disc fields and limits any associated genre update to the supplied track selection.
    Task UpdateDiscAsync(
        Disc disc,
        CancellationToken cancellationToken = default,
        bool allowLocationChanges = false,
        IReadOnlyCollection<int>? genreTrackIds = null);

    // Commits selection edits and any destination disc together, returning identities for restoring the view.
    Task<IReadOnlyCollection<SavedTrackIdentity>> UpdateDiscsAndTracksAsync(
        IReadOnlyCollection<Disc> discsToUpdate,
        IReadOnlyCollection<Track> tracks,
        Disc? discToCreate,
        CancellationToken cancellationToken = default,
        bool allowLocationChanges = false,
        bool applyGenre = true);
}
