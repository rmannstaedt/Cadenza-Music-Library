namespace Cadenza.Infrastructure.Persistence;

// Stores the verified default Music index position of a catalog track within its disc.
internal sealed class MusicIndexTrackPosition
{
    public int TrackId { get; init; }
    public int DiscId { get; init; }
    public int DisplayPosition { get; init; }
    public DateTime TrackLastModified { get; init; }
    public byte[] OrderVersion { get; init; } = [];
}
