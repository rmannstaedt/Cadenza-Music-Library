using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text.Json;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;

namespace Cadenza.Application.Services;

// Compares a complete replacement with the current catalog and signs the state covered by its review.
public static class GenreConfigurationPlanner
{
    public static GenreConfiguration Validate(GenreConfiguration draft)
    {
        var genres = draft.Genres.Select(GenreChangePlanner.ValidateDefinition)
            .OrderBy(genre => genre.Key.Key, StringComparer.OrdinalIgnoreCase).ToArray();
        var keys = genres.Select(genre => genre.Key).ToHashSet();
        if (genres.Any(genre => genre.IsRetired) || keys.Count != genres.Length
            || genres.Select(genre => genre.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != genres.Length)
        {
            throw new InvalidOperationException("The active configuration must use distinct genre identities and names.");
        }

        var sources = draft.Sources.Select(source => source with { Folder = GenreChangePlanner.ValidateSource(source.Folder) })
            .OrderBy(source => source.Folder.Path, StringComparer.OrdinalIgnoreCase).ToArray();
        if (sources.Any(source => source.Genre is { } genre && !keys.Contains(genre))
            || sources.Select(source => source.Folder.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() != sources.Length)
        {
            throw new InvalidOperationException("Each source must have a unique folder and refer to an active genre or have no genre.");
        }

        var layout = GenreNavigationLayout.Validate(draft.Layout, genres);
        if (draft.UseDefaultLayout && !layout.SequenceEqual(GenreNavigationLayout.CreateDefault(genres)))
        {
            throw new InvalidOperationException("The default navigation order does not match the requested genres.");
        }
        return new GenreConfiguration(draft.TierLabels.Validate(), Array.AsReadOnly(genres), layout,
            Array.AsReadOnly(sources), draft.UseDefaultLayout);
    }

    public static IReadOnlyList<TrackGenre> GetAffectedGenres(GenreCatalogSnapshot saved, GenreConfiguration desired)
    {
        var incoming = desired.Genres.ToDictionary(genre => genre.Key);
        return saved.Active.Where(genre => !incoming.TryGetValue(genre.Key, out var replacement)
            || replacement.CreditPolicy != genre.CreditPolicy).Select(genre => genre.Key).ToArray();
    }

    public static GenreConfigurationReview Prepare(Guid id, GenreConfiguration desired, GenreConfigurationInventory saved,
        IReadOnlyCollection<GenreConfigurationTrack> affectedTracks)
    {
        desired = Validate(desired);
        var active = saved.Bindings.Where(binding => binding.IsEnabled).Select(binding => binding.Root)
            .OrderBy(root => root.Key, StringComparer.OrdinalIgnoreCase).ToArray();
        var oldPaths = active.ToLookup(root => root.RootPath, StringComparer.OrdinalIgnoreCase);
        var newPaths = desired.Sources.ToDictionary(source => source.Folder.Path, StringComparer.OrdinalIgnoreCase);
        var released = active.Where(root => !newPaths.TryGetValue(root.RootPath, out var source) || !Matches(root, source)).ToArray();
        var added = desired.Sources.Where(source => !oldPaths[source.Folder.Path].Any(root => Matches(root, source))).ToArray();
        var nested = desired.Sources.Where(child => desired.Sources.Any(parent => child != parent
            && AudioSourceTopology.IsInsideOrSame(child.Folder.Path, parent.Folder.Path))).ToArray();
        var tracks = affectedTracks.OrderBy(track => track.Track.Id).ToArray();
        var tracksByGenre = tracks.ToLookup(track => track.Genre);
        var keys = desired.Genres.Select(genre => genre.Key).ToHashSet();
        var retired = saved.Catalog.Active.Where(genre => !keys.Contains(genre.Key)).Select(genre =>
            new GenreRetirement(genre, tracksByGenre[genre.Key].Count(),
                tracksByGenre[genre.Key].Select(track => track.Track.DiscId).Distinct().Count())).ToArray();

        var signature = Sign(new
        {
            Desired = desired,
            Saved = saved.Catalog.Definitions.OrderBy(genre => genre.Key.Key, StringComparer.OrdinalIgnoreCase),
            saved.Catalog.TierLabels,
            saved.Catalog.NavigationLayout,
            Sources = active.Select(root => new { root.Key, root.RootPath, root.Role, root.GenreKey, root.LegacyFolderName }),
            Tracks = tracks
        });
        return new GenreConfigurationReview(id, signature, saved, desired,
            Array.AsReadOnly(desired.Genres.Where(genre => saved.Catalog.Find(genre.Key) != genre).ToArray()),
            Array.AsReadOnly(retired), Array.AsReadOnly(released), Array.AsReadOnly(added), Array.AsReadOnly(nested),
            Array.AsReadOnly(tracks));
    }

    public static GenreConfigurationApproval Confirm(GenreConfigurationReview review,
        IReadOnlyDictionary<TrackGenre, TrackGenre> destinations)
    {
        var needed = review.Retirements.Where(retirement => retirement.Tracks > 0)
            .Select(retirement => retirement.Genre.Key).ToHashSet();
        var active = review.Desired.Genres.Select(genre => genre.Key).ToHashSet();
        if (!needed.SetEquals(destinations.Keys)
            || destinations.Values.Any(destination => destination != TrackGenre.Unassigned && !active.Contains(destination)))
        {
            throw new InvalidOperationException("Choose a surviving genre or Unassigned for the tracks in each retiring genre.");
        }

        var ordered = destinations.OrderBy(pair => pair.Key.Key, StringComparer.OrdinalIgnoreCase).ToArray();
        return new GenreConfigurationApproval(review, new ReadOnlyDictionary<TrackGenre, TrackGenre>(ordered.ToDictionary()),
            Sign(new { review.Signature, Destinations = ordered }));
    }

    public static bool Matches(AudioStorageRoot root, GenreConfigurationSource source) =>
        root.Role == source.Folder.Tier && root.GenreKey == source.Genre
        && root.RootPath.Equals(source.Folder.Path, StringComparison.OrdinalIgnoreCase);

    private static string Sign<T>(T value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
}
