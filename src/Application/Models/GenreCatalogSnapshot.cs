using System.Collections.Frozen;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;

namespace Cadenza.Application.Models;

// Resolves stable genre keys and display names from one committed set of definitions.
public sealed class GenreCatalogSnapshot
{
    private readonly FrozenDictionary<TrackGenre, GenreDefinition> byKey;
    private readonly FrozenDictionary<string, GenreDefinition> byName;

    public GenreCatalogSnapshot(IEnumerable<GenreDefinition> definitions)
    {
        Definitions = Array.AsReadOnly(definitions.ToArray());
        Active = Array.AsReadOnly(Definitions.Where(genre => !genre.IsRetired).ToArray());
        byKey = Definitions.ToFrozenDictionary(genre => genre.Key);
        byName = Active.ToFrozenDictionary(genre => genre.Name, StringComparer.OrdinalIgnoreCase);
    }

    public static GenreCatalogSnapshot Default { get; } = new(BuiltInGenres.Definitions);
    public IReadOnlyList<GenreDefinition> Definitions { get; }
    public IReadOnlyList<GenreDefinition> Active { get; }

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
