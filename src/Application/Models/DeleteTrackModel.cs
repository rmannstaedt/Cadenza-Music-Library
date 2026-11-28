namespace Cadenza.Application.Models;

// Identifies one track and its disc so the delete preview can show catalog context.
public sealed record DeleteTrackModel(
    int TrackId,
    int DiscId,
    int DiscIndex,
    string DiscTitle,
    string TrackTitle);
