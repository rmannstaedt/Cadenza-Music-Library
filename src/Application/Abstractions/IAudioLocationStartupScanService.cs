using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

public interface IAudioLocationStartupScanService
{
    AudioLocationStartupScanState Current { get; }

    Task Completion { get; }

    event EventHandler? StateChanged;

    void Start(CancellationToken cancellationToken = default);
}
