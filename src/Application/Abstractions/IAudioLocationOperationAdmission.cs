namespace Cadenza.Application.Abstractions;

// Grants one shared lease for location mutations, schema preparation, and journal recovery.
public interface IAudioLocationOperationAdmission
{
    // Grants an operation lease that the caller holds through its filepath writes or journal recovery.
    ValueTask<IAsyncDisposable> AcquireAsync(
        CancellationToken cancellationToken = default,
        bool waitForAvailability = false,
        bool allowIncompleteJournal = false);
}

// Tries to acquire the exclusion shared by Cadenza processes in this profile.
public interface IAudioLocationOperationLock
{
    // Attempts to take the profile-wide lock immediately and returns a lease only when available.
    IAsyncDisposable? TryAcquire();
}
