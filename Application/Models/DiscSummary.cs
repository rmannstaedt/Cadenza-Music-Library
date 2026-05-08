namespace MusicLibrary.Application.Models;

public sealed record DiscSummary(
    int Id,
    int DiscIndex,
    string Title,
    string Label,
    string Quality,
    string ViewDetail,
    int TrackCount);
