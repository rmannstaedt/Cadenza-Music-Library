using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Options;

// Carries the profile's tier base paths before they are expanded into genre-specific storage roots.
public sealed class AudioStorageOptions
{
    public const string SectionName = "AudioStorage";

    public string CuratedBasePath { get; set; } = string.Empty;

    public string SecondaryBasePath { get; set; } = string.Empty;

    public string StagingBasePath { get; set; } = string.Empty;

    // Resolves a concrete storage role to its configured base path for root construction.
    public string GetBasePath(AudioStorageRootRole role) => role switch
    {
        AudioStorageRootRole.Curated => CuratedBasePath,
        AudioStorageRootRole.Secondary => SecondaryBasePath,
        AudioStorageRootRole.Staging => StagingBasePath,
        _ => throw new ArgumentOutOfRangeException(nameof(role))
    };
}
