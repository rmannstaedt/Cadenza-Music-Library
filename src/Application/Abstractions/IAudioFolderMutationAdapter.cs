namespace Cadenza.Application.Abstractions;

// Gives the rename executor a single filesystem mutation to invoke after its journal is ready.
/// <summary>
/// Performs one same-parent directory rename. Planning, authorization,
/// journaling, and verification remain outside this adapter.
/// </summary>
public interface IAudioFolderMutationAdapter
{
    // Moves the selected directory within its parent after the execution service has verified the plan.
    Task RenameAsync(
        string sourcePath,
        string targetPath,
        CancellationToken cancellationToken = default);
}
