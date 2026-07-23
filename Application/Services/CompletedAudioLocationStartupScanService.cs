using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Application.Services;

public sealed class CompletedAudioLocationStartupScanService : IAudioLocationStartupScanService
{
    public AudioLocationStartupScanState Current { get; } = new(
        AudioLocationStartupScanPhase.Completed,
        0,
        0,
        null,
        [],
        [],
        null);

    public Task Completion => Task.CompletedTask;

    public event EventHandler? StateChanged
    {
        add { }
        remove { }
    }

    public void Start(CancellationToken cancellationToken = default)
    {
    }
}
