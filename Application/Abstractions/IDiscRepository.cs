using MusicLibrary.Domain.Entities;
using MusicLibrary.Application.Models;

namespace MusicLibrary.Application.Abstractions;

public interface IDiscRepository
{
    Task<bool> HasAnyAsync(CancellationToken cancellationToken = default);

    Task AddRangeAsync(IEnumerable<Disc> discs, CancellationToken cancellationToken = default);

    Task ReplaceAllAsync(IEnumerable<Disc> discs, CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<DiscSummary>> SearchAsync(
        string? searchText,
        LibraryViewMode viewMode,
        string? genreFilter,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyCollection<LibraryViewRow>> SearchRowsAsync(
        string? searchText,
        LibraryViewMode viewMode,
        string viewName,
        string? genreFilter,
        CancellationToken cancellationToken = default);

    Task<DiscEditorModel?> GetForEditingAsync(
        int discId,
        CancellationToken cancellationToken = default);

    Task UpdateDiscAsync(
        DiscEditorModel disc,
        CancellationToken cancellationToken = default);
}
