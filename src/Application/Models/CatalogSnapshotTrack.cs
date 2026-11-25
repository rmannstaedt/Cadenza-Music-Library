using Cadenza.Domain.Enums;

namespace Cadenza.Application.Models;

// Carries catalog track fields read with the filepath snapshot for browsing and repair checks.
public sealed record CatalogSnapshotTrack(
    int DiscId,
    int DiscIndex,
    string DiscTitle,
    int TrackId,
    int TrackIndex,
    string Title,
    TrackGenre Genre,
    string Composer,
    string? PerformedBy,
    string? Opus);
