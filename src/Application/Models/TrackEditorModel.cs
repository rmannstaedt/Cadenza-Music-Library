namespace Cadenza.Application.Models;

// Holds a track edit draft, including whether the save should apply its genre and which insert it represents.
public sealed class TrackEditorModel
{
    public int Id { get; init; }

    public int DiscId { get; init; }

    public Guid? InsertPortableId { get; set; }

    public string Genre { get; set; } = string.Empty;

    // An explicit editor save can leave the stored genre alone even if its copy is older.
    public bool? ApplyGenre { get; set; }

    public string Composer { get; set; } = string.Empty;

    public string? Opus { get; set; }

    public string Title { get; set; } = string.Empty;

    public string? Conductor { get; set; }

    public string? Orchestra { get; set; }

    public string? PerformedBy { get; set; }

    public string NotesMarkdown { get; set; } = string.Empty;
}
