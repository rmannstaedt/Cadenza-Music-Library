namespace MusicLibrary.Application.Abstractions;

public interface IAudioLocationScanBatchGate
{
    Task<T> RunAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default);
}
