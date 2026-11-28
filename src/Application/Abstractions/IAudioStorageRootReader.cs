using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

// Supplies the committed active roots used to resolve a scan request.
public interface IAudioStorageRootReader
{
    // Loads the enabled SQL bindings so scans follow the roots the catalog actually accepted.
    Task<IReadOnlyList<AudioStorageRoot>> LoadEnabledRootsAsync(CancellationToken cancellationToken = default);
}
