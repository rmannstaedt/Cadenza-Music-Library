using Cadenza.Domain.Enums;

namespace Cadenza.Application.Models;

// Supplies the saved track fields and optional verified position for projecting Music index rows.
public sealed record CatalogTrackRow(
    int DiscId,
    int TrackId,
    int TrackIndex,
    int DiscIndex,
    string DiscTitle,
    string? Composer,
    string? Opus,
    string TrackTitle,
    string? Conductor,
    string? Orchestra,
    string? PerformedBy,
    TrackGenre Genre,
    int? DisplayPosition = null);
