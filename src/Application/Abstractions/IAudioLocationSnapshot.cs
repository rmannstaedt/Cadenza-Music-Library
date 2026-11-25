using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

// Gives browse and edit workflows one last-known, versioned view of catalog filepath evidence.
/// <summary>
/// Owns the immutable session view of SQL filepath state shared by Folder Tree
/// and the editor.
/// </summary>
public interface IAudioLocationSnapshot
{
    AudioLocationSnapshotState Current { get; }

    event EventHandler<AudioLocationSnapshotPublishedEventArgs>? Published;

    // Reloads committed evidence and publishes a new snapshot to existing subscribers.
    Task RefreshAsync(CancellationToken cancellationToken = default);
}
