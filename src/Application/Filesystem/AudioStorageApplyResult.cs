using Cadenza.Application.Options;

namespace Cadenza.Application.Filesystem;

// Pairs a persisted root with its enabled state so inactive history can remain available to recovery.
public sealed record AudioStorageBinding(AudioStorageRoot Root, bool IsEnabled);

// Separates requested settings from verified SQL bindings so the UI follows the roots actually applied.
public sealed record AudioStorageApplyResult(
    AudioStorageOptions Requested,
    IReadOnlyList<AudioStorageBinding>? CommittedBindings,
    string? FailureMessage)
{
    public IReadOnlyList<AudioStorageRoot> EffectiveRoots { get; } = CommittedBindings?
        .Where(binding => binding.IsEnabled).Select(binding => binding.Root).ToArray() ?? [];

    public string? EffectiveStagingBasePath
    {
        get
        {
            var paths = EffectiveRoots.Where(root => root.Role == AudioStorageRootRole.Staging)
                .Select(AudioGenreStorageCatalog.GetGenreBasePath)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            return paths.Length == 1 ? paths[0] : null;
        }
    }
}
