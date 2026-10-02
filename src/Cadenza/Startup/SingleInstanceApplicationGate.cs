using System.Threading;

namespace Cadenza;

internal sealed class SingleInstanceApplicationGate : IDisposable
{
    private Mutex[]? ownedMutexes;

    public SingleInstanceApplicationGate(params string[] mutexNames)
    {
        ArgumentNullException.ThrowIfNull(mutexNames);
        if (mutexNames.Length == 0 || mutexNames.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("At least one nonblank mutex name is required.", nameof(mutexNames));
        }

        var acquired = new List<Mutex>(mutexNames.Length);
        try
        {
            foreach (var mutexName in mutexNames)
            {
                var mutex = new Mutex(initiallyOwned: true, mutexName, out var createdNew);
                if (!createdNew)
                {
                    mutex.Dispose();
                    return;
                }

                acquired.Add(mutex);
            }

            ownedMutexes = acquired.ToArray();
            IsPrimaryInstance = true;
        }
        finally
        {
            if (!IsPrimaryInstance)
            {
                Release(acquired);
            }
        }
    }

    public bool IsPrimaryInstance { get; }

    public void Dispose()
    {
        var mutexes = Interlocked.Exchange(ref ownedMutexes, null);
        if (mutexes is not null)
        {
            Release(mutexes);
        }
    }

    private static void Release(IEnumerable<Mutex> mutexes)
    {
        foreach (var mutex in mutexes.Reverse())
        {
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
}
