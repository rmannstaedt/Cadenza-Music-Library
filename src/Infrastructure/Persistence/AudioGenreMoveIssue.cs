using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;

namespace Cadenza.Infrastructure.Persistence;

// Retains a verified destination whose catalog fields still need repair before genre can be committed.
internal sealed class AudioGenreMoveIssue
{
    public int DiscId { get; set; }
    public Disc Disc { get; set; } = null!;
    public TrackGenre DestinationGenre { get; set; }
    public string FoldersJson { get; set; } = string.Empty;
}

// Keeps the durable outcome of one genre batch so retry can confirm an earlier commit.
internal sealed class AudioGenreBatchReceipt
{
    public Guid BatchId { get; init; }
    public string OutcomeJson { get; init; } = string.Empty;
}
