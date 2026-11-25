namespace Cadenza.Domain.Entities;

using Cadenza.Domain.Enums;

// Represents a catalog track within a disc. DiscId links its metadata to the disc independently of a physical audio file.
public sealed class Track
{
    public int Id { get; set; }
    public Guid PortableId { get; init; } = Guid.NewGuid();

    public int TrackIndex { get; set; }

    public int DiscId { get; set; }

    public Disc Disc { get; set; } = null!;

    public TrackGenre Genre { get; set; } = TrackGenre.Unknown;

    public string Composer { get; set; } = string.Empty;

    public string? Opus { get; set; }

    public string Title { get; set; } = string.Empty;

    public string? Conductor { get; set; }

    public string? Orchestra { get; set; }

    public string? PerformedBy { get; set; }

    public string NotesMarkdown { get; set; } = string.Empty;

    public DateTime LastModified { get; set; }
}
