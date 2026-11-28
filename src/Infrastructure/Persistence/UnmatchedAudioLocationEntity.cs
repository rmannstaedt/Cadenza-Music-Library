namespace Cadenza.Infrastructure.Persistence;

// Stores the last successful discovery of audio that has no catalog disc identity.
internal sealed class UnmatchedAudioLocationEntity
{
    public int AudioStorageRootId { get; set; }

    public AudioStorageRootEntity AudioStorageRoot { get; set; } = null!;

    public string RelativePathKey { get; set; } = string.Empty;

    public string RelativePath { get; set; } = string.Empty;

    public int? ObservedDiscIndex { get; set; }

    public bool IsFolder { get; set; }

    public DateTime LastSeenUtc { get; set; }
}
