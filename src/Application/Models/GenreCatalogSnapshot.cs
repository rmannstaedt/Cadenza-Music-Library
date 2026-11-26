using System.Collections.Frozen;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;

namespace Cadenza.Application.Models;

// Resolves stable genre keys and display names from one committed set of definitions.
public sealed class GenreCatalogSnapshot
{
    private readonly FrozenDictionary<TrackGenre, GenreDefinition> byKey;
    private readonly FrozenDictionary<string, GenreDefinition> byName;

    public GenreCatalogSnapshot(IEnumerable<GenreDefinition> definitions, AudioTierLabels? tierLabels = null,
        IReadOnlyList<GenreNavigationEntry>? customLayout = null)
    {
        TierLabels = tierLabels ?? AudioTierLabels.Default;
        Definitions = Array.AsReadOnly(definitions.ToArray());
        Active = Array.AsReadOnly(Definitions.Where(genre => !genre.IsRetired).ToArray());
        CustomLayout = customLayout is null ? null : GenreNavigationLayout.Fit(customLayout, Active);
        NavigationLayout = CustomLayout ?? GenreNavigationLayout.CreateDefault(Active);
        byKey = Definitions.ToFrozenDictionary(genre => genre.Key);
        byName = Active.ToFrozenDictionary(genre => genre.Name, StringComparer.OrdinalIgnoreCase);
    }

    public static GenreCatalogSnapshot Default { get; } = new(BuiltInGenres.Definitions);
    public IReadOnlyList<GenreDefinition> Definitions { get; }
    public IReadOnlyList<GenreDefinition> Active { get; }
    public AudioTierLabels TierLabels { get; }
    public IReadOnlyList<GenreNavigationEntry>? CustomLayout { get; }
    public IReadOnlyList<GenreNavigationEntry> NavigationLayout { get; }

    public GenreCatalogSnapshot WithDefinitions(IEnumerable<GenreDefinition> definitions) => new(definitions, TierLabels, CustomLayout);
    public GenreCatalogSnapshot WithTierLabels(AudioTierLabels labels) => new(Definitions, labels, CustomLayout);
    public GenreCatalogSnapshot WithNavigation(IReadOnlyList<GenreNavigationEntry>? layout) => new(Definitions, TierLabels, layout);

    public bool HasSameDefinitions(GenreCatalogSnapshot other) => Definitions.Count == other.Definitions.Count
        && Definitions.All(genre => other.Find(genre.Key) == genre);

    public GenreDefinition? Find(TrackGenre key) => byKey.GetValueOrDefault(key);

    public GenreDefinition? FindActive(TrackGenre key) =>
        Find(key) is { IsRetired: false } genre ? genre : null;

    // Accepts current editor labels, stable keys and the established legacy spellings.
    public TrackGenre Resolve(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return TrackGenre.Unknown;
        }

        return byName.TryGetValue(value.Trim(), out var genre)
            ? genre.Key
            : EnumDisplay.ToTrackGenre(value);
    }

    public string Display(TrackGenre key) => Find(key)?.Name ?? EnumDisplay.FromTrackGenre(key);
}
