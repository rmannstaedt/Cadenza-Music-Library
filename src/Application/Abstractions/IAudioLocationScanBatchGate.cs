namespace Cadenza.Application.Abstractions;

// Serializes batches whose root scans and follow-up verification need consistent ordering.
public interface IAudioLocationScanBatchGate
{
    // Runs the scan batch under the shared gate and returns its result to the caller.
    Task<T> RunAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default);
}
