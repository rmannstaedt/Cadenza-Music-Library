using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Application.Abstractions;

public interface IExternalAudioPlayerService
{
    Task<AudioPlaybackResult> PlayFileAsync(
        string? executablePath,
        string physicalFilePath,
        CancellationToken cancellationToken = default);
}
