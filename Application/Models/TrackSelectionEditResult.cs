namespace MusicLibrary.Application.Models;

public sealed record TrackSelectionEditResult(
    int UpdatedTrackCount,
    int? FirstDiscId,
    int? FirstTrackId);
