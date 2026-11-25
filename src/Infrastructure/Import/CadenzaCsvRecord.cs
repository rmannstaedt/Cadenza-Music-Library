namespace Cadenza.Infrastructure.Import;

// Holds normalized columns for one CSV row before it is mapped into a catalog aggregate.
internal sealed class CadenzaCsvRecord
{
    public string Genre { get; init; } = string.Empty;

    public int CdKey { get; init; }

    public string CdTitle { get; init; } = string.Empty;

    public string? Media { get; init; }

    public string Composer { get; init; } = string.Empty;

    public string? Opus { get; init; }

    public string Title { get; init; } = string.Empty;

    public string? Conductor { get; init; }

    public string? Orchestra { get; init; }

    public string? PerformedBy { get; init; }

    public string? FiledAs { get; init; }

    public string? SoundQuality { get; init; }

    public string? Label { get; init; }

    public string? CdNotes { get; init; }

    public string? Notes { get; init; }
}
