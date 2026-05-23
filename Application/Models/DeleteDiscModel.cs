namespace MusicLibrary.Application.Models;

public sealed record DeleteDiscModel(
    int DiscId,
    int DiscIndex,
    string DiscTitle,
    int TrackCount);
