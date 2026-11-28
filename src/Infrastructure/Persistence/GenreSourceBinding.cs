using Cadenza.Domain.Enums;

namespace Cadenza.Infrastructure.Persistence;

// Associates a retained storage root with a catalog genre independently of its path and tier.
internal sealed class GenreSourceBinding
{
    public int AudioStorageRootId { get; init; }
    public TrackGenre Genre { get; init; }
    public string? LegacyFolderName { get; set; }
}
