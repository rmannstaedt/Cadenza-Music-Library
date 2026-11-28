using Microsoft.EntityFrameworkCore;
using System.Globalization;
using Cadenza.Application.Models;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;

namespace Cadenza.Infrastructure.Persistence;

// Defines the EF model and revision stamps for catalog content, audio evidence, and operation state.
public sealed class CadenzaDbContext : DbContext
{
    public const string CaseInsensitiveCollation = "Latin1_General_100_CI_AS";

    // Preserve the SQL generation level used before the EF Core 11 update.
    public const int SqlServerCompatibilityLevel = 150;

    // Carries the workspace comparison culture used by derived Music index positions.
    public CadenzaDbContext(DbContextOptions<CadenzaDbContext> options, CultureInfo? musicIndexOrderCulture = null)
        : base(options)
    {
        MusicIndexOrderCulture = musicIndexOrderCulture ?? CultureInfo.CurrentCulture;
    }

    internal CultureInfo MusicIndexOrderCulture { get; }

    public DbSet<Disc> Discs => Set<Disc>();

    public DbSet<Track> Tracks => Set<Track>();

    internal DbSet<GenreDefinition> Genres => Set<GenreDefinition>();

    internal DbSet<GenreSourceBinding> GenreSourceBindings => Set<GenreSourceBinding>();

    internal DbSet<GenreChangeReceipt> GenreChangeReceipts => Set<GenreChangeReceipt>();
    internal DbSet<GenrePresentationSettings> GenrePresentation => Set<GenrePresentationSettings>();

    internal DbSet<MusicIndexTrackPosition> MusicIndexTrackPositions => Set<MusicIndexTrackPosition>();

    public DbSet<CatalogState> CatalogStates => Set<CatalogState>();

    public DbSet<AudioStorageRootEntity> AudioStorageRoots => Set<AudioStorageRootEntity>();

    public DbSet<DiscFolderLocationEntity> DiscFolderLocations => Set<DiscFolderLocationEntity>();

    public DbSet<AudioFileLocationEntity> AudioFileLocations => Set<AudioFileLocationEntity>();

    internal DbSet<UnmatchedAudioLocationEntity> UnmatchedAudioLocations => Set<UnmatchedAudioLocationEntity>();

    public DbSet<AudioFolderOperationEntity> AudioFolderOperations => Set<AudioFolderOperationEntity>();

    public DbSet<AudioFolderOperationEntryEntity> AudioFolderOperationEntries => Set<AudioFolderOperationEntryEntity>();

    internal DbSet<IncrementalImportReceipt> IncrementalImportReceipts => Set<IncrementalImportReceipt>();

    internal DbSet<CatalogRestoreEvidence> CatalogRestoreEvidence => Set<CatalogRestoreEvidence>();

    internal DbSet<AudioGenreMoveIssue> AudioGenreMoveIssues => Set<AudioGenreMoveIssue>();

    internal DbSet<AudioGenreBatchReceipt> AudioGenreBatchReceipts => Set<AudioGenreBatchReceipt>();

    public bool PreserveSuppliedLastModified { get; set; }

    // Stamps catalog revisions before saving so imports and derived positions can detect stale rows.
    public override int SaveChanges()
    {
        StampLastModified();
        return base.SaveChanges();
    }

    // Applies the same revision stamping when the caller saves asynchronously.
    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        StampLastModified();
        return base.SaveChangesAsync(cancellationToken);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.UseCollation(CaseInsensitiveCollation);

        var discBuilder = modelBuilder.Entity<Disc>();
        discBuilder.ToTable("Discs", table => table.HasCheckConstraint(
            "CK_Discs_PortableId", "[PortableId] <> '00000000-0000-0000-0000-000000000000'"));
        discBuilder.HasKey(disc => disc.Id);
        discBuilder.Property(disc => disc.PortableId).HasDefaultValueSql("NEWID()");
        discBuilder.HasIndex(disc => disc.PortableId).IsUnique();
        discBuilder.Property(disc => disc.DiscIndex).IsRequired();
        discBuilder.Property(disc => disc.Media)
            .UseCollation(CaseInsensitiveCollation)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired()
            .HasDefaultValue(DiscMedia.CD)
            .HasSentinel((DiscMedia)(-1));
        discBuilder.Property(disc => disc.Title)
            .UseCollation(CaseInsensitiveCollation)
            .HasMaxLength(256)
            .IsRequired();
        discBuilder.Property(disc => disc.Label)
            .UseCollation(CaseInsensitiveCollation)
            .HasMaxLength(256)
            .IsRequired();
        discBuilder.Property(disc => disc.FiledUnder)
            .UseCollation(CaseInsensitiveCollation)
            .HasMaxLength(256);
        discBuilder.Property(disc => disc.FileFormat)
            .UseCollation(CaseInsensitiveCollation)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired()
            .HasDefaultValue(DiscFileFormat.Unknown);
        discBuilder.Property(disc => disc.FileSampleRate)
            .UseCollation(CaseInsensitiveCollation)
            .HasMaxLength(32);
        discBuilder.Property(disc => disc.FileBitDepth)
            .UseCollation(CaseInsensitiveCollation)
            .HasMaxLength(32);
        discBuilder.Property(disc => disc.FileCodec)
            .UseCollation(CaseInsensitiveCollation)
            .HasMaxLength(32);
        discBuilder.Property(disc => disc.FileBitRate)
            .UseCollation(CaseInsensitiveCollation)
            .HasMaxLength(32);
        discBuilder.Property(disc => disc.Quality)
            .UseCollation(CaseInsensitiveCollation)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired()
            .HasDefaultValue(DiscQuality.Unknown);
        discBuilder.Property(disc => disc.NotesMarkdown)
            .UseCollation(CaseInsensitiveCollation)
            .IsRequired();
        discBuilder.Property(disc => disc.LastModified)
            .IsRequired();
        discBuilder.HasIndex(disc => disc.DiscIndex).IsUnique();
        discBuilder.HasMany(disc => disc.Tracks)
            .WithOne(track => track.Disc)
            .HasForeignKey(track => track.DiscId)
            .OnDelete(DeleteBehavior.Cascade);

        var trackBuilder = modelBuilder.Entity<Track>();
        trackBuilder.ToTable("Tracks", table => table.HasCheckConstraint(
            "CK_Tracks_PortableId", "[PortableId] <> '00000000-0000-0000-0000-000000000000'"));
        trackBuilder.HasKey(track => track.Id);
        trackBuilder.Property(track => track.PortableId).HasDefaultValueSql("NEWID()");
        trackBuilder.HasIndex(track => track.PortableId).IsUnique();
        trackBuilder.Property(track => track.TrackIndex).IsRequired();
        trackBuilder.Property(track => track.Genre)
            .UseCollation(CaseInsensitiveCollation)
            .HasConversion(
                genre => genre.ToString(),
                value => EnumDisplay.ToTrackGenre(value))
            .HasMaxLength(64)
            .IsRequired()
            .HasDefaultValue(TrackGenre.Unknown);
        trackBuilder.Property(track => track.Composer)
            .UseCollation(CaseInsensitiveCollation)
            .HasMaxLength(256)
            .IsRequired();
        trackBuilder.Property(track => track.Opus)
            .UseCollation(CaseInsensitiveCollation)
            .HasMaxLength(128);
        trackBuilder.Property(track => track.Title)
            .UseCollation(CaseInsensitiveCollation)
            .HasMaxLength(256)
            .IsRequired();
        trackBuilder.Property(track => track.Conductor)
            .UseCollation(CaseInsensitiveCollation)
            .HasMaxLength(256);
        trackBuilder.Property(track => track.Orchestra)
            .UseCollation(CaseInsensitiveCollation)
            .HasMaxLength(256);
        trackBuilder.Property(track => track.PerformedBy)
            .UseCollation(CaseInsensitiveCollation)
            .HasMaxLength(1024);
        trackBuilder.Property(track => track.NotesMarkdown)
            .UseCollation(CaseInsensitiveCollation)
            .IsRequired();
        trackBuilder.Property(track => track.LastModified)
            .IsRequired();
        trackBuilder.HasIndex(track => new { track.DiscId, track.TrackIndex }).IsUnique();

        var indexPosition = modelBuilder.Entity<MusicIndexTrackPosition>();
        indexPosition.ToTable("MusicIndexTrackPositions", table => table.HasCheckConstraint(
            "CK_MusicIndexTrackPositions_Positive", "[DisplayPosition] > 0"));
        indexPosition.HasKey(position => position.TrackId).IsClustered(false);
        indexPosition.Property(position => position.TrackId).ValueGeneratedNever();
        indexPosition.Property(position => position.OrderVersion).HasColumnType("binary(32)");
        indexPosition.HasIndex(position => new { position.DiscId, position.DisplayPosition })
            .HasDatabaseName("UX_MusicIndexTrackPositions_Disc_Position").IsUnique().IsClustered();
        indexPosition.HasOne<Track>().WithOne().HasForeignKey<MusicIndexTrackPosition>(position => position.TrackId)
            .OnDelete(DeleteBehavior.Cascade);

        var catalogStateBuilder = modelBuilder.Entity<CatalogState>();
        catalogStateBuilder.ToTable("CatalogState");
        catalogStateBuilder.HasKey(catalogState => catalogState.Id);
        catalogStateBuilder.Property(catalogState => catalogState.Id).ValueGeneratedNever();
        catalogStateBuilder.Property(catalogState => catalogState.NextDiscIndex).IsRequired();

        var receiptBuilder = modelBuilder.Entity<IncrementalImportReceipt>();
        receiptBuilder.ToTable("IncrementalImportReceipts");
        receiptBuilder.HasKey(receipt => receipt.OperationId);
        receiptBuilder.Property(receipt => receipt.OperationId).ValueGeneratedNever();
        receiptBuilder.Property(receipt => receipt.PlanSignature).IsRequired().IsUnicode(false).IsFixedLength().HasMaxLength(64);

        AudioFileLocationModelConfiguration.Configure(modelBuilder);
        AudioFolderOperationModelConfiguration.Configure(modelBuilder);
        ConfigureGenres(modelBuilder);
        var repairEvidence = modelBuilder.Entity<CatalogRestoreEvidence>();
        repairEvidence.HasIndex(evidence => evidence.DiscPortableId);
        repairEvidence.HasIndex(evidence => evidence.TrackPortableId);
        var genreIssue = modelBuilder.Entity<AudioGenreMoveIssue>();
        genreIssue.HasKey(issue => issue.DiscId);
        genreIssue.Property(issue => issue.DestinationGenre)
            .HasConversion(genre => genre.Key, value => EnumDisplay.ToTrackGenre(value))
            .HasMaxLength(64);
        genreIssue.HasOne(issue => issue.Disc).WithOne().HasForeignKey<AudioGenreMoveIssue>(issue => issue.DiscId);
        modelBuilder.Entity<AudioGenreBatchReceipt>().HasKey(receipt => receipt.BatchId);

        base.OnModelCreating(modelBuilder);
    }

    private static void ConfigureGenres(ModelBuilder modelBuilder)
    {
        var genre = modelBuilder.Entity<GenreDefinition>();
        genre.ToTable("Genres");
        genre.HasKey(definition => definition.Key);
        genre.Property(definition => definition.Key)
            .HasConversion(key => key.Key, value => new TrackGenre(value))
            .HasMaxLength(64)
            .ValueGeneratedNever();
        genre.Property(definition => definition.Name).HasMaxLength(128);
        genre.Property(definition => definition.Type).HasConversion<string>().HasMaxLength(16);
        genre.Property(definition => definition.CreditPolicy).HasConversion<string>().HasMaxLength(32);
        genre.HasIndex(definition => definition.Name).IsUnique().HasFilter("[IsRetired] = 0");
        genre.HasData(BuiltInGenres.Definitions);

        var source = modelBuilder.Entity<GenreSourceBinding>();
        source.ToTable("GenreSourceBindings");
        source.HasKey(binding => binding.AudioStorageRootId);
        source.Property(binding => binding.AudioStorageRootId).ValueGeneratedNever();
        source.Property(binding => binding.Genre)
            .HasConversion(key => key.Key, value => new TrackGenre(value))
            .HasMaxLength(64);
        source.Property(binding => binding.LegacyFolderName).HasMaxLength(255);
        source.HasOne<AudioStorageRootEntity>().WithOne()
            .HasForeignKey<GenreSourceBinding>(binding => binding.AudioStorageRootId)
            .OnDelete(DeleteBehavior.Restrict);
        source.HasOne<GenreDefinition>().WithMany().HasForeignKey(binding => binding.Genre)
            .OnDelete(DeleteBehavior.Restrict);

        var receipt = modelBuilder.Entity<GenreChangeReceipt>();
        receipt.HasKey(change => change.OperationId);
        receipt.Property(change => change.OperationId).ValueGeneratedNever();
        receipt.Property(change => change.Signature).IsUnicode(false).IsFixedLength().HasMaxLength(64);

        var presentation = modelBuilder.Entity<GenrePresentationSettings>();
        presentation.HasKey(settings => settings.Id);
        presentation.Property(settings => settings.Id).ValueGeneratedNever();
        presentation.Ignore(settings => settings.NavigationLayout);
        presentation.Property(settings => settings.CuratedLabel).HasMaxLength(AudioTierLabels.MaxLength);
        presentation.Property(settings => settings.StagingLabel).HasMaxLength(AudioTierLabels.MaxLength);
        presentation.Property(settings => settings.SecondaryLabel).HasMaxLength(AudioTierLabels.MaxLength);
    }

    // Stamps changed catalog rows while allowing import and restore to retain supplied revisions.
    private void StampLastModified()
    {
        var now = DateTime.UtcNow;

        foreach (var entry in ChangeTracker.Entries<Disc>())
        {
            if (entry.State == EntityState.Added && entry.Entity.LastModified == default)
            {
                entry.Entity.LastModified = now;
            }
            else if (entry.State == EntityState.Modified && !PreserveSuppliedLastModified)
            {
                entry.Entity.LastModified = GetNextLastModified(
                    now,
                    entry.Entity.LastModified);
            }
        }

        foreach (var entry in ChangeTracker.Entries<Track>())
        {
            if (entry.State == EntityState.Added && entry.Entity.LastModified == default)
            {
                entry.Entity.LastModified = now;
            }
            else if (entry.State == EntityState.Modified && !PreserveSuppliedLastModified)
            {
                entry.Entity.LastModified = GetNextLastModified(
                    now,
                    entry.Entity.LastModified);
            }
        }
    }

    internal static DateTime GetNextLastModified(DateTime now, DateTime previous)
    {
        if (now > previous)
        {
            return now;
        }

        if (previous == DateTime.MaxValue)
        {
            throw new InvalidOperationException(
                "LastModified cannot advance beyond DateTime.MaxValue.");
        }

        return previous.AddTicks(1);
    }
}
