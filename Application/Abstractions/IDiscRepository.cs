using MusicLibrary.Domain.Entities;
using MusicLibrary.Application.Models;

namespace MusicLibrary.Application.Abstractions;

public interface IDiscRepository
{
    Task<bool> HasAnyAsync(CancellationToken cancellationToken = default);

    Task AddRangeAsync(IEnumerable<Disc> discs, CancellationToken cancellationToken = default);

    Task ReplaceAllAsync(IEnumerable<Disc> discs, CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<Disc>> GetDiscsWithTracksAsync(
        string? searchText,
        string? genreFilter,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<Disc>> GetPreviewDiscsWithTracksAsync(
        string? genreFilter,
        int discCount,
        CancellationToken cancellationToken = default);

    Task<DiscEditorModel?> GetForEditingAsync(
        int discId,
        CancellationToken cancellationToken = default);

    Task UpdateDiscAsync(
        DiscEditorModel disc,
        CancellationToken cancellationToken = default);
}
