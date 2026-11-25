using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;

namespace Cadenza.Application.Abstractions;

public interface ILibraryViewRowSource
{
    IAsyncEnumerable<CatalogTrackRow> StreamIndexTrackRowsAsync(
        CancellationToken cancellationToken = default);

    // Sources without an independent scoped read can defer to the shared snapshot.
    Task<ScopedIndexInputs?> LoadScopedIndexInputsAsync(
        LibraryDataScope scope,
        byte[]? orderVersion = null,
        CancellationToken cancellationToken = default) => Task.FromResult<ScopedIndexInputs?>(null);
}
