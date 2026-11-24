using Cadenza.Domain.Enums;

namespace Cadenza.Application.Filesystem;

// Identifies the committed scan of one enabled storage root.
public sealed record AudioGenreScanCoverage(string RootKey, string RootPath, DateTime CompletedAtUtc);

// Identifies a displayed Disc ID observed in a single genre. A selected scan also pins the SQL identity.
public sealed record AudioDiscGenreCandidate(int DiscIndex, TrackGenre Genre, int? SelectedCatalogDiscId);

public sealed record AudioGenreMoveFolder(string RootKey, string RootPath, string RelativeFolderPath);

public sealed record AudioGenreMoveEvidence(
    int DiscId,
    int DiscIndex,
    TrackGenre DestinationGenre,
    IReadOnlyCollection<AudioGenreMoveFolder> Folders,
    bool DestinationStillBound);

public sealed record AudioDiscGenreApplyResult(
    IReadOnlyCollection<int> UpdatedDiscIds,
    IReadOnlyCollection<int> RepairDiscIds,
    string? WarningMessage = null)
{
    public int UpdatedDiscCount => UpdatedDiscIds.Count;

    public int RepairDiscCount => RepairDiscIds.Count;

    public static AudioDiscGenreApplyResult NoChanges { get; } = new([], []);
}
