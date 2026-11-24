using Cadenza.Domain.Enums;

namespace Cadenza.Application.Filesystem;

// Identifies the committed scan of one enabled storage root.
public sealed record AudioGenreScanCoverage(string RootKey, string RootPath, DateTime CompletedAtUtc);

// Identifies a displayed Disc ID observed in a single genre. A selected scan also pins the SQL identity.
public sealed record AudioDiscGenreCandidate(int DiscIndex, TrackGenre Genre, int? SelectedCatalogDiscId);
