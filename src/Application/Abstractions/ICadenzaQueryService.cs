using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using System.Globalization;

namespace Cadenza.Application.Abstractions;

// Provides browse projections and cache lifecycle operations to the library workspace.
public interface ICadenzaQueryService
{
    // Returns matching disc summaries for browse consumers that need disc-level results.
    Task<IReadOnlyCollection<DiscSummary>> SearchDiscsAsync(
        string? searchText,
        LibraryViewMode viewMode,
        string? genreFilter,
        CancellationToken cancellationToken = default);

    // Builds the complete projected row set for the selected view and search.
    Task<IReadOnlyCollection<LibraryViewRow>> SearchRowsAsync(
        string? searchText,
        LibraryViewMode viewMode,
        string viewName,
        string? genreFilter,
        CancellationToken cancellationToken = default);

    // Yields projected rows so the workspace can collect them before publishing a complete result.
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

    // Warms the shared catalog read ahead of later navigation.
    Task PreloadCatalogAsync(CancellationToken cancellationToken = default);

    // Drops cached catalog data after a mutation so subsequent reads see the committed state.
    void InvalidateCatalog();
}
