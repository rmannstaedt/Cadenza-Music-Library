namespace MusicLibrary.Application.Filesystem;

public sealed record AudioGenreStorageRootDefinition(
    string Key,
    string DisplayName,
    string RootPath,
    AudioStorageRootRole Role,
    int PreferencePriority,
    int PaneOrder);

public sealed record AudioGenreStorageScope(
    string CategoryName,
    string GenreFilter,
    string DisplayName,
    string FolderName,
    IReadOnlyCollection<AudioGenreStorageRootDefinition> Roots);

public static class AudioGenreStorageCatalog
{
    private static readonly AudioGenreStorageScope[] scopes =
    [
        Create("Music: Baroque", "Baroque", "Baroque", "BAROQUE"),
        Create("Music: Christmas", "Christmas", "Christmas", "CHRISTMAS"),
        Create("Music: Classical", "Classical", "Classical", "CLASSICAL"),
        Create("Music: Classical Compilations", "ClassicCompilations", "Classical Compilations", "CLASSICAL COMPILATIONS"),
        Create("Music: Ethnic", "Ethnic", "Ethnic", "ETHNIC"),
        Create("Music: Folk", "Folk", "Folk", "FOLK"),
        Create("Music: Gregorian", "Gregorian", "Gregorian", "GREGORIAN"),
        Create("Music: Heavy Metal", "HeavyMetal", "Heavy Metal", "HEAVY METAL"),
        Create("Music: Jazz & Neo", "JazzNeo", "Jazz & Neo", "JAZZ & NEO"),
        Create("Music: Modern", "Modern", "Modern", "MODERN"),
        Create("Music: Modern Compilations", "Compilations", "Modern Compilations", "MODERN COMPILATIONS"),
        Create("Music: Musical", "MusicalPlays", "Musical & Plays", "MUSICAL & PLAYS"),
        Create("Music: Neoclassical", "Neoclassical", "Neoclassical", "NEOCLASSICAL"),
        Create("Music: New Age", "NewAge", "New Age", "NEW AGE"),
        Create("Music: Russian", "Russian", "Russian", "RUSSIAN"),
        Create("Music: Singer-Songwriter", "SingerSongwriter", "Singer-Songwriter", "SINGER-SONGWRITER"),
        Create("Music: Sounds & Other", "SoundsOther", "Sounds & Other", "SOUNDS & OTHER"),
        Create("Music: Techno", "Techno", "Techno", "TECHNO")
    ];

    public static IReadOnlyCollection<AudioGenreStorageScope> Scopes => scopes;

    public static AudioGenreStorageScope GetByGenreFilter(string genreFilter) =>
        scopes.Single(scope => string.Equals(
            scope.GenreFilter,
            genreFilter,
            StringComparison.OrdinalIgnoreCase));

    public static bool TryGetByGenreFilter(string? genreFilter, out AudioGenreStorageScope? scope)
    {
        scope = scopes.FirstOrDefault(candidate => string.Equals(
            candidate.GenreFilter,
            genreFilter,
            StringComparison.OrdinalIgnoreCase));
        return scope is not null;
    }

    public static bool TryGetByCategoryName(string categoryName, out AudioGenreStorageScope? scope)
    {
        scope = scopes.FirstOrDefault(candidate => string.Equals(
            candidate.CategoryName,
            categoryName,
            StringComparison.OrdinalIgnoreCase));
        return scope is not null;
    }

    public static bool TryGetByRootKey(string rootKey, out AudioGenreStorageScope? scope)
    {
        scope = scopes.FirstOrDefault(candidate => candidate.Roots.Any(root => string.Equals(
            root.Key,
            rootKey,
            StringComparison.OrdinalIgnoreCase)));
        return scope is not null;
    }

    private static AudioGenreStorageScope Create(
        string categoryName,
        string genreFilter,
        string displayName,
        string folderName) =>
        new(
            categoryName,
            genreFilter,
            displayName,
            folderName,
            [
                new AudioGenreStorageRootDefinition(
                    $"{genreFilter}CdRip",
                    "CD-RIP",
                    $@"F:\CD-RIP\{folderName}",
                    AudioStorageRootRole.Staging,
                    2,
                    0),
                new AudioGenreStorageRootDefinition(
                    $"{genreFilter}Music",
                    "MUSIC",
                    $@"F:\MUSIC\{folderName}",
                    AudioStorageRootRole.Curated,
                    0,
                    1),
                new AudioGenreStorageRootDefinition(
                    $"{genreFilter}MusicLessGood",
                    "LESS GOOD",
                    $@"F:\MUSIC - LESS GOOD\{folderName}",
                    AudioStorageRootRole.Secondary,
                    1,
                    2)
            ]);
}
