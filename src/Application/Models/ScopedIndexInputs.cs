using Cadenza.Application.Filesystem;

namespace Cadenza.Application.Models;

// Tracks on eligible discs and the active file evidence needed to resolve competing tiers.
public sealed record ScopedIndexInputs(
    IReadOnlyList<CatalogTrackRow> Tracks,
    IReadOnlyList<CatalogTierFileCandidate> Files);

// Identifies filename evidence by catalog disc and storage role without a full location snapshot.
public readonly record struct CatalogTierFileCandidate(
    int DiscId,
    AudioStorageRootRole Role,
    string RelativeFilePath,
    int? PhysicalTrackIndex);
