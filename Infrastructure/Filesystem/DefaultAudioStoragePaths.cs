using MusicLibrary.Application.Options;

namespace MusicLibrary.Infrastructure.Filesystem;

public static class DefaultAudioStoragePaths
{
    public const string CuratedBasePath = @"F:\MUSIC";
    public const string SecondaryBasePath = @"F:\MUSIC - LESS GOOD";
    public const string StagingBasePath = @"F:\CD-RIP";

    public static void ApplyMissing(AudioStorageOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(options.CuratedBasePath))
        {
            options.CuratedBasePath = CuratedBasePath;
        }

        if (string.IsNullOrWhiteSpace(options.SecondaryBasePath))
        {
            options.SecondaryBasePath = SecondaryBasePath;
        }

        if (string.IsNullOrWhiteSpace(options.StagingBasePath))
        {
            options.StagingBasePath = StagingBasePath;
        }
    }

    public static AudioStorageOptions CreateOptions() => new()
    {
        CuratedBasePath = CuratedBasePath,
        SecondaryBasePath = SecondaryBasePath,
        StagingBasePath = StagingBasePath
    };
}
