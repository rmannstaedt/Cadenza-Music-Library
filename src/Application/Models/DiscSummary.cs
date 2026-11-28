namespace Cadenza.Application.Models;

// Carries the disc-level values that summary and search views display.
public sealed record DiscSummary(
    int Id,
    int DiscIndex,
    string Title,
    string Label,
    string Quality,
    string ViewDetail,
    int TrackCount);
