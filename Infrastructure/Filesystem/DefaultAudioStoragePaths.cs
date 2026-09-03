using MusicLibrary.Application.Options;

namespace MusicLibrary.Infrastructure.Filesystem;

public static class DefaultAudioStoragePaths
{
    public const string CuratedBasePath = @"F:\MUSIC";
    public const string SecondaryBasePath = @"F:\MUSIC - LESS GOOD";
    public const string StagingBasePath = @"F:\CD-RIP";

    public static AudioStorageOptions CreateOptions() => new()
    {
        CuratedBasePath = CuratedBasePath,
        SecondaryBasePath = SecondaryBasePath,
        StagingBasePath = StagingBasePath
    };
}
