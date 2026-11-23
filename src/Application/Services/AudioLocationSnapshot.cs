using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Services;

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

    public event EventHandler<AudioLocationSnapshotPublishedEventArgs>? Published;

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        AudioLocationSnapshotState published;
        await refreshGate.WaitAsync(cancellationToken);

        try
        {
            var loaded = await repository.LoadSnapshotAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            published = loaded with { Version = Current.Version + 1 };
            Volatile.Write(ref current, published);
        }
        finally
        {
            refreshGate.Release();
        }

        NotifyPublished(published);
    }

    private void NotifyPublished(AudioLocationSnapshotState state)
    {
        var handlers = Published;
        if (handlers is null || Current.Version != state.Version)
        {
            return;
        }

        var args = new AudioLocationSnapshotPublishedEventArgs(state);
        foreach (EventHandler<AudioLocationSnapshotPublishedEventArgs> handler in handlers.GetInvocationList())
        {
            try
            {
                handler(this, args);
            }
            catch (Exception)
            {
                // An observer cannot roll back an already published version or suppress other observers.
            }
        }
    }
}
