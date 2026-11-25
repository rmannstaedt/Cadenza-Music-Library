namespace Cadenza.Application.Models;

// Returns the persisted disc and track IDs used to restore browser and editor selection.
public sealed record SavedTrackIdentity(int DiscId, int TrackId);
