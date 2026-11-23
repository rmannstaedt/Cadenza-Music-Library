namespace Cadenza.Application.Abstractions;

// Grants one shared lease for location mutations, schema preparation, and journal recovery.
public interface IAudioLocationOperationAdmission
{
    ValueTask<IAsyncDisposable> AcquireAsync(
        CancellationToken cancellationToken = default,
        bool waitForAvailability = false,
        bool allowIncompleteJournal = false);
}

// Tries to acquire the exclusion shared by Cadenza processes in this profile.
public interface IAudioLocationOperationLock
{
    IAsyncDisposable? TryAcquire();
}
