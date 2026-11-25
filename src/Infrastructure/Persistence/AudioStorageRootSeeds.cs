using System.Collections.Immutable;
using Cadenza.Application.Filesystem;

namespace Cadenza.Infrastructure.Persistence;

// Keeps historical root IDs and paths reproducible for EF model and migration history.
internal static class AudioStorageRootSeeds
{
    // These IDs and values belong to the historical SQL schema. Runtime root settings
    // are derived separately from the workstation's configured audio storage.
    private static readonly ImmutableArray<Seed> Historical =
    [
        new(1, "NeoclassicalCdRip", "CD-RIP", @"F:\CD-RIP\NEOCLASSICAL", AudioStorageRootRole.Staging, 2),
        new(2, "NeoclassicalMusic", "MUSIC", @"F:\MUSIC\NEOCLASSICAL", AudioStorageRootRole.Curated, 0),
        new(3, "NeoclassicalMusicLessGood", "LESS GOOD", @"F:\MUSIC - LESS GOOD\NEOCLASSICAL", AudioStorageRootRole.Secondary, 1),
        new(4, "BaroqueCdRip", "CD-RIP", @"F:\CD-RIP\BAROQUE", AudioStorageRootRole.Staging, 2),
        new(5, "BaroqueMusic", "MUSIC", @"F:\MUSIC\BAROQUE", AudioStorageRootRole.Curated, 0),
        new(6, "BaroqueMusicLessGood", "LESS GOOD", @"F:\MUSIC - LESS GOOD\BAROQUE", AudioStorageRootRole.Secondary, 1),
        new(7, "ChristmasCdRip", "CD-RIP", @"F:\CD-RIP\CHRISTMAS", AudioStorageRootRole.Staging, 2),
        new(8, "ChristmasMusic", "MUSIC", @"F:\MUSIC\CHRISTMAS", AudioStorageRootRole.Curated, 0),
        new(9, "ChristmasMusicLessGood", "LESS GOOD", @"F:\MUSIC - LESS GOOD\CHRISTMAS", AudioStorageRootRole.Secondary, 1),
        new(10, "ClassicalCdRip", "CD-RIP", @"F:\CD-RIP\CLASSICAL", AudioStorageRootRole.Staging, 2),
        new(11, "ClassicalMusic", "MUSIC", @"F:\MUSIC\CLASSICAL", AudioStorageRootRole.Curated, 0),
        new(12, "ClassicalMusicLessGood", "LESS GOOD", @"F:\MUSIC - LESS GOOD\CLASSICAL", AudioStorageRootRole.Secondary, 1),
        new(13, "ClassicCompilationsCdRip", "CD-RIP", @"F:\CD-RIP\CLASSICAL COMPILATIONS", AudioStorageRootRole.Staging, 2),
        new(14, "ClassicCompilationsMusic", "MUSIC", @"F:\MUSIC\CLASSICAL COMPILATIONS", AudioStorageRootRole.Curated, 0),
        new(15, "ClassicCompilationsMusicLessGood", "LESS GOOD", @"F:\MUSIC - LESS GOOD\CLASSICAL COMPILATIONS", AudioStorageRootRole.Secondary, 1),
        new(16, "EthnicCdRip", "CD-RIP", @"F:\CD-RIP\ETHNIC", AudioStorageRootRole.Staging, 2),
        new(17, "EthnicMusic", "MUSIC", @"F:\MUSIC\ETHNIC", AudioStorageRootRole.Curated, 0),
        new(18, "EthnicMusicLessGood", "LESS GOOD", @"F:\MUSIC - LESS GOOD\ETHNIC", AudioStorageRootRole.Secondary, 1),
        new(19, "FolkCdRip", "CD-RIP", @"F:\CD-RIP\FOLK", AudioStorageRootRole.Staging, 2),
        new(20, "FolkMusic", "MUSIC", @"F:\MUSIC\FOLK", AudioStorageRootRole.Curated, 0),
        new(21, "FolkMusicLessGood", "LESS GOOD", @"F:\MUSIC - LESS GOOD\FOLK", AudioStorageRootRole.Secondary, 1),
        new(22, "GregorianCdRip", "CD-RIP", @"F:\CD-RIP\GREGORIAN", AudioStorageRootRole.Staging, 2),
        new(23, "GregorianMusic", "MUSIC", @"F:\MUSIC\GREGORIAN", AudioStorageRootRole.Curated, 0),
        new(24, "GregorianMusicLessGood", "LESS GOOD", @"F:\MUSIC - LESS GOOD\GREGORIAN", AudioStorageRootRole.Secondary, 1),
        new(25, "HeavyMetalCdRip", "CD-RIP", @"F:\CD-RIP\HEAVY METAL", AudioStorageRootRole.Staging, 2),
        new(26, "HeavyMetalMusic", "MUSIC", @"F:\MUSIC\HEAVY METAL", AudioStorageRootRole.Curated, 0),
        new(27, "HeavyMetalMusicLessGood", "LESS GOOD", @"F:\MUSIC - LESS GOOD\HEAVY METAL", AudioStorageRootRole.Secondary, 1),
        new(28, "JazzNeoCdRip", "CD-RIP", @"F:\CD-RIP\JAZZ & NEO", AudioStorageRootRole.Staging, 2),
        new(29, "JazzNeoMusic", "MUSIC", @"F:\MUSIC\JAZZ & NEO", AudioStorageRootRole.Curated, 0),
        new(30, "JazzNeoMusicLessGood", "LESS GOOD", @"F:\MUSIC - LESS GOOD\JAZZ & NEO", AudioStorageRootRole.Secondary, 1),
        new(31, "ModernCdRip", "CD-RIP", @"F:\CD-RIP\MODERN", AudioStorageRootRole.Staging, 2),
        new(32, "ModernMusic", "MUSIC", @"F:\MUSIC\MODERN", AudioStorageRootRole.Curated, 0),
        new(33, "ModernMusicLessGood", "LESS GOOD", @"F:\MUSIC - LESS GOOD\MODERN", AudioStorageRootRole.Secondary, 1),
        new(34, "CompilationsCdRip", "CD-RIP", @"F:\CD-RIP\MODERN COMPILATIONS", AudioStorageRootRole.Staging, 2),
        new(35, "CompilationsMusic", "MUSIC", @"F:\MUSIC\MODERN COMPILATIONS", AudioStorageRootRole.Curated, 0),
        new(36, "CompilationsMusicLessGood", "LESS GOOD", @"F:\MUSIC - LESS GOOD\MODERN COMPILATIONS", AudioStorageRootRole.Secondary, 1),
        new(37, "MusicalPlaysCdRip", "CD-RIP", @"F:\CD-RIP\MUSICAL & PLAYS", AudioStorageRootRole.Staging, 2),
        new(38, "MusicalPlaysMusic", "MUSIC", @"F:\MUSIC\MUSICAL & PLAYS", AudioStorageRootRole.Curated, 0),
        new(39, "MusicalPlaysMusicLessGood", "LESS GOOD", @"F:\MUSIC - LESS GOOD\MUSICAL & PLAYS", AudioStorageRootRole.Secondary, 1),
        new(40, "NewAgeCdRip", "CD-RIP", @"F:\CD-RIP\NEW AGE", AudioStorageRootRole.Staging, 2),
        new(41, "NewAgeMusic", "MUSIC", @"F:\MUSIC\NEW AGE", AudioStorageRootRole.Curated, 0),
        new(42, "NewAgeMusicLessGood", "LESS GOOD", @"F:\MUSIC - LESS GOOD\NEW AGE", AudioStorageRootRole.Secondary, 1),
        new(43, "RussianCdRip", "CD-RIP", @"F:\CD-RIP\RUSSIAN", AudioStorageRootRole.Staging, 2),
        new(44, "RussianMusic", "MUSIC", @"F:\MUSIC\RUSSIAN", AudioStorageRootRole.Curated, 0),
        new(45, "RussianMusicLessGood", "LESS GOOD", @"F:\MUSIC - LESS GOOD\RUSSIAN", AudioStorageRootRole.Secondary, 1),
        new(46, "SingerSongwriterCdRip", "CD-RIP", @"F:\CD-RIP\SINGER-SONGWRITER", AudioStorageRootRole.Staging, 2),
        new(47, "SingerSongwriterMusic", "MUSIC", @"F:\MUSIC\SINGER-SONGWRITER", AudioStorageRootRole.Curated, 0),
        new(48, "SingerSongwriterMusicLessGood", "LESS GOOD", @"F:\MUSIC - LESS GOOD\SINGER-SONGWRITER", AudioStorageRootRole.Secondary, 1),
        new(49, "SoundsOtherCdRip", "CD-RIP", @"F:\CD-RIP\SOUNDS & OTHER", AudioStorageRootRole.Staging, 2),
        new(50, "SoundsOtherMusic", "MUSIC", @"F:\MUSIC\SOUNDS & OTHER", AudioStorageRootRole.Curated, 0),
        new(51, "SoundsOtherMusicLessGood", "LESS GOOD", @"F:\MUSIC - LESS GOOD\SOUNDS & OTHER", AudioStorageRootRole.Secondary, 1),
        new(52, "TechnoCdRip", "CD-RIP", @"F:\CD-RIP\TECHNO", AudioStorageRootRole.Staging, 2),
        new(53, "TechnoMusic", "MUSIC", @"F:\MUSIC\TECHNO", AudioStorageRootRole.Curated, 0),
        new(54, "TechnoMusicLessGood", "LESS GOOD", @"F:\MUSIC - LESS GOOD\TECHNO", AudioStorageRootRole.Secondary, 1)
    ];

    // Creates fresh seed entities from the frozen root list used by the migration model.
    public static AudioStorageRootEntity[] Create() =>
        Historical.Select(seed => new AudioStorageRootEntity
        {
            Id = seed.Id,
            Key = seed.Key,
            DisplayName = seed.DisplayName,
            RootPath = seed.RootPath,
            Role = seed.Role,
            PreferencePriority = seed.PreferencePriority,
            IsEnabled = true
        }).ToArray();

    // Preserves each historical root's SQL identity, path, and presentation priority.
    private readonly record struct Seed(
        int Id,
        string Key,
        string DisplayName,
        string RootPath,
        AudioStorageRootRole Role,
        int PreferencePriority);
}
