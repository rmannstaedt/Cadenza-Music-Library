using System.Text;
using System.Text.Json.Serialization;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;

namespace Cadenza.Application.Models;

// Identifies a genre by its catalog key or a movable spacer by its own key and optional character.
public sealed record GenreNavigationEntry(string? GenreKey, Guid? SpacerId)
{
    public const string DefaultSpacerCharacter = "*";

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SpacerCharacter { get; init; }

    public static GenreNavigationEntry ForGenre(TrackGenre key) => new(key.Key, null);
    public static GenreNavigationEntry ForSpacer(Guid id, string character = DefaultSpacerCharacter) =>
        new(null, id) { SpacerCharacter = character == DefaultSpacerCharacter ? null : character };

    public string GetSpacerCharacter() => SpacerCharacter ?? DefaultSpacerCharacter;

    // Keeps a saved spacer to one visible character.
    public static bool IsSpacerCharacter(string value) => value.Length > 0 && Rune.TryGetRuneAt(value, 0, out var character)
        && character.Utf16SequenceLength == value.Length && !Rune.IsWhiteSpace(character) && !Rune.IsControl(character);
}

// Keeps the original ordering as the default and reconciles saved layouts when genres are added or retired.
public static class GenreNavigationLayout
{
    private static readonly Guid DefaultSpacer = new("638f902c-8b5d-4aad-9c1b-fc8937257d8b");
    private static readonly TrackGenre[] BuiltInMenuOrder =
    [
        TrackGenre.Baroque, TrackGenre.Classical, TrackGenre.ClassicCompilations, TrackGenre.Gregorian,
        TrackGenre.Neoclassical, TrackGenre.Christmas, TrackGenre.Compilations, TrackGenre.Ethnic,
        TrackGenre.Folk, TrackGenre.HeavyMetal, TrackGenre.JazzNeo, TrackGenre.Modern, TrackGenre.MusicalPlays,
        TrackGenre.NewAge, TrackGenre.Russian, TrackGenre.SingerSongwriter, TrackGenre.SoundsOther, TrackGenre.Techno
    ];

    public static IEnumerable<GenreDefinition> InDefaultOrder(IEnumerable<GenreDefinition> genres) =>
        genres.Where(genre => !genre.IsRetired).OrderBy(genre => genre.Type)
            .ThenBy(genre => DefaultPosition(genre.Key))
            .ThenBy(genre => genre.Name, StringComparer.CurrentCultureIgnoreCase);

    private static int DefaultPosition(TrackGenre key)
    {
        var position = Array.IndexOf(BuiltInMenuOrder, key);
        return position >= 0 ? position : int.MaxValue;
    }

    public static IReadOnlyList<GenreNavigationEntry> CreateDefault(IEnumerable<GenreDefinition> definitions)
    {
        var entries = new List<GenreNavigationEntry>();
        var spacerAdded = false;
        foreach (var genre in InDefaultOrder(definitions))
        {
            if (!spacerAdded && genre.Type == GenreType.Disc)
            {
                entries.Add(GenreNavigationEntry.ForSpacer(DefaultSpacer));
                spacerAdded = true;
            }
            entries.Add(GenreNavigationEntry.ForGenre(genre.Key));
        }
        return entries.AsReadOnly();
    }

    public static IReadOnlyList<GenreNavigationEntry> Fit(
        IEnumerable<GenreNavigationEntry> layout, IEnumerable<GenreDefinition> definitions)
    {
        var ordered = InDefaultOrder(definitions).ToArray();
        var remaining = ordered.ToDictionary(genre => genre.Key.Key, StringComparer.OrdinalIgnoreCase);
        var spacers = new HashSet<Guid>();
        var entries = new List<GenreNavigationEntry>();
        foreach (var entry in layout)
        {
            if (entry is { GenreKey: { } key, SpacerId: null } && remaining.Remove(key, out var genre))
            {
                entries.Add(GenreNavigationEntry.ForGenre(genre.Key));
            }
            else if (entry is { GenreKey: null, SpacerId: { } spacer } && spacer != Guid.Empty
                && (entry.SpacerCharacter is null || GenreNavigationEntry.IsSpacerCharacter(entry.SpacerCharacter))
                && spacers.Add(spacer))
            {
                entries.Add(entry);
            }
        }
        entries.AddRange(ordered.Where(genre => remaining.ContainsKey(genre.Key.Key))
            .Select(genre => GenreNavigationEntry.ForGenre(genre.Key)));
        return entries.AsReadOnly();
    }

    public static IReadOnlyList<GenreNavigationEntry> Validate(
        IReadOnlyList<GenreNavigationEntry> layout, IEnumerable<GenreDefinition> definitions)
    {
        var canonical = Fit(layout, definitions);
        if (!layout.SequenceEqual(canonical))
        {
            throw new InvalidOperationException("The navigation order must contain every active genre and each spacer exactly once.");
        }
        return canonical;
    }
}
