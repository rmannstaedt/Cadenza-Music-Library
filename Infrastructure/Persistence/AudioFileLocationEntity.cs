using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Infrastructure.Persistence;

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
