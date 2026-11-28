namespace Cadenza.Domain.Entities;

using Cadenza.Domain.Enums;

// Owns the catalog number, shared metadata, and tracks for a disc. Track relationships use its internal Id.
public sealed class Disc
{
    public int Id { get; set; }
    public Guid PortableId { get; init; } = Guid.NewGuid();

    public int DiscIndex { get; set; }

    public DiscMedia Media { get; set; } = DiscMedia.CD;

    public string Title { get; set; } = string.Empty;

    public string Label { get; set; } = string.Empty;

    public DiscQuality Quality { get; set; } = DiscQuality.Unknown;

    public string? FiledUnder { get; set; }

    public DiscFileFormat FileFormat { get; set; } = DiscFileFormat.Unknown;

    public string? FileSampleRate { get; set; }

    public string? FileBitDepth { get; set; }

    public string? FileCodec { get; set; }

    public string? FileBitRate { get; set; }

    public string NotesMarkdown { get; set; } = string.Empty;

    public DateTime LastModified { get; set; }

    public ICollection<Track> Tracks { get; } = new List<Track>();
}
