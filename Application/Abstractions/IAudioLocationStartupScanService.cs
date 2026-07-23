using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Application.Abstractions;

public interface IAudioLocationStartupScanService
{
    AudioLocationStartupScanState Current { get; }

    Task Completion { get; }

    event EventHandler? StateChanged;

    void Start(CancellationToken cancellationToken = default);
}
