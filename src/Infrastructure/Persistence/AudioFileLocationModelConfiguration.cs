using Microsoft.EntityFrameworkCore;

namespace Cadenza.Infrastructure.Persistence;

// Defines the SQL keys, relationships, and constraints shared by root, folder, and physical file observations.
internal static class AudioFileLocationModelConfiguration
{
    // Registers the location mappings so their stored keys agree with reconciliation.
    public static void Configure(ModelBuilder modelBuilder)
    {
        ConfigureRoots(modelBuilder);
        ConfigureDiscFolderLocations(modelBuilder);
        ConfigureAudioFileLocations(modelBuilder);
        ConfigureUnmatchedAudioLocations(modelBuilder);
    }

    private static void ConfigureUnmatchedAudioLocations(ModelBuilder modelBuilder)
    {
        var builder = modelBuilder.Entity<UnmatchedAudioLocationEntity>();
        builder.ToTable("UnmatchedAudioLocations");
        builder.HasKey(location => new { location.AudioStorageRootId, location.RelativePathKey });
        builder.Property(location => location.RelativePathKey).HasMaxLength(64).IsFixedLength();
        builder.Property(location => location.RelativePath).UseCollation(CadenzaDbContext.CaseInsensitiveCollation).IsRequired();
        builder.HasOne(location => location.AudioStorageRoot)
            .WithMany()
            .HasForeignKey(location => location.AudioStorageRootId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigureRoots(ModelBuilder modelBuilder)
    {
        var builder = modelBuilder.Entity<AudioStorageRootEntity>();
        builder.ToTable("AudioStorageRoots");
        builder.HasKey(root => root.Id);
        builder.Property(root => root.Key)
            .UseCollation(CadenzaDbContext.CaseInsensitiveCollation)
            .HasMaxLength(128)
            .IsRequired();
        builder.Property(root => root.DisplayName)
            .UseCollation(CadenzaDbContext.CaseInsensitiveCollation)
            .HasMaxLength(128)
            .IsRequired();
        builder.Property(root => root.RootPath)
            .UseCollation(CadenzaDbContext.CaseInsensitiveCollation)
            .HasMaxLength(450)
            .IsRequired();
        builder.Property(root => root.Role)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        builder.Property(root => root.PreferencePriority).IsRequired();
        builder.Property(root => root.IsEnabled).IsRequired();
        builder.HasIndex(root => root.Key).IsUnique();
        builder.HasIndex(root => root.RootPath).IsUnique().HasFilter("[IsEnabled] = 1");

        builder.HasData(AudioStorageRootSeeds.Create());
    }

    private static void ConfigureDiscFolderLocations(ModelBuilder modelBuilder)
    {
        var builder = modelBuilder.Entity<DiscFolderLocationEntity>();
        builder.ToTable("DiscFolderLocations");
        builder.HasKey(location => location.Id);
        builder.Property(location => location.ObservedDiscIndex).IsRequired();
        builder.Property(location => location.RelativeFolderPath)
            .UseCollation(CadenzaDbContext.CaseInsensitiveCollation)
            .IsRequired();
        builder.Property(location => location.RelativeFolderPathKey)
            .UseCollation(CadenzaDbContext.CaseInsensitiveCollation)
            .HasMaxLength(64)
            .IsFixedLength()
            .IsRequired();
        builder.Property(location => location.SegmentSuffix)
            .UseCollation(CadenzaDbContext.CaseInsensitiveCollation)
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
            .UseCollation(CadenzaDbContext.CaseInsensitiveCollation)
            .IsRequired();
        builder.Property(location => location.RelativeFilePathKey)
            .UseCollation(CadenzaDbContext.CaseInsensitiveCollation)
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
