namespace Cadenza.Application.Models;

// Carries explicit field-change choices separately from their values so a batch can distinguish clearing from leaving a field.
public sealed class TrackSelectionEditModel
{
    public IReadOnlyCollection<int> TrackIds { get; init; } = Array.Empty<int>();

    public bool ApplyDiscTitle { get; init; }

    public string DiscTitle { get; init; } = string.Empty;

    public bool ApplyDiscMedia { get; init; }

    public string DiscMedia { get; init; } = "CD";

    public bool ApplyDiscLabel { get; init; }

    public string DiscLabel { get; init; } = string.Empty;

    public bool ApplyDiscQuality { get; init; }

    public string DiscQuality { get; init; } = string.Empty;

    public bool ApplyDiscFiledUnder { get; init; }

    public string? DiscFiledUnder { get; init; }

    public bool ApplyDiscFileFormat { get; init; }

    public string DiscFileFormat { get; init; } = string.Empty;

    public bool ApplyDiscFileSampleRate { get; init; }

    public string? DiscFileSampleRate { get; init; }

    public bool ApplyDiscFileBitDepth { get; init; }

    public string? DiscFileBitDepth { get; init; }

    public bool ApplyDiscFileCodec { get; init; }

    public string? DiscFileCodec { get; init; }

    public bool ApplyDiscFileBitRate { get; init; }

    public string? DiscFileBitRate { get; init; }

    public bool ApplyDiscNotes { get; init; }

    public string DiscNotesMarkdown { get; init; } = string.Empty;

    public bool ApplyGenre { get; init; }

    public string Genre { get; init; } = string.Empty;

    public bool ApplyComposer { get; init; }

    public string Composer { get; init; } = string.Empty;

    public bool ApplyTrackTitle { get; init; }

    public string TrackTitle { get; init; } = string.Empty;

    public bool ApplyTrackOpus { get; init; }

    public string? TrackOpus { get; init; }

    public bool ApplyPerformedBy { get; init; }

    public string? PerformedBy { get; init; }

    public bool ApplyConductor { get; init; }

    public string? Conductor { get; init; }

    public bool ApplyOrchestra { get; init; }

    public string? Orchestra { get; init; }

    public bool ApplyTrackNotes { get; init; }

    public string TrackNotesMarkdown { get; init; } = string.Empty;

    public bool ApplyDiscIndex { get; init; }

    public int? DiscIndex { get; init; }
}
