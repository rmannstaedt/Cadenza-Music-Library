namespace MusicLibrary.Application.Models;

public sealed class TrackSelectionEditModel
{
    public IReadOnlyCollection<int> TrackIds { get; init; } = Array.Empty<int>();

    public bool ApplyDiscTitle { get; init; }

    public string DiscTitle { get; init; } = string.Empty;

    public bool ApplyDiscLabel { get; init; }

    public string DiscLabel { get; init; } = string.Empty;

    public bool ApplyDiscQuality { get; init; }

    public string DiscQuality { get; init; } = string.Empty;

    public bool ApplyDiscNotes { get; init; }

    public string DiscNotesMarkdown { get; init; } = string.Empty;

    public bool ApplyGenre { get; init; }

    public string Genre { get; init; } = string.Empty;

    public bool ApplyComposer { get; init; }

    public string Composer { get; init; } = string.Empty;

    public bool ApplyPerformedBy { get; init; }

    public string? PerformedBy { get; init; }

    public bool ApplyConductor { get; init; }

    public string? Conductor { get; init; }

    public bool ApplyOrchestra { get; init; }

    public string? Orchestra { get; init; }

    public bool ApplyFiledUnder { get; init; }

    public string? FiledUnder { get; init; }

    public bool ApplyTrackNotes { get; init; }

    public string TrackNotesMarkdown { get; init; } = string.Empty;

    public bool ApplyDiscIndex { get; init; }

    public int? DiscIndex { get; init; }
}
