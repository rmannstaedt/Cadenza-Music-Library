using MusicLibrary.Application.Models;

namespace MusicLibrary.Application.Abstractions;

public interface IMusicLibraryQueryService
{
    Task<IReadOnlyCollection<DiscSummary>> SearchDiscsAsync(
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

    Task<IReadOnlyCollection<LibraryViewRow>> SearchPreviewRowsAsync(
        LibraryViewMode viewMode,
        string viewName,
        string? genreFilter,
        int discCount,
        CancellationToken cancellationToken = default);

    IAsyncEnumerable<LibraryViewRow> StreamRowsAsync(
        string? searchText,
        LibraryViewMode viewMode,
        string viewName,
        string? genreFilter,
        CancellationToken cancellationToken = default);

    Task PreloadCatalogAsync(CancellationToken cancellationToken = default);

    void InvalidateCatalog();

    Task<DiscEditorModel?> GetDiscForEditingAsync(
        int discId,
        CancellationToken cancellationToken = default);
}
