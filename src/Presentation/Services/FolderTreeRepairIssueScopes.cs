using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;

namespace Cadenza.Presentation.Services;

// Resolves the Folder Tree scopes where unresolved repairs can be inspected.
internal static class FolderTreeRepairIssueScopes
{
    // Groups actionable repair evidence by tier and genre for the application-wide error box.
    public static IEnumerable<(AudioStorageRootRole? Role, string Genre)> Summarize(AudioLocationSnapshotState state)
    {
        if (state.RepairIssues.Count == 0)
        {
            return [];
        }

        var roots = state.Roots.ToDictionary(root => root.Key, StringComparer.OrdinalIgnoreCase);
        var moves = state.GenreMoves.ToDictionary(move => move.DiscId);
        var catalogIssueDiscIds = state.RepairIssues.Where(issue => issue.RootKey is null)
            .Select(issue => issue.DiscId).OfType<int>().ToHashSet();
        var tracks = (catalogIssueDiscIds.Count == 0 ? Array.Empty<AudioCatalogTrack>() : state.CatalogTracks)
            .Where(track => catalogIssueDiscIds.Contains(track.DiscId))
            .ToLookup(track => track.DiscId);
        var knownRoles = (tracks.Count == 0 ? Array.Empty<AudioDiscLocationObservation>() : state.DiscLocations)
            .Where(location => location.CatalogDiscId is int discId && tracks.Contains(discId)
                && LibraryDataScopeClassifier.IsActive(location.Status))
            .Select(location => (DiscId: location.CatalogDiscId!.Value, Role: roots.GetValueOrDefault(location.RootKey)?.Role))
            .Where(location => location.Role.HasValue)
            .ToLookup(location => location.DiscId, location => location.Role);

        var scopes = new HashSet<(AudioStorageRootRole? Role, string Genre)>();
        foreach (var issue in state.RepairIssues)
        {
            if (issue.IsGenreMove && issue.DiscId is int moveDiscId && moves.TryGetValue(moveDiscId, out var move))
            {
                var genre = GetGenreDisplayName(issue.Genre) ?? "Music";
                var roles = GetBoundMoveRoots(move, roots).Select(root => (AudioStorageRootRole?)root.Role);
                scopes.UnionWith(roles.DefaultIfEmpty().Select(role => (role, genre)));
                continue;
            }

            if (issue.RootKey is { } rootKey)
            {
                AudioGenreStorageCatalog.TryGetByRootKey(rootKey, out var genre);
                scopes.Add((roots.GetValueOrDefault(rootKey)?.Role, genre?.DisplayName ?? "Music"));
                continue;
            }

            var catalogTracks = issue.DiscId is int discId ? tracks[discId] : [];
            var catalogRoles = issue.DiscId is int ownedDiscId ? knownRoles[ownedDiscId] : [];
            IEnumerable<string> genres = issue.TrackId.HasValue || !string.IsNullOrWhiteSpace(issue.Genre)
                ? [GetGenreDisplayName(issue.Genre) ?? "Music"]
                : catalogTracks.Select(track => track.Genre).Distinct(StringComparer.OrdinalIgnoreCase)
                    .Select(GetGenreDisplayName).OfType<string>().DefaultIfEmpty("Music");
            scopes.UnionWith(from role in catalogRoles.Distinct().DefaultIfEmpty()
                             from genre in genres
                             select (role, genre));
        }

        return scopes.OrderBy(scope => scope.Role).ThenBy(scope => scope.Genre, StringComparer.OrdinalIgnoreCase);
    }

    // A retained move's root key can now point at a different physical path after reassignment.
    public static IEnumerable<AudioStorageRoot> GetBoundMoveRoots(
        AudioGenreMoveEvidence move, IReadOnlyDictionary<string, AudioStorageRoot> roots)
    {
        foreach (var folder in move.Folders)
        {
            if (roots.TryGetValue(folder.RootKey, out var root)
                && string.Equals(root.RootPath, folder.RootPath, StringComparison.OrdinalIgnoreCase))
            {
                yield return root;
            }
        }
    }

    private static string? GetGenreDisplayName(string? genre) =>
        EnumDisplay.TryParseTrackGenre(genre, out var parsed)
        && AudioGenreStorageCatalog.TryGetByGenreFilter(parsed.ToString(), out var scope)
            ? scope!.DisplayName : null;
}
