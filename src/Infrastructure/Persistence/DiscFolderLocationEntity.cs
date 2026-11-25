using Cadenza.Application.Filesystem;
using Cadenza.Domain.Entities;

namespace Cadenza.Infrastructure.Persistence;

// Persists a root-relative disc occurrence with its observed catalog number and independently linked audio files.
public sealed class DiscFolderLocationEntity
{
    public long Id { get; set; }

    public int? DiscId { get; set; }

    public Disc? Disc { get; set; }

    public int ObservedDiscIndex { get; set; }

    public int AudioStorageRootId { get; set; }

    public AudioStorageRootEntity AudioStorageRoot { get; set; } = null!;

    public string RelativeFolderPath { get; set; } = string.Empty;

    public string RelativeFolderPathKey { get; set; } = string.Empty;

    public string? SegmentSuffix { get; set; }

    public AudioFolderNamingFormat NamingFormat { get; set; }

    public AudioLocationStatus Status { get; set; }

    public DateTime? LastSeenUtc { get; set; }

    public DateTime? LastVerifiedUtc { get; set; }

    public ICollection<AudioFileLocationEntity> AudioFiles { get; } = [];
}
