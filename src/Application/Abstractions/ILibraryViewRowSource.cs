using Cadenza.Application.Models;

namespace Cadenza.Application.Abstractions;

public interface ILibraryViewRowSource
{
    IAsyncEnumerable<CatalogTrackRow> StreamIndexTrackRowsAsync(
        CancellationToken cancellationToken = default);
}
