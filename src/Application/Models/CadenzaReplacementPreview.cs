namespace Cadenza.Application.Models;

// Associates a recoverable catalog problem with its genre and any known disc, track, or path.
public sealed record CatalogRepairIssue(
    string Reason,
    int? DiscIndex = null,
    int? TrackIndex = null,
    string? Genre = null,
    string? RootKey = null,
    string? RelativePath = null,
    int? DiscId = null,
    int? TrackId = null,
    bool IsGenreMove = false);

// Carries the validated replacement counts and repair issues to the confirmation workflow.
public abstract record CadenzaReplacementPreview(
    int DiscCount,
    int TrackCount,
    IReadOnlyCollection<CatalogRepairIssue> Issues)
{
    public IReadOnlyList<string> GenreChanges { get; init; } = [];
}

// Reports the replaced catalog and any repair or post-commit publication issues to the caller.
public sealed record CadenzaReplacementResult(
    int DiscCount,
    int TrackCount,
    IReadOnlyCollection<CatalogRepairIssue> Issues)
{
    public AudioLocationPublicationResult Publication { get; init; } = AudioLocationPublicationResult.Success;
}

// Signals that recovery requires a fresh preview before the current catalog may be replaced.
public sealed class CadenzaReplacementExpiredException(string message) : Exception(message);
