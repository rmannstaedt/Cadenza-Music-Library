using Cadenza.Application.Models;
using Cadenza.Application.Options;
using Cadenza.Domain.Entities;

namespace Cadenza.Application.Filesystem;

// Defines the stable key and display order for one tier's root under a genre.
public sealed record AudioGenreStorageRootDefinition(
    string Key,
    string DisplayName,
    AudioStorageRootRole Role,
    int PreferencePriority,
    int PaneOrder);

// Connects a navigation category and catalog genre to its physical folder name and tier roots.
public sealed record AudioGenreStorageScope(
    string CategoryName,
    string GenreFilter,
    string DisplayName,
    string FolderName,
    IReadOnlyCollection<AudioGenreStorageRootDefinition> Roots)
{
    public bool Includes(AudioStorageRoot root) => root.GenreKey is { } key
        ? key.Key.Equals(GenreFilter, StringComparison.OrdinalIgnoreCase)
        : Roots.Any(definition => definition.Key.Equals(root.Key, StringComparison.OrdinalIgnoreCase));
}

// Defines the stable genre-to-folder mapping shared by settings, scanning, and browsing.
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

    private static readonly IReadOnlyDictionary<string, AudioGenreStorageScope> scopesByRootKey = scopes
        .SelectMany(scope => scope.Roots.Select(root => (root.Key, Scope: scope)))
        .ToDictionary(binding => binding.Key, binding => binding.Scope, StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyCollection<AudioGenreStorageScope> Scopes => scopes;

    // Preserves the original view and tab keys when an existing genre is renamed.
    public static AudioGenreStorageScope ForGenre(GenreDefinition genre) =>
        TryGetByGenreFilter(genre.Key.Key, out var legacy)
            ? legacy! with { DisplayName = genre.Name }
            : new AudioGenreStorageScope($"Music: {genre.Key.Key}", genre.Key.Key, genre.Name, genre.Name, []);

    // Resolves the scope when the caller already holds a recognized genre filter.
    public static AudioGenreStorageScope GetByGenreFilter(string genreFilter) =>
        scopes.Single(scope => string.Equals(
            scope.GenreFilter,
            genreFilter,
            StringComparison.OrdinalIgnoreCase));

    // Maps a catalog genre to its storage scope when that genre has configured folder rules.
    public static bool TryGetByGenreFilter(string? genreFilter, out AudioGenreStorageScope? scope)
    {
        scope = scopes.FirstOrDefault(candidate => string.Equals(
            candidate.GenreFilter,
            genreFilter,
            StringComparison.OrdinalIgnoreCase));
        return scope is not null;
    }

    // Resolves a persisted navigation category key to its Folder Tree scope.
    public static bool TryGetByCategoryName(string categoryName, out AudioGenreStorageScope? scope)
    {
        scope = scopes.FirstOrDefault(candidate => string.Equals(
            candidate.CategoryName,
            categoryName,
            StringComparison.OrdinalIgnoreCase));
        return scope is not null;
    }

    // Maps a retained root key back to the genre that generated it.
    public static bool TryGetByRootKey(string? rootKey, out AudioGenreStorageScope? scope)
    {
        scope = null;
        return rootKey is not null && scopesByRootKey.TryGetValue(rootKey, out scope);
    }

    // Distinguishes a deliberately genre-less source from a historical built-in source.
    public static bool IsSourceWithoutGenre(AudioStorageRoot root) =>
        root.GenreKey is null && !TryGetByRootKey(root.Key, out _);

    // Reproduces the genre bindings generated by a historical tier configuration.
    public static IReadOnlyCollection<AudioStorageRoot> CreateConfiguredRoots(AudioStorageOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var basePaths = Enum.GetValues<AudioStorageRootRole>()
            .Where(role => !string.IsNullOrWhiteSpace(options.GetBasePath(role)))
            .ToDictionary(role => role, role => NormalizeBasePath(options.GetBasePath(role), GetTierName(role)));
        var conflict = basePaths.GroupBy(pair => pair.Value, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1);
        if (conflict is not null)
        {
            var tiers = string.Join(", ", conflict.Select(pair => GetTierName(pair.Key)));
            throw new InvalidOperationException($"The request assigns '{conflict.Key}' to {tiers}. Choose one tier for that folder.");
        }

        return scopes
            .SelectMany(scope => scope.Roots
                .Where(root => basePaths.ContainsKey(root.Role))
                .Select(root => new AudioStorageRoot(
                    root.Key,
                    root.DisplayName,
                    Path.Combine(basePaths[root.Role], scope.FolderName),
                    root.Role,
                    root.PreferencePriority)))
            .ToArray();
    }

    // Derives selectable tiers from the effective bindings that the workspace can actually use.
    public static IReadOnlySet<LibraryDataScope> GetEnabledDataScopes(IEnumerable<AudioStorageRoot> effectiveRoots)
    {
        var enabledScopes = new HashSet<LibraryDataScope> { LibraryDataScope.All };
        foreach (var root in effectiveRoots)
        {
            enabledScopes.Add(root.Role switch
            {
                AudioStorageRootRole.Curated => LibraryDataScope.Prime,
                AudioStorageRootRole.Secondary => LibraryDataScope.SecondSort,
                AudioStorageRootRole.Staging => LibraryDataScope.New,
                _ => LibraryDataScope.All
            });
        }

        return enabledScopes;
    }

    // Maps the storage role to the label shown in the tier selector and diagnostics.
    public static string GetTierName(AudioStorageRootRole role) => role switch
    {
        AudioStorageRootRole.Curated => "PRIME",
        AudioStorageRootRole.Secondary => "2nd SORT",
        AudioStorageRootRole.Staging => "NEW",
        _ => throw new ArgumentOutOfRangeException(nameof(role))
    };

    // Recovers the tier base only when the bound path ends in the genre's expected folder name.
    public static string? GetGenreBasePath(AudioStorageRoot root)
    {
        var folderName = root.LegacyFolderName;
        if (folderName is null && root.GenreKey is null && TryGetByRootKey(root.Key, out var scope))
        {
            folderName = scope!.FolderName;
        }
        if (folderName is null || !AudioStorageRootBinding.TryNormalizeAbsolutePath(root.RootPath, out var path))
        {
            return null;
        }

        return string.Equals(Path.GetFileName(path), folderName, StringComparison.OrdinalIgnoreCase)
            ? Path.GetDirectoryName(path)
            : null;
    }

    private static string NormalizeBasePath(string path, string displayName)
    {
        if (!AudioStorageRootBinding.TryNormalizeAbsolutePath(path.Trim(), out var normalized))
        {
            throw new InvalidOperationException($"The {displayName} audio storage path must be a valid absolute path.");
        }

        return normalized;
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
                    "INCOMING",
                    AudioStorageRootRole.Staging,
                    2,
                    2),
                new AudioGenreStorageRootDefinition(
                    $"{genreFilter}Music",
                    "MUSIC",
                    AudioStorageRootRole.Curated,
                    0,
                    0),
                new AudioGenreStorageRootDefinition(
                    $"{genreFilter}MusicLessGood",
                    "LESS GOOD",
                    AudioStorageRootRole.Secondary,
                    1,
                    1)
            ]);
}
