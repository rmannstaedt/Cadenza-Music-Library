using Cadenza.Application.Abstractions;

namespace Cadenza.Application.Services;

// Owns the operation admission policy independently of how the process-shared lock is held.
public sealed class AudioLocationOperationAdmission(
    IAudioLocationOperationLock operationLock,
    IAudioFolderOperationRepository journal) : IAudioLocationOperationAdmission
{
    private static readonly TimeSpan LockRetryInterval = TimeSpan.FromMilliseconds(150);

    // Hands the caller a lease only after both the process lock and the pending-journal policy allow the operation.
    public async ValueTask<IAsyncDisposable> AcquireAsync(
        CancellationToken cancellationToken = default,
        bool waitForAvailability = false,
        bool allowIncompleteJournal = false)
    {
        var lease = await TakeLeaseAsync(waitForAvailability, cancellationToken);
        try
        {
            if (!allowIncompleteJournal && await journal.HasIncompleteAsync(cancellationToken))
            {
                throw new InvalidOperationException(
                    "An incomplete folder operation must be recovered before changing filepath observations. Restart Cadenza to run journal recovery.");
            }

            return lease;
        }
        catch
        {
            await lease.DisposeAsync();
            throw;
        }
    }

    private async ValueTask<IAsyncDisposable> TakeLeaseAsync(
        bool waitForAvailability,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var lease = operationLock.TryAcquire();
            if (lease is not null)
            {
                return lease;
            }

            if (!waitForAvailability)
            {
                throw new InvalidOperationException(
                    "A filepath scan or another location operation is in progress. Wait for it to finish and try again.");
            }

            await Task.Delay(LockRetryInterval, cancellationToken);
        }
    }
}
