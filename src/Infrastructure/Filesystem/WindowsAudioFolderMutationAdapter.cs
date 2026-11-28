using Cadenza.Application.Abstractions;

namespace Cadenza.Infrastructure.Filesystem;

// Performs the one Windows directory move approved by the journaled rename workflow.
public sealed class WindowsAudioFolderMutationAdapter : IAudioFolderMutationAdapter
{
    // Verifies that both paths share a parent and then submits the physical rename.
    public Task RenameAsync(
        string sourcePath,
        string targetPath,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(sourcePath));
            var target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(targetPath));
            var sourceParent = Path.GetDirectoryName(source);
            var targetParent = Path.GetDirectoryName(target);
            if (string.IsNullOrEmpty(sourceParent)
                || !string.Equals(sourceParent, targetParent, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Folder transformations must be same-parent renames.");
            }

            if (!Directory.Exists(source))
            {
                throw new DirectoryNotFoundException($"The source folder no longer exists: {source}");
            }

            if (Directory.Exists(target) || File.Exists(target))
            {
                throw new IOException($"The target path already exists: {target}");
            }

            Directory.Move(source, target);
        }, cancellationToken);
    }
}
