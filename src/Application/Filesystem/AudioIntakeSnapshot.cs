namespace Cadenza.Application.Filesystem;

// Describes whether the configured NEW intake could be checked.
public enum AudioIntakeStatus
{
    NotScanned,
    Disabled,
    Available,
    Unavailable
}

// Holds file paths relative to the intake directory, without catalog identities.
public sealed record AudioIntakeState(
    AudioIntakeStatus Status,
    string? RootPath,
    IReadOnlyList<string> RelativeFilePaths)
{
    public static AudioIntakeState NotScanned { get; } = new(AudioIntakeStatus.NotScanned, null, []);
}

// Reads the workstation's intake folder through an infrastructure adapter.
public interface IAudioIntakeReader
{
    // Reads the staging intake inventory for publication to the session's NEW views.
    Task<AudioIntakeState> ReadAsync(CancellationToken cancellationToken);
}

// Publishes one complete, session-local observation of the unprocessed files.
public sealed class AudioIntakeSnapshot(IAudioIntakeReader reader) : IDisposable
{
    private readonly SemaphoreSlim refreshGate = new(1);
    private AudioIntakeState current = AudioIntakeState.NotScanned;

    public AudioIntakeState Current => Volatile.Read(ref current);

    public event EventHandler? Published;

    // Serializes intake refreshes and publishes one complete inventory to all subscribed workspaces.
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        await refreshGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var result = await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            Volatile.Write(ref current, result);
        }
        finally
        {
            refreshGate.Release();
        }

        var handlers = Published;
        if (handlers is null)
        {
            return;
        }

        foreach (EventHandler handler in handlers.GetInvocationList())
        {
            try
            {
                handler(this, EventArgs.Empty);
            }
            catch (Exception)
            {
                // The complete observation remains available to other consumers.
            }
        }
    }

    // Releases the gate owned by the session-scoped intake snapshot.
    public void Dispose() => refreshGate.Dispose();
}
