using MusicLibrary.Domain.Entities;
using MusicLibrary.Application.Models;

namespace MusicLibrary.Application.Abstractions;

public interface IDiscRepository
{
    Task<bool> HasAnyAsync(CancellationToken cancellationToken = default);

    Task AddRangeAsync(IEnumerable<Disc> discs, CancellationToken cancellationToken = default);

    Task ReplaceAllAsync(IEnumerable<Disc> discs, CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<Disc>> GetDiscsWithTracksAsync(
        string? genreFilter,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<Disc>> GetPreviewDiscsWithTracksAsync(
        string? genreFilter,
        int discCount,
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
        CancellationToken cancellationToken = default);

    Task<Track> UpdateTrackAsync(
        int discId,
        Track track,
        CancellationToken cancellationToken = default);

    Task UpdateDiscAsync(
        Disc disc,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<SavedTrackIdentity>> UpdateDiscsAndTracksAsync(
        IReadOnlyCollection<Disc> discsToUpdate,
        IReadOnlyCollection<Track> tracks,
        Disc? discToCreate,
        CancellationToken cancellationToken = default);
}
