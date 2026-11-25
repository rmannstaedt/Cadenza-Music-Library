using Cadenza.Application.Filesystem;
using Microsoft.EntityFrameworkCore;

namespace Cadenza.Infrastructure.Persistence;

// Retains older parent observations as history when a more specific source acquires their paths.
internal static class NestedSourceObservations
{
    public static async Task MarkStaleAsync(
        CadenzaDbContext context, IEnumerable<string> addedPaths, IReadOnlyCollection<AudioStorageRootEntity> retained,
        CancellationToken cancellationToken)
    {
        foreach (var path in addedPaths)
        {
            foreach (var parent in retained.Where(root => AudioSourceTopology.IsInsideOrSame(path, root.RootPath)
                && !path.Equals(root.RootPath, StringComparison.OrdinalIgnoreCase)))
            {
                var relative = Path.GetRelativePath(parent.RootPath, path);
                var prefix = relative + "\\";
                await context.UnmatchedAudioLocations.Where(location => location.AudioStorageRootId == parent.Id
                        && (location.RelativePath == relative || location.RelativePath.StartsWith(prefix)))
                    .ExecuteDeleteAsync(cancellationToken);
                await context.AudioFileLocations
                    .Where(file => file.DiscFolderLocation.AudioStorageRootId == parent.Id
                        && (file.DiscFolderLocation.RelativeFolderPath + "\\" + file.RelativeFilePath).StartsWith(prefix)
                        && (file.Status == AudioLocationStatus.Known || file.Status == AudioLocationStatus.Unverified))
                    .ExecuteUpdateAsync(update => update.SetProperty(file => file.Status, AudioLocationStatus.Stale)
                        .SetProperty(file => file.LastVerifiedUtc, (DateTime?)null), cancellationToken);
                await context.DiscFolderLocations
                    .Where(folder => folder.AudioStorageRootId == parent.Id
                        && (folder.RelativeFolderPath == relative || folder.RelativeFolderPath.StartsWith(prefix))
                        && (folder.Status == AudioLocationStatus.Known || folder.Status == AudioLocationStatus.Unverified))
                    .ExecuteUpdateAsync(update => update.SetProperty(folder => folder.Status, AudioLocationStatus.Stale)
                        .SetProperty(folder => folder.LastVerifiedUtc, (DateTime?)null), cancellationToken);
            }
        }
    }
}
