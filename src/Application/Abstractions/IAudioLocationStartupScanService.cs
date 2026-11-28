using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

// Exposes the background startup scan and its status to the session after the main window opens.
public interface IAudioLocationStartupScanService
{
    AudioLocationStartupScanState Current { get; }

    Task Completion { get; }

    event EventHandler? StateChanged;

    // Starts the session scan so the workspace can remain usable while roots are reconciled.
    void Start(CancellationToken cancellationToken = default);
}
