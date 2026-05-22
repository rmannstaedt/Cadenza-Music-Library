namespace MusicLibrary.Application.Models;

public sealed record DeleteTrackModel(
    int TrackId,
    int DiscId,
    int DiscIndex,
    string DiscTitle,
    string TrackTitle);
