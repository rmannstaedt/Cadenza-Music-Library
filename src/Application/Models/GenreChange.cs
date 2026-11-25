using Cadenza.Application.Filesystem;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;

namespace Cadenza.Application.Models;

// Describes a genre edit or a source-only edit. A missing definition selects sources without a genre.
public sealed record GenreChangeRequest(
    GenreDefinition? Definition, TrackGenre? ReassignTo = null, IReadOnlyList<GenreSourceDraft>? Sources = null);

// Identifies the requested path and tier independently of any previous physical observation.
public sealed record GenreSourceDraft(string Path, AudioStorageRootRole Tier);

// Captures the saved track facts relevant to review and concurrency checks.
public sealed record GenreChangeTrack(int Id, int DiscId, DateTime LastModified, string Composer, string? PerformedBy);

// Holds the saved facts needed for planning or rechecking a change.
public sealed record GenreChangeState(
    GenreCatalogSnapshot Catalog,
    IReadOnlyList<GenreChangeTrack> Tracks,
    IReadOnlyList<AudioStorageRoot> Sources,
    IReadOnlyList<AudioStorageRoot> OtherSources);

// Identifies the exact effects the user approved and can safely retry.
public sealed record GenreChangePreview(
    Guid OperationId,
    GenreChangeRequest Request,
    string Signature,
    int TrackCount,
    int DiscCount,
    int CreditIssueCount,
    IReadOnlyList<AudioStorageRoot> CurrentSources,
    IReadOnlyList<AudioStorageRoot> ReleasedSources,
    IReadOnlyList<AudioStorageRoot> OverlappingSources,
    IReadOnlyList<GenreSourceDraft> AddedSources)
{
    public GenreSourceAvailabilityCheck? SourceAvailability { get; init; }
    public IReadOnlyList<GenreSourceDraft> NestedAddedSources { get; init; } = [];
}

// Records when a newly configured path could be reached, before its first inventory scan.
public sealed record GenreSourceAvailabilityCheck(DateTime CheckedAtUtc, IReadOnlySet<string> UnavailablePaths);
