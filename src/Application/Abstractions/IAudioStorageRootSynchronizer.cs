using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

public interface IAudioStorageRootSynchronizer
{
    Task SynchronizeAsync(
        IReadOnlyCollection<AudioStorageRoot> configuredRoots,
        CancellationToken cancellationToken = default);
}
