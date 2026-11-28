using System.Runtime.CompilerServices;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;

namespace Cadenza.Presentation.Services;

// Builds storage warnings from committed file references and keeps the folder views on the same warning rule.
public static class AudioStorageMessages
{
    // The file inventory is immutable and several visible views can share the same published snapshot.
    private static readonly ConditionalWeakTable<AudioLocationSnapshotState, HashSet<string>> SavedFileRoots = new();

    public static string? BuildPersistentErrors(
        AudioSourceStartupState? storage,
        AudioLocationSnapshotState? snapshot,
        AudioTierLabels? labels = null)
    {
        var roots = snapshot?.Roots ?? storage?.EffectiveRoots ?? [];
        var messages = new List<string>();
        if (storage?.FailureMessage is { } reason)
        {
            messages.Add(reason);
        }
        if (storage?.Review is { } review && !review.IsResolved(roots))
        {
            messages.Add(review.Message);
        }

        foreach (var group in roots.Where(root => root.IsUnavailable && snapshot is not null && HasSavedAudioFiles(snapshot, root.Key))
                     .GroupBy(root => (root.Role, Base: AudioGenreStorageCatalog.GetGenreBasePath(root) ?? root.RootPath),
                         new OfflinePathComparer()))
        {
            var tier = (labels ?? AudioTierLabels.Default).For(group.Key.Role);
            var root = group.First();
            var count = group.Count();
            messages.Add(count == 1
                ? $"{tier} audio folder unavailable at '{root.RootPath}'."
                : $"{tier} has {count} unavailable audio folders under '{group.Key.Base}'.");
        }

        return messages.Count == 0 ? null : string.Join(Environment.NewLine, messages);
    }

    internal static bool ShouldReportScanIssue(AudioLocationSnapshotState snapshot, string rootKey, AudioLocationScanIssue issue) =>
        issue.Code != AudioLocationScanIssue.MissingRootCode || HasSavedAudioFiles(snapshot, rootKey);

    private static bool HasSavedAudioFiles(AudioLocationSnapshotState snapshot, string rootKey) =>
        SavedFileRoots.GetValue(snapshot, static state => state.AudioFileLocations.Select(file => file.DiscLocation.RootKey)
            .Concat(state.UnmatchedLocations.Where(location => !location.IsFolder).Select(location => location.RootKey))
            .ToHashSet(StringComparer.OrdinalIgnoreCase)).Contains(rootKey);

    // Groups unavailable legacy folders sharing a Windows base path within a tier.
    private sealed class OfflinePathComparer : IEqualityComparer<(AudioStorageRootRole Role, string Base)>
    {
        public bool Equals((AudioStorageRootRole Role, string Base) x, (AudioStorageRootRole Role, string Base) y) =>
            x.Role == y.Role && StringComparer.OrdinalIgnoreCase.Equals(x.Base, y.Base);

        public int GetHashCode((AudioStorageRootRole Role, string Base) value) =>
            HashCode.Combine(value.Role, StringComparer.OrdinalIgnoreCase.GetHashCode(value.Base));
    }
}
