using MusicLibrary.Application.Filesystem;
using MusicLibrary.Domain.Entities;

namespace MusicLibrary.Infrastructure.Persistence;

public sealed class TrackFileLocationEntity
{
    public long Id { get; set; }

    public int? TrackId { get; set; }

    public Track? Track { get; set; }

    public long DiscFileLocationId { get; set; }

    public DiscFileLocationEntity DiscFileLocation { get; set; } = null!;

    public int ObservedTrackIndex { get; set; }

    public string RelativeFilePath { get; set; } = string.Empty;

    public string RelativeFilePathKey { get; set; } = string.Empty;

    public bool IsPreferred { get; set; }

    public AudioLocationStatus Status { get; set; }

    public DateTime? LastSeenUtc { get; set; }

    public DateTime? LastVerifiedUtc { get; set; }
}
