using Cadenza.Application.Filesystem;

namespace Cadenza.Infrastructure.Persistence;

// Persists a physical audio file under its observed disc folder with an identity independent of a catalog track.
public sealed class AudioFileLocationEntity
{
    public long Id { get; set; }

    public long DiscFolderLocationId { get; set; }

    public DiscFolderLocationEntity DiscFolderLocation { get; set; } = null!;

    public int? PhysicalTrackIndex { get; set; }

    public string RelativeFilePath { get; set; } = string.Empty;

    public string RelativeFilePathKey { get; set; } = string.Empty;

    public AudioLocationStatus Status { get; set; }

    public DateTime? LastSeenUtc { get; set; }

    public DateTime? LastVerifiedUtc { get; set; }
}
