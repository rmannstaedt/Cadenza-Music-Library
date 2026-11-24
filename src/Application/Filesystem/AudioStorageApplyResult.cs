using Cadenza.Application.Options;

namespace Cadenza.Application.Filesystem;

public sealed record AudioStorageBinding(AudioStorageRoot Root, bool IsEnabled);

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
