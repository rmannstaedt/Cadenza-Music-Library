using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using System.Globalization;

namespace Cadenza.Application.Abstractions;

public interface ICadenzaQueryService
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

    IAsyncEnumerable<LibraryViewRow> StreamRowsAsync(
        string? searchText,
        LibraryViewMode viewMode,
        string viewName,
        string? genreFilter,
        CancellationToken cancellationToken = default);

    // An index result can carry verified SQL order. Null defers to the usual library row stream.
    Task<MusicIndexRows?> TryLoadMusicIndexAsync(
        string? searchText,
        LibraryViewMode viewMode,
        string viewName,
        string? genreFilter,
        LibraryDataScope scope,
        CultureInfo? orderCulture,
        CancellationToken cancellationToken = default) => Task.FromResult<MusicIndexRows?>(null);

    Task PreloadCatalogAsync(CancellationToken cancellationToken = default);

    void InvalidateCatalog();
}
