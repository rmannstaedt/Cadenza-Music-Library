using Cadenza.Application.Abstractions;

namespace Cadenza.Application.Services;

// Serializes multi-root operations whose scans and genre verification must run in sequence.
public sealed class AudioLocationScanBatchGate : IAudioLocationScanBatchGate
{
    private readonly SemaphoreSlim gate = new(1, 1);

    // Runs the whole batch under the gate and releases it on every completion path.
    public async Task<T> RunAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        await gate.WaitAsync(cancellationToken);
        try
        {
            return await operation(cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }
}
