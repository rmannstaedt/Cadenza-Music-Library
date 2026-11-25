using Cadenza.Application.Filesystem;
using Cadenza.Infrastructure.Filesystem;
using Microsoft.EntityFrameworkCore;

namespace Cadenza.Infrastructure.Persistence;

// Updates the rebuildable Unknown inventory inside a successful audio scan transaction.
internal static class UnmatchedAudioLocationReconciler
{
    public static async Task ReconcileAsync(
        CadenzaDbContext context,
        int rootId,
        AudioLocationScanScope scope,
        AudioLocationScanResult scan,
        IReadOnlyDictionary<string, DiscFolderLocationEntity> reconciledDiscs,
        CancellationToken cancellationToken)
    {
        var existing = await context.UnmatchedAudioLocations.Where(location => location.AudioStorageRootId == rootId)
            .ToDictionaryAsync(location => location.RelativePathKey, cancellationToken);
        var observedKeys = new HashSet<string>(StringComparer.Ordinal);
        var missingCatalogFolders = reconciledDiscs.Values.Where(folder => !folder.DiscId.HasValue).ToHashSet();
        var numberedFoldersWithFiles = new HashSet<DiscFolderLocationEntity>();
        var fullScan = scope == AudioLocationScanScope.Root;
        var positivelyReplaced = new HashSet<string>(StringComparer.Ordinal);

        if (fullScan)
        {
            foreach (var path in scan.LooseAudioFilePaths)
            {
                Observe(path, null, isFolder: false);
            }
        }

        // Selected scans can replace an observation they saw, but cannot infer absence elsewhere.
        var filesToCheck = missingCatalogFolders.Count > 0 || (!fullScan && existing.Count > 0)
            ? scan.AudioFileLocations
            : [];
        foreach (var file in filesToCheck)
        {
            var folderKey = AudioPathKey.Create(file.DiscLocation.RelativeFolderPath);
            if (!reconciledDiscs.TryGetValue(folderKey, out var folder))
            {
                continue;
            }
            if (missingCatalogFolders.Contains(folder))
            {
                numberedFoldersWithFiles.Add(folder);
                Observe(Path.Combine(folder.RelativeFolderPath, file.RelativeFilePath), folder.ObservedDiscIndex, isFolder: false);
            }
            else if (!fullScan && existing.Count > 0)
            {
                positivelyReplaced.Add(AudioPathKey.Create(Path.Combine(folder.RelativeFolderPath, file.RelativeFilePath)));
            }
        }

        foreach (var (key, folder) in reconciledDiscs)
        {
            if (missingCatalogFolders.Contains(folder) && !numberedFoldersWithFiles.Contains(folder))
            {
                Observe(folder.RelativeFolderPath, folder.ObservedDiscIndex, isFolder: true);
            }
            else if (!fullScan)
            {
                positivelyReplaced.Add(key);
            }
        }

        context.UnmatchedAudioLocations.RemoveRange(existing.Where(entry =>
            !observedKeys.Contains(entry.Key) && (fullScan || positivelyReplaced.Contains(entry.Key))).Select(entry => entry.Value));

        void Observe(string path, int? observedDiscIndex, bool isFolder)
        {
            var key = AudioPathKey.Create(path);
            observedKeys.Add(key);
            if (!existing.TryGetValue(key, out var location))
            {
                location = new UnmatchedAudioLocationEntity { AudioStorageRootId = rootId, RelativePathKey = key };
                existing.Add(key, location);
                context.UnmatchedAudioLocations.Add(location);
            }

            if (location.RelativePath.Length > 0 && !string.Equals(location.RelativePath, path, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Two different audio paths have the same path key: '{location.RelativePath}' and '{path}'.");
            }
            location.RelativePath = path;
            location.ObservedDiscIndex = observedDiscIndex;
            location.IsFolder = isFolder;
            location.LastSeenUtc = scan.StartedAtUtc;
        }
    }
}
