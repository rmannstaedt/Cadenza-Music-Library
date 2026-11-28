using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;

namespace Cadenza.Application.Abstractions;

// Supplies catalog rows and filepath evidence to Application's Music index projection.
public interface ILibraryViewRowSource
{
    // Streams track row data for the complete-catalog index without materializing disc aggregates.
    IAsyncEnumerable<CatalogTrackRow> StreamIndexTrackRowsAsync(
        CancellationToken cancellationToken = default);

    // Sources without an independent scoped read can defer to the shared snapshot.
    Task<ScopedIndexInputs?> LoadScopedIndexInputsAsync(
        LibraryDataScope scope,
        byte[]? orderVersion = null,
        CancellationToken cancellationToken = default) => Task.FromResult<ScopedIndexInputs?>(null);
}
