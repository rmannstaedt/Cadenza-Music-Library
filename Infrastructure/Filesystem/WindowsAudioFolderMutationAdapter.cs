using MusicLibrary.Application.Abstractions;

namespace MusicLibrary.Infrastructure.Filesystem;

public sealed class WindowsAudioFolderMutationAdapter : IAudioFolderMutationAdapter
{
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
