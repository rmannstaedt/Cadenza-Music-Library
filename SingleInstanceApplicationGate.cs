using System.Threading;

namespace MusicLibrary;

internal sealed class SingleInstanceApplicationGate : IDisposable
{
    private Mutex? ownedMutex;

    public SingleInstanceApplicationGate(string mutexName)
    {
        if (string.IsNullOrWhiteSpace(mutexName))
        {
            throw new ArgumentException("A mutex name is required.", nameof(mutexName));
        }

        var mutex = new Mutex(initiallyOwned: true, mutexName, out var createdNew);
        if (!createdNew)
        {
            mutex.Dispose();
            return;
        }

        ownedMutex = mutex;
        IsPrimaryInstance = true;
    }

    public bool IsPrimaryInstance { get; }

    public void Dispose()
    {
        var mutex = Interlocked.Exchange(ref ownedMutex, null);
        if (mutex is null)
        {
            return;
        }

        try
        {
            mutex.ReleaseMutex();
        }
        finally
        {
            mutex.Dispose();
        }
    }
}
