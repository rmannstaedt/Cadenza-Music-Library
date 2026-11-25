using Cadenza.Application.Filesystem;
using Cadenza.Application.Options;

namespace Cadenza.Presentation.Services;

// Formats storage verification, role handover, and unavailable-folder evidence for the dialogs and persistent error box.
public static class AudioStorageMessages
{
    // Shows the base path actually accepted by SQL or its unverified state in settings.
    public static string DescribeEffectivePath(AudioStorageApplyResult storage, AudioStorageRootRole role) =>
        storage.CommittedBindings is null
            ? "unverified"
            : DescribePaths(GetPaths(storage.EffectiveRoots, role));

    // Identifies a base path moving between roles so the user can review its effect before saving.
    public static string[] DescribeHandovers(AudioStorageApplyResult storage, AudioStorageOptions requested)
    {
        var bindings = storage.CommittedBindings ?? [];
        var messages = new List<string>();
        foreach (var receivingRole in Enum.GetValues<AudioStorageRootRole>())
        {
            var path = requested.GetBasePath(receivingRole);
            if (string.IsNullOrWhiteSpace(path))
            {
                continue;
            }

            var normalized = AudioStorageRootBinding.Normalize(path);
            var previous = bindings.Where(binding => string.Equals(
                AudioGenreStorageCatalog.GetGenreBasePath(binding.Root), normalized, StringComparison.OrdinalIgnoreCase))
                .ToArray();
            var active = previous.Where(binding => binding.IsEnabled).ToArray();
            var owners = active.Length == 0 ? previous : active;
            if (owners.Any(binding => binding.Root.Role == receivingRole) || owners.Length == 0)
            {
                continue;
            }

            var priorTiers = string.Join(" and ", owners.Select(binding => binding.Root.Role)
                .Distinct().Select(AudioGenreStorageCatalog.GetTierName));
            var receivingTier = AudioGenreStorageCatalog.GetTierName(receivingRole);
            messages.Add($"After restart, '{path}' will be assigned to {receivingTier}. Its previous tier was {priorTiers}.");
        }

        return messages.ToArray();
    }

    // Summarizes failed configuration or unavailable effective roots for the application-level error box.
    public static string? BuildPersistentErrors(
        AudioStorageApplyResult? storage,
        IReadOnlyCollection<AudioStorageRoot> roots)
    {
        var messages = new List<string>();
        if (storage?.FailureMessage is { } reason)
        {
            foreach (var role in Enum.GetValues<AudioStorageRootRole>())
            {
                var path = storage.Requested.GetBasePath(role);
                var committed = GetPaths(storage.EffectiveRoots, role);
                if (storage.CommittedBindings is not null && MatchesRequest(path, committed))
                {
                    continue;
                }

                var tier = AudioGenreStorageCatalog.GetTierName(role);
                var effective = DescribeEffectivePath(storage, role);
                messages.Add($"{tier} requested {DisplayRequestedPath(path)}. Current SQL folder is {effective}.");
            }

            messages.Add(reason);
        }

        foreach (var group in roots.Where(root => root.IsUnavailable).GroupBy(
                     root => (root.Role, Base: AudioGenreStorageCatalog.GetGenreBasePath(root) ?? root.RootPath),
                     new OfflinePathComparer()))
        {
            var tier = AudioGenreStorageCatalog.GetTierName(group.Key.Role);
            var root = group.First();
            var count = group.Count();
            messages.Add(count == 1
                ? $"{tier} audio folder unavailable at '{root.RootPath}'."
                : $"{tier} has {count} unavailable audio folders under '{group.Key.Base}'.");
        }

        return messages.Count == 0 ? null : string.Join(Environment.NewLine, messages);
    }

    private static string[] GetPaths(IEnumerable<AudioStorageRoot> roots, AudioStorageRootRole role) =>
        roots.Where(root => root.Role == role)
            .Select(root => AudioGenreStorageCatalog.GetGenreBasePath(root) ?? root.RootPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    private static string DescribePaths(string[] paths) =>
        paths.Length == 0 ? "disabled" : string.Join(", ", paths.Select(path => $"'{path}'"));

    private static string DisplayRequestedPath(string path) =>
        string.IsNullOrWhiteSpace(path) ? "disabled" : $"'{path}'";

    private static bool MatchesRequest(string requested, string[] committed)
    {
        if (string.IsNullOrWhiteSpace(requested))
        {
            return committed.Length == 0;
        }

        return committed.Length == 1
            && AudioStorageRootBinding.TryNormalizeAbsolutePath(requested.Trim(), out var normalized)
            && string.Equals(normalized, committed[0], StringComparison.OrdinalIgnoreCase);
    }

    // Deduplicates unavailable genres that share one Windows base path within a tier.
    private sealed class OfflinePathComparer : IEqualityComparer<(AudioStorageRootRole Role, string Base)>
    {
        public bool Equals((AudioStorageRootRole Role, string Base) x, (AudioStorageRootRole Role, string Base) y) =>
            x.Role == y.Role && StringComparer.OrdinalIgnoreCase.Equals(x.Base, y.Base);

        public int GetHashCode((AudioStorageRootRole Role, string Base) value) =>
            HashCode.Combine(value.Role, StringComparer.OrdinalIgnoreCase.GetHashCode(value.Base));
    }
}
