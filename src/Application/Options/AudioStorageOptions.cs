using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Options;

public sealed class AudioStorageOptions
{
    public const string SectionName = "AudioStorage";

    public string CuratedBasePath { get; set; } = string.Empty;

    public string SecondaryBasePath { get; set; } = string.Empty;

    public string StagingBasePath { get; set; } = string.Empty;

    public string GetBasePath(AudioStorageRootRole role) => role switch
    {
        AudioStorageRootRole.Curated => CuratedBasePath,
        AudioStorageRootRole.Secondary => SecondaryBasePath,
        AudioStorageRootRole.Staging => StagingBasePath,
        _ => throw new ArgumentOutOfRangeException(nameof(role))
    };
}
