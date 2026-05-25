using MusicLibrary.Domain.Enums;

namespace MusicLibrary.Application.Models;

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
    TrackGenre Genre);
