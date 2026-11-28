namespace Cadenza.Domain.Enums;

// Identifies a genre independently of its display name. Built-in keys retain their original SQL spelling.
public readonly record struct TrackGenre
{
    private readonly string? key;

    public TrackGenre(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        this.key = key.Trim();
    }

    public string Key => key ?? nameof(Unknown);

    public static TrackGenre Unknown => default;
    public static TrackGenre Unassigned { get; } = new(nameof(Unassigned));
    public static TrackGenre Baroque { get; } = new(nameof(Baroque));
    public static TrackGenre Classical { get; } = new(nameof(Classical));
    public static TrackGenre Romantic { get; } = new(nameof(Romantic));
    public static TrackGenre Modern { get; } = new(nameof(Modern));
    public static TrackGenre Contemporary { get; } = new(nameof(Contemporary));
    public static TrackGenre Opera { get; } = new(nameof(Opera));
    public static TrackGenre Vocal { get; } = new(nameof(Vocal));
    public static TrackGenre Chamber { get; } = new(nameof(Chamber));
    public static TrackGenre Christmas { get; } = new(nameof(Christmas));
    public static TrackGenre Compilations { get; } = new(nameof(Compilations));
    public static TrackGenre Ethnic { get; } = new(nameof(Ethnic));
    public static TrackGenre Folk { get; } = new(nameof(Folk));
    public static TrackGenre Gregorian { get; } = new(nameof(Gregorian));
    public static TrackGenre HeavyMetal { get; } = new(nameof(HeavyMetal));
    public static TrackGenre JazzNeo { get; } = new(nameof(JazzNeo));
    public static TrackGenre MusicalPlays { get; } = new(nameof(MusicalPlays));
    public static TrackGenre Neoclassical { get; } = new(nameof(Neoclassical));
    public static TrackGenre NewAge { get; } = new(nameof(NewAge));
    public static TrackGenre Russian { get; } = new(nameof(Russian));
    public static TrackGenre SingerSongwriter { get; } = new(nameof(SingerSongwriter));
    public static TrackGenre SoundsOther { get; } = new(nameof(SoundsOther));
    public static TrackGenre Techno { get; } = new(nameof(Techno));
    public static TrackGenre ClassicCompilations { get; } = new(nameof(ClassicCompilations));
    public static TrackGenre Other { get; } = new(nameof(Other));

    public bool Equals(TrackGenre other) => StringComparer.OrdinalIgnoreCase.Equals(Key, other.Key);
    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Key);
    public override string ToString() => Key;
}
