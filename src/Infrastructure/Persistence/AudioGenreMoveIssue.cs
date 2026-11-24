using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;

namespace Cadenza.Infrastructure.Persistence;

internal sealed class AudioGenreMoveIssue
{
    public int DiscId { get; set; }
    public Disc Disc { get; set; } = null!;
    public TrackGenre DestinationGenre { get; set; }
    public string FoldersJson { get; set; } = string.Empty;
}

internal sealed class AudioGenreBatchReceipt
{
    public Guid BatchId { get; init; }
    public string OutcomeJson { get; init; } = string.Empty;
}
