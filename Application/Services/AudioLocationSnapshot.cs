using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Application.Services;

public sealed class AudioLocationSnapshot : IAudioLocationSnapshot
{
    private readonly IAudioFileLocationRepository repository;
    private readonly SemaphoreSlim refreshGate = new(1, 1);
    private AudioLocationSnapshotState current = AudioLocationSnapshotState.Empty;

    public AudioLocationSnapshot(IAudioFileLocationRepository repository)
    {
        this.repository = repository;
    }

    public AudioLocationSnapshotState Current => Volatile.Read(ref current);

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        await refreshGate.WaitAsync(cancellationToken);

        try
        {
            var loaded = await repository.LoadSnapshotAsync(cancellationToken);
            Volatile.Write(ref current, loaded);
        }
        finally
        {
            refreshGate.Release();
        }
    }
}
