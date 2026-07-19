using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Application.Abstractions;

public interface IExternalAudioPlayerService
{
    Task<AudioPlaybackResult> PlayFileAsync(
        string physicalFilePath,
        CancellationToken cancellationToken = default);
}
