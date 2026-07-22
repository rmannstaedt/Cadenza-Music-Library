using Microsoft.EntityFrameworkCore;

namespace MusicLibrary.Infrastructure.Persistence;

internal static class AudioFolderOperationModelConfiguration
{
    public static void Configure(ModelBuilder modelBuilder)
    {
        var operation = modelBuilder.Entity<AudioFolderOperationEntity>();
        operation.ToTable("AudioFolderOperations");
        operation.HasKey(candidate => candidate.Id);
        operation.Property(candidate => candidate.Id).ValueGeneratedNever();
        operation.Property(candidate => candidate.PlanId).IsRequired();
        operation.Property(candidate => candidate.Target)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        operation.Property(candidate => candidate.State)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        operation.Property(candidate => candidate.CreatedAtUtc).IsRequired();
        operation.Property(candidate => candidate.Error).HasMaxLength(2048);
        operation.HasIndex(candidate => candidate.CreatedAtUtc);
        operation.HasIndex(candidate => candidate.State);
        operation.HasIndex(candidate => candidate.ReverseOfOperationId);

        var entry = modelBuilder.Entity<AudioFolderOperationEntryEntity>();
        entry.ToTable("AudioFolderOperationEntries");
        entry.HasKey(candidate => candidate.Id);
        entry.Property(candidate => candidate.EntryId)
            .UseCollation(MusicLibraryDbContext.CaseInsensitiveCollation)
            .HasMaxLength(24)
            .IsFixedLength()
            .IsRequired();
        entry.Property(candidate => candidate.RootKey)
            .UseCollation(MusicLibraryDbContext.CaseInsensitiveCollation)
            .HasMaxLength(128)
            .IsRequired();
        entry.Property(candidate => candidate.SourceRelativePath)
            .UseCollation(MusicLibraryDbContext.CaseInsensitiveCollation)
            .IsRequired();
        entry.Property(candidate => candidate.TargetRelativePath)
            .UseCollation(MusicLibraryDbContext.CaseInsensitiveCollation)
            .IsRequired();
        entry.Property(candidate => candidate.SourcePath)
            .UseCollation(MusicLibraryDbContext.CaseInsensitiveCollation)
            .IsRequired();
        entry.Property(candidate => candidate.TargetPath)
            .UseCollation(MusicLibraryDbContext.CaseInsensitiveCollation)
            .IsRequired();
        entry.Property(candidate => candidate.TargetNamingFormat)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        entry.Property(candidate => candidate.InventoryFingerprint)
            .HasMaxLength(64)
            .IsFixedLength()
            .IsRequired();
        entry.Property(candidate => candidate.PhysicalFilePathsJson).IsRequired();
        entry.Property(candidate => candidate.State)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        entry.Property(candidate => candidate.Error).HasMaxLength(2048);
        entry.HasIndex(candidate => new { candidate.AudioFolderOperationId, candidate.EntryId }).IsUnique();
        entry.HasOne(candidate => candidate.AudioFolderOperation)
            .WithMany(candidate => candidate.Entries)
            .HasForeignKey(candidate => candidate.AudioFolderOperationId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
