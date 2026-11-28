using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

// Lets Application request playback of a selected physical file through the workstation player.
public interface IExternalAudioPlayerService
{
    // Hands the exact file to the platform adapter and returns the outcome of that handoff.
    Task<AudioPlaybackResult> PlayFileAsync(
        string physicalFilePath,
        CancellationToken cancellationToken = default);
}
