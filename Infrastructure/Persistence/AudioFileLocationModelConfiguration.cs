using Microsoft.EntityFrameworkCore;
using MusicLibrary.Application.Filesystem;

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

        builder.HasData(
            new AudioStorageRootEntity
            {
                Id = 1,
                Key = NeoclassicalCdRipKey,
                DisplayName = "CD-RIP",
                RootPath = @"F:\CD-RIP\NEOCLASSICAL",
                Role = AudioStorageRootRole.Staging,
                PreferencePriority = 2,
                IsEnabled = true
            },
            new AudioStorageRootEntity
            {
                Id = 2,
                Key = NeoclassicalMusicKey,
                DisplayName = "MUSIC",
                RootPath = @"F:\MUSIC\NEOCLASSICAL",
                Role = AudioStorageRootRole.Curated,
                PreferencePriority = 0,
                IsEnabled = true
            },
            new AudioStorageRootEntity
            {
                Id = 3,
                Key = NeoclassicalMusicLessGoodKey,
                DisplayName = "LESS GOOD",
                RootPath = @"F:\MUSIC - LESS GOOD\NEOCLASSICAL",
                Role = AudioStorageRootRole.Secondary,
                PreferencePriority = 1,
                IsEnabled = true
            });
    }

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
