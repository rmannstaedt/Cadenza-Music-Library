namespace MusicLibrary.Application.Models;

public sealed class DiscEditorModel
{
    public int Id { get; init; }

    public int DiscIndex { get; set; }

    public string Title { get; set; } = string.Empty;

    public string Label { get; set; } = string.Empty;

    public string Quality { get; set; } = string.Empty;

    public string NotesMarkdown { get; set; } = string.Empty;

    public IList<TrackEditorModel> Tracks { get; } = new List<TrackEditorModel>();
}
