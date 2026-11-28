using Cadenza.Application.Abstractions;

namespace Cadenza.Infrastructure.Filesystem;

// Holds an exclusive Windows handle so the OS releases the lease even after a process exits abruptly.
public sealed class WindowsAudioLocationOperationLock(string coordinationDirectory) : IAudioLocationOperationLock
{
    private const int SharingViolation = 32;
    private const int LockViolation = 33;
    private readonly string lockPath = Path.Combine(coordinationDirectory, "audio-locations.lock");

    // Takes the exclusive Windows file handle used as the profile-wide lease and reports ordinary contention.
    public IAsyncDisposable? TryAcquire()
    {
        Directory.CreateDirectory(coordinationDirectory);
        try
        {
            return new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException exception) when ((exception.HResult & 0xffff) is SharingViolation or LockViolation)
        {
            return null;
        }
    }
}
