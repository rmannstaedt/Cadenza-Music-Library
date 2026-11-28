namespace Cadenza.Application.Models;

// Reports how many tracks were updated and the first saved row the workspace can reselect.
public sealed record TrackSelectionEditResult(
    int UpdatedTrackCount,
    int? FirstDiscId,
    int? FirstTrackId);
