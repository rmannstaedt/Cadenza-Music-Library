using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;

namespace Cadenza.Presentation.Services;

// Builds application-wide messages from verified audio sources and any outstanding adoption decision.
public static class AudioStorageMessages
{
    public static string? BuildPersistentErrors(
        AudioSourceStartupState? storage,
        IReadOnlyCollection<AudioStorageRoot> roots,
        AudioTierLabels? labels = null)
    {
        var messages = new List<string>();
        if (storage?.FailureMessage is { } reason)
        {
            messages.Add(reason);
        }
        if (storage?.Review is { } review && !review.IsResolved(roots))
        {
            messages.Add(review.Message);
        }

        foreach (var group in roots.Where(root => root.IsUnavailable)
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

    // Groups unavailable legacy folders sharing a Windows base path within a tier.
    private sealed class OfflinePathComparer : IEqualityComparer<(AudioStorageRootRole Role, string Base)>
    {
        public bool Equals((AudioStorageRootRole Role, string Base) x, (AudioStorageRootRole Role, string Base) y) =>
            x.Role == y.Role && StringComparer.OrdinalIgnoreCase.Equals(x.Base, y.Base);

        public int GetHashCode((AudioStorageRootRole Role, string Base) value) =>
            HashCode.Combine(value.Role, StringComparer.OrdinalIgnoreCase.GetHashCode(value.Base));
    }
}
