using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Infrastructure.Persistence;

namespace Cadenza.Tests;

// Supplies an uncontended lease for unit tests of services outside operation coordination.
internal sealed class TestAudioLocationOperationAdmission : IAudioLocationOperationAdmission
{
    public static TestAudioLocationOperationAdmission Instance { get; } = new();
    private static readonly IAsyncDisposable Lease = new TestLease();

    public ValueTask<IAsyncDisposable> AcquireAsync(
        CancellationToken cancellationToken = default,
        bool waitForAvailability = false,
        bool allowIncompleteJournal = false)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(Lease);
    }

    // Unit tests do not open handles.
    private sealed class TestLease : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

// Supplies the persisted root path when a repository fixture simulates a successful scan.
internal static class ScanRepositoryFixtureExtensions
{
    public static async Task ReconcileScanAsync(
        this AudioFileLocationRepository repository,
        AudioLocationScanRequest request,
        AudioLocationScanResult result,
        CancellationToken cancellationToken = default)
    {
        var snapshot = await repository.LoadSnapshotAsync(cancellationToken);
        var root = snapshot.Roots.Single(candidate =>
            string.Equals(candidate.Key, request.RootKey, StringComparison.OrdinalIgnoreCase));
        await repository.ReconcileScanAsync(request, result, root.RootPath, cancellationToken);
    }
}
