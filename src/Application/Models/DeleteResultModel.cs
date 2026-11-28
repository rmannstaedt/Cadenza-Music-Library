namespace Cadenza.Application.Models;

// Reports the actual catalog rows removed by the delete operation.
public sealed record DeleteResultModel(int TrackCount, int DiscCount);
