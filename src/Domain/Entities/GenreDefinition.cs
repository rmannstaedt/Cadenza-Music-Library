using Cadenza.Domain.Enums;

namespace Cadenza.Domain.Entities;

// Holds the catalog-wide genre choices while retaining the identity of deleted genres.
public sealed record GenreDefinition(
    TrackGenre Key,
    string Name,
    GenreType Type,
    GenreCreditPolicy CreditPolicy,
    bool IsRetired = false);
