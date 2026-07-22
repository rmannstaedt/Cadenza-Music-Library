namespace MusicLibrary.Application.Options;

public sealed class AudioStorageOptions
{
    public const string SectionName = "AudioStorage";

    public string CuratedBasePath { get; set; } = string.Empty;

    public string SecondaryBasePath { get; set; } = string.Empty;

    public string StagingBasePath { get; set; } = string.Empty;
}
