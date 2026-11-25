namespace Cadenza.Application.Models;

// Collects the track and disc removals to show before destructive catalog editing.
public sealed record DeletePlanModel(
    IReadOnlyCollection<DeleteTrackModel> Tracks,
    IReadOnlyCollection<DeleteDiscModel> Discs)
{
    public int TrackCount => Tracks.Count;

    public int DiscCount => Discs.Count;
}
