namespace MusicLibrary.Application.Abstractions;

/// <summary>
/// Performs one same-parent directory rename. Planning, authorization,
/// journaling, and verification remain outside this adapter.
/// </summary>
public interface IAudioFolderMutationAdapter
{
    Task RenameAsync(
        string sourcePath,
        string targetPath,
        CancellationToken cancellationToken = default);
}
