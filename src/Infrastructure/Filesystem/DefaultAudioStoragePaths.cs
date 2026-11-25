using Cadenza.Application.Options;

namespace Cadenza.Infrastructure.Filesystem;

// Provides the historical workstation base paths used when building default host options.
public static class DefaultAudioStoragePaths
{
    public const string CuratedBasePath = @"F:\MUSIC";
    public const string SecondaryBasePath = @"F:\MUSIC - LESS GOOD";
    public const string StagingBasePath = @"F:\CD-RIP";

    // Creates a separate options instance for applying profile configuration over the defaults.
    public static AudioStorageOptions CreateOptions() => new()
    {
        CuratedBasePath = CuratedBasePath,
        SecondaryBasePath = SecondaryBasePath,
        StagingBasePath = StagingBasePath
    };
}
