using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

public interface IAudioStorageRootReader
{
    Task<IReadOnlyList<AudioStorageRoot>> LoadEnabledRootsAsync(CancellationToken cancellationToken = default);
}
