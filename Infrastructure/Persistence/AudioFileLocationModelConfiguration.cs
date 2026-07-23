using Microsoft.EntityFrameworkCore;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Infrastructure.Filesystem;

namespace MusicLibrary.Infrastructure.Persistence;

internal static class AudioFileLocationModelConfiguration
{
    public const string NeoclassicalCdRipKey = "NeoclassicalCdRip";
    public const string NeoclassicalMusicKey = "NeoclassicalMusic";
    public const string NeoclassicalMusicLessGoodKey = "NeoclassicalMusicLessGood";

    public static void Configure(ModelBuilder modelBuilder)
    {
        ConfigureRoots(modelBuilder);
        ConfigureDiscFolderLocations(modelBuilder);
        ConfigureAudioFileLocations(modelBuilder);
    }

    private static void ConfigureRoots(ModelBuilder modelBuilder)
    {
        var builder = modelBuilder.Entity<AudioStorageRootEntity>();
        builder.ToTable("AudioStorageRoots");
        builder.HasKey(root => root.Id);
        builder.Property(root => root.Key)
            .UseCollation(MusicLibraryDbContext.CaseInsensitiveCollation)
            .HasMaxLength(128)
            .IsRequired();
        builder.Property(root => root.DisplayName)
            .UseCollation(MusicLibraryDbContext.CaseInsensitiveCollation)
            .HasMaxLength(128)
            .IsRequired();
        builder.Property(root => root.RootPath)
            .UseCollation(MusicLibraryDbContext.CaseInsensitiveCollation)
            .HasMaxLength(450)
            .IsRequired();
        builder.Property(root => root.Role)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(root => root.PreferencePriority).IsRequired();
        builder.Property(root => root.IsEnabled).IsRequired();
        builder.HasIndex(root => root.Key).IsUnique();
        builder.HasIndex(root => root.RootPath).IsUnique();

        builder.HasData(BuildSeedRoots());
    }

    private static AudioStorageRootEntity[] BuildSeedRoots()
    {
        var configuredRoots = AudioGenreStorageCatalog
            .CreateConfiguredRoots(DefaultAudioStoragePaths.CreateOptions())
            .ToDictionary(root => root.Key, StringComparer.OrdinalIgnoreCase);
        var neoclassical = AudioGenreStorageCatalog.GetByGenreFilter("Neoclassical");
        var roots = new List<AudioStorageRootEntity>();
        roots.AddRange(neoclassical.Roots.Select((root, index) =>
            ToSeedEntity(index + 1, configuredRoots[root.Key])));

        var nextId = 4;
        foreach (var scope in AudioGenreStorageCatalog.Scopes.Where(scope =>
                     !string.Equals(scope.GenreFilter, "Neoclassical", StringComparison.OrdinalIgnoreCase)))
        {
            // Seed IDs are referenced by retained observations and must remain independent of UI pane order.
            foreach (var root in scope.Roots.OrderBy(root => PersistenceSeedOrder(root.Role)))
            {
                roots.Add(ToSeedEntity(nextId++, configuredRoots[root.Key]));
            }
        }

        return roots.ToArray();
    }

    private static int PersistenceSeedOrder(AudioStorageRootRole role) => role switch
    {
        AudioStorageRootRole.Staging => 0,
        AudioStorageRootRole.Curated => 1,
        AudioStorageRootRole.Secondary => 2,
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Unsupported audio storage root role.")
    };

    private static AudioStorageRootEntity ToSeedEntity(
        int id,
        AudioStorageRoot root) =>
        new()
        {
            Id = id,
            Key = root.Key,
            // Preserve historical seed data so a Presentation label change does not require a schema migration.
            // Startup synchronization applies the current configured display name to live roots.
            DisplayName = root.Role == AudioStorageRootRole.Staging ? "CD-RIP" : root.DisplayName,
            RootPath = root.RootPath,
            Role = root.Role,
            PreferencePriority = root.PreferencePriority,
            IsEnabled = true
        };

    private static void ConfigureDiscFolderLocations(ModelBuilder modelBuilder)
    {
        var builder = modelBuilder.Entity<DiscFolderLocationEntity>();
        builder.ToTable("DiscFolderLocations");
        builder.HasKey(location => location.Id);
        builder.Property(location => location.ObservedDiscIndex).IsRequired();
        builder.Property(location => location.RelativeFolderPath)
            .UseCollation(MusicLibraryDbContext.CaseInsensitiveCollation)
            .IsRequired();
        builder.Property(location => location.RelativeFolderPathKey)
            .UseCollation(MusicLibraryDbContext.CaseInsensitiveCollation)
            .HasMaxLength(64)
            .IsFixedLength()
            .IsRequired();
        builder.Property(location => location.SegmentSuffix)
            .UseCollation(MusicLibraryDbContext.CaseInsensitiveCollation)
            .HasMaxLength(1);
        builder.Property(location => location.NamingFormat)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(location => location.Status)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        builder.HasIndex(location => new
            {
                location.AudioStorageRootId,
                location.RelativeFolderPathKey
            })
            .IsUnique();
        builder.HasIndex(location => location.DiscId);
        builder.HasIndex(location => location.ObservedDiscIndex);
        builder.HasOne(location => location.Disc)
            .WithMany()
            .HasForeignKey(location => location.DiscId)
            .OnDelete(DeleteBehavior.SetNull);
        builder.HasOne(location => location.AudioStorageRoot)
            .WithMany(root => root.DiscFolderLocations)
            .HasForeignKey(location => location.AudioStorageRootId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigureAudioFileLocations(ModelBuilder modelBuilder)
    {
        var builder = modelBuilder.Entity<AudioFileLocationEntity>();
        builder.ToTable("AudioFileLocations");
        builder.HasKey(location => location.Id);
        builder.Property(location => location.RelativeFilePath)
            .UseCollation(MusicLibraryDbContext.CaseInsensitiveCollation)
            .IsRequired();
        builder.Property(location => location.RelativeFilePathKey)
            .UseCollation(MusicLibraryDbContext.CaseInsensitiveCollation)
            .HasMaxLength(64)
            .IsFixedLength()
            .IsRequired();
        builder.Property(location => location.Status)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        builder.HasIndex(location => new
            {
                location.DiscFolderLocationId,
                location.RelativeFilePathKey
            })
            .IsUnique();
        builder.HasOne(location => location.DiscFolderLocation)
            .WithMany(discFolderLocation => discFolderLocation.AudioFiles)
            .HasForeignKey(location => location.DiscFolderLocationId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
