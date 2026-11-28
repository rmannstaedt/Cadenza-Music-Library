using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Services;

// Provides a terminal, already-completed scan state to hosts that have no background scan to launch.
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

    // Keeps the completed state when startup asks this stand-in to start a scan.
    public void Start(CancellationToken cancellationToken = default)
    {
    }
}
