using System.Security.Cryptography;
using System.Text.Json;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;

namespace Cadenza.Application.Services;

// Validates draft genre choices and describes the saved state that the review covers.
public static class GenreChangePlanner
{
    public const int NameMaxLength = 128;

    public static GenreChangePreview Prepare(Guid operationId, GenreChangeRequest request, GenreChangeState state)
    {
        var previous = request.Definition is { } definition ? state.Catalog.Find(definition.Key) : null;
        var draft = NormalizeDefinition(request.Definition, previous, state.Catalog);
        if (draft is null && (request.Sources is null || request.ReassignTo.HasValue))
        {
            throw new ArgumentException("Provide the source folders and tiers for this change.");
        }

        var retiresGenre = draft is { IsRetired: true };
        var replacement = retiresGenre && request.ReassignTo is { } key
            ? state.Catalog.FindActive(key)
            : null;
        if (retiresGenre && (previous is null || request.ReassignTo == draft?.Key
            || (request.ReassignTo != TrackGenre.Unassigned && replacement is null)))
        {
            throw new InvalidOperationException("Choose a replacement genre or leave the affected tracks Unassigned.");
        }

        var tracks = state.Tracks.OrderBy(track => track.Id).ToArray();
        var sources = state.Sources.OrderBy(source => source.Key, StringComparer.OrdinalIgnoreCase).ToArray();
        var desired = request.Sources is null || retiresGenre ? null : NormalizeSources(request.Sources);
        var normalized = request with { Definition = draft, Sources = desired };
        var added = desired?.Where(path => !sources.Any(source => Matches(source, path))).ToArray() ?? [];
        var released = desired is null ? [] : sources.Where(source => !desired.Any(path => Matches(source, path)))
            .Concat(state.OtherSources.Where(source => added.Any(path =>
                string.Equals(source.RootPath, path.Path, StringComparison.OrdinalIgnoreCase))))
            .OrderBy(source => source.Key, StringComparer.OrdinalIgnoreCase).ToArray();
        var overlaps = sources.Concat(state.OtherSources).Where(source => !released.Contains(source)
                && added.Any(path => AudioSourceTopology.IsInsideOrSame(path.Path, source.RootPath)
                    || AudioSourceTopology.IsInsideOrSame(source.RootPath, path.Path)))
            .OrderBy(source => source.Key, StringComparer.OrdinalIgnoreCase).ToArray();
        var nestedAdded = added.Where(source => added.Any(parent =>
            source != parent && AudioSourceTopology.IsInsideOrSame(source.Path, parent.Path))).ToArray();
        var signature = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            Request = normalized,
            Previous = previous,
            Replacement = replacement,
            Tracks = tracks,
            Sources = sources.Select(source => new { source.Key, source.RootPath, source.Role }),
            Released = released.Select(source => new { source.Key, source.RootPath, source.Role, source.GenreKey }),
            Overlaps = overlaps.Select(source => new { source.Key, source.RootPath, source.Role, source.GenreKey })
        })));
        var targetPolicy = retiresGenre ? replacement?.CreditPolicy : draft?.CreditPolicy;
        var creditIssues = targetPolicy == GenreCreditPolicy.RequireComposerOrPerformer
            ? tracks.Count(track => string.IsNullOrWhiteSpace(track.Composer) && string.IsNullOrWhiteSpace(track.PerformedBy))
            : 0;
        return new GenreChangePreview(operationId, normalized, signature, tracks.Length,
            tracks.Select(track => track.DiscId).Distinct().Count(), creditIssues, sources, released, overlaps, added)
        {
            NestedAddedSources = nestedAdded
        };
    }

    private static GenreDefinition? NormalizeDefinition(
        GenreDefinition? draft, GenreDefinition? previous, GenreCatalogSnapshot catalog)
    {
        if (draft is null)
        {
            return null;
        }

        var normalized = ValidateDefinition(draft);

        if (previous is { IsRetired: true } || catalog.Active.Any(genre => genre.Key != draft.Key
                && genre.Name.Equals(normalized.Name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("The genre was removed or its name is already in use.");
        }

        return normalized;
    }

    // Shares the saved genre identity and field rules with complete configuration replacement.
    public static GenreDefinition ValidateDefinition(GenreDefinition definition)
    {
        var name = definition.Name.Trim();
        if (definition.Key == TrackGenre.Unknown || definition.Key == TrackGenre.Unassigned || definition.Key.Key.Length > 64
            || name.Length is 0 or > NameMaxLength || name.Equals("Music", StringComparison.OrdinalIgnoreCase)
            || !Enum.IsDefined(definition.Type) || !Enum.IsDefined(definition.CreditPolicy))
        {
            throw new ArgumentException("Enter a distinct genre name and choose a genre type and credit rule.");
        }

        return definition with { Name = name };
    }

    private static GenreSourceDraft[] NormalizeSources(IReadOnlyList<GenreSourceDraft> drafts)
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var requested = new List<GenreSourceDraft>(drafts.Count);
        foreach (var draft in drafts)
        {
            var normalized = ValidateSource(draft);
            if (!paths.Add(normalized.Path))
            {
                throw new ArgumentException("Each source needs a distinct, fully qualified folder path and a tier.");
            }
            requested.Add(normalized);
        }

        return requested.ToArray();
    }

    // Applies the standard Windows path and role rules before a requested source can claim ownership.
    public static GenreSourceDraft ValidateSource(GenreSourceDraft draft)
    {
        if (!Enum.IsDefined(draft.Tier)
            || !AudioStorageRootBinding.TryNormalizeAbsolutePath(draft.Path.Trim(), out var path) || path.Length > 450)
        {
            throw new ArgumentException("Each source needs a distinct, fully qualified folder path and a tier.");
        }
        return draft with { Path = path };
    }

    private static bool Matches(AudioStorageRoot source, GenreSourceDraft draft) =>
        source.Role == draft.Tier && string.Equals(source.RootPath, draft.Path, StringComparison.OrdinalIgnoreCase);
}
