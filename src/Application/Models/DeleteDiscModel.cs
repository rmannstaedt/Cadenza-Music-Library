namespace Cadenza.Application.Models;

// Identifies a whole disc and the number of tracks the confirmation dialog will remove.
public sealed record DeleteDiscModel(
    int DiscId,
    int DiscIndex,
    string DiscTitle,
    int TrackCount);
