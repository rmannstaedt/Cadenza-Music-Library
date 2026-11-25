namespace Cadenza.Application.Models;

// Holds an editable disc draft and its tracks apart from the persisted aggregate.
public sealed class DiscEditorModel
{
    public int Id { get; init; }

    public Guid? InsertPortableId { get; set; }

    public int DiscIndex { get; set; }

    public string Media { get; set; } = "CD";

    public string Title { get; set; } = string.Empty;

    public string Label { get; set; } = string.Empty;

    public string Quality { get; set; } = string.Empty;

    public string? FiledUnder { get; set; }

    public string FileFormat { get; set; } = string.Empty;

    public string? FileSampleRate { get; set; }

    public string? FileBitDepth { get; set; }

    public string? FileCodec { get; set; }

    public string? FileBitRate { get; set; }

    public string NotesMarkdown { get; set; } = string.Empty;

    public IList<TrackEditorModel> Tracks { get; } = new List<TrackEditorModel>();
}
