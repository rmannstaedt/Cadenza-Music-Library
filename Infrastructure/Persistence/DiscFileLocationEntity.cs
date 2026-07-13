using MusicLibrary.Application.Filesystem;
using MusicLibrary.Domain.Entities;

namespace MusicLibrary.Infrastructure.Persistence;

public sealed class DiscFileLocationEntity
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

    public ICollection<TrackFileLocationEntity> TrackLocations { get; } = [];
}
