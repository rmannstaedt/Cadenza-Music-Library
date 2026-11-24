namespace Cadenza.Application.Models;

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

public abstract record CadenzaReplacementPreview(
    int DiscCount,
    int TrackCount,
    IReadOnlyCollection<CatalogRepairIssue> Issues);

public sealed record CadenzaReplacementResult(
    int DiscCount,
    int TrackCount,
    IReadOnlyCollection<CatalogRepairIssue> Issues)
{
    public AudioLocationPublicationResult Publication { get; init; } = AudioLocationPublicationResult.Success;
}

public sealed class CadenzaReplacementExpiredException(string message) : Exception(message);
