using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Abstractions;

/// <summary>
/// Owns the immutable session view of SQL filepath state shared by Folder Tree
/// and the editor.
/// </summary>
public interface IAudioLocationSnapshot
{
    AudioLocationSnapshotState Current { get; }

    event EventHandler<AudioLocationSnapshotPublishedEventArgs>? Published;

    Task RefreshAsync(CancellationToken cancellationToken = default);
}
