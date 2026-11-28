using System.Collections.Frozen;
using Cadenza.Application.Abstractions;

namespace Cadenza.Infrastructure.Filesystem;

// Probes newly configured folders off the UI thread so disconnected Windows paths can be reviewed.
public sealed class WindowsAudioSourceAvailability : IAudioSourceAvailability
{
    public Task<IReadOnlySet<string>> FindUnavailableAsync(IReadOnlyList<string> paths, CancellationToken cancellationToken) =>
        Task.Run<IReadOnlySet<string>>(() => paths.Where(path =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            return !Directory.Exists(path);
        }).ToFrozenSet(StringComparer.OrdinalIgnoreCase), cancellationToken);
}
