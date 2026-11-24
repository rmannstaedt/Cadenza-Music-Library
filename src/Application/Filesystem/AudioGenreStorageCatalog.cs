using Cadenza.Application.Options;

namespace Cadenza.Application.Filesystem;

public sealed record AudioGenreStorageRootDefinition(
    string Key,
    string DisplayName,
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

    public static IReadOnlySet<LibraryDataScope> GetEnabledDataScopes(AudioStorageOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var enabledScopes = new HashSet<LibraryDataScope> { LibraryDataScope.All };
        AddScopeWhenConfigured(enabledScopes, LibraryDataScope.Prime, options.CuratedBasePath);
        AddScopeWhenConfigured(enabledScopes, LibraryDataScope.SecondSort, options.SecondaryBasePath);
        AddScopeWhenConfigured(enabledScopes, LibraryDataScope.New, options.StagingBasePath);
        return enabledScopes;
    }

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

    public static string GetTierName(AudioStorageRootRole role) => role switch
    {
        AudioStorageRootRole.Curated => "PRIME",
        AudioStorageRootRole.Secondary => "2nd SORT",
        AudioStorageRootRole.Staging => "NEW",
        _ => throw new ArgumentOutOfRangeException(nameof(role))
    };

    public static string? GetGenreBasePath(AudioStorageRoot root)
    {
        if (!TryGetByRootKey(root.Key, out var scope)
            || !AudioStorageRootBinding.TryNormalizeAbsolutePath(root.RootPath, out var path))
        {
            return null;
        }

        return string.Equals(Path.GetFileName(path), scope!.FolderName, StringComparison.OrdinalIgnoreCase)
            ? Path.GetDirectoryName(path)
            : null;
    }

    private static void AddScopeWhenConfigured(
        ISet<LibraryDataScope> enabledScopes,
        LibraryDataScope scope,
        string path)
    {
        if (!string.IsNullOrWhiteSpace(path))
        {
            enabledScopes.Add(scope);
        }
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
