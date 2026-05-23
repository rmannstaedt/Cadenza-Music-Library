namespace MusicLibrary.Application.Models;

public sealed record DeletePlanModel(
    IReadOnlyCollection<DeleteTrackModel> Tracks,
    IReadOnlyCollection<DeleteDiscModel> Discs)
{
    public int TrackCount => Tracks.Count;

    public int DiscCount => Discs.Count;
}
