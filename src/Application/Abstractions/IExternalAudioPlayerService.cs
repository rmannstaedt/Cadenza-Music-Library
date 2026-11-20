using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

public interface IExternalAudioPlayerService
{
    Task<AudioPlaybackResult> PlayFileAsync(
        string physicalFilePath,
        CancellationToken cancellationToken = default);
}
