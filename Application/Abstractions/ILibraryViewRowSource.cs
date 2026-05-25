using MusicLibrary.Application.Models;

namespace MusicLibrary.Application.Abstractions;

public interface ILibraryViewRowSource
{
    Task<IReadOnlyCollection<CatalogTrackRow>> GetPreviewTrackRowsAsync(
        LibraryPreviewRowShape rowShape,
        LibraryViewMode viewMode,
        string viewName,
        string? genreFilter,
        int itemCount,
        CancellationToken cancellationToken = default);

    IAsyncEnumerable<CatalogTrackRow> StreamIndexTrackRowsAsync(
        CancellationToken cancellationToken = default);
}
