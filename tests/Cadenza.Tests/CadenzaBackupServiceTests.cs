using System.Data;
using System.Data.Common;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Cadenza.Application.Models;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;
using Cadenza.Infrastructure.Backup;
using Cadenza.Infrastructure.Import;
using Cadenza.Infrastructure.Persistence;

namespace Cadenza.Tests;

public sealed class CadenzaBackupServiceTests
{
    [Theory]
    [InlineData(DiscMedia.File, DiscFileFormat.Unknown, null, null, null, null)]
    [InlineData(DiscMedia.BluRay, DiscFileFormat.Lossless, "96 kHz", "24 bit", null, null)]
    [InlineData(DiscMedia.BluRay, DiscFileFormat.Lossy, "96 kHz", null, "Opus", "320 kbps")]
    public void Backup_mapper_round_trips_supported_audio_metadata(
        DiscMedia media,
        DiscFileFormat format,
        string? expectedSampleRate,
        string? expectedBitDepth,
        string? expectedCodec,
        string? expectedBitRate)
    {
        var disc = new Disc
        {
            Id = 1,
            DiscIndex = 42,
            Title = "Audio metadata disc",
            Media = media,
            FileFormat = format,
            FileSampleRate = "96 kHz",
            FileBitDepth = "24 bit",
            FileCodec = "Opus",
            FileBitRate = "320 kbps"
        };

        var backupDisc = CadenzaBackupMapper.ToBackupDisc(
            disc,
            new Dictionary<int, Track[]>());
        var restoredDisc = CadenzaBackupMapper.ToImportedDiscWithoutTracks(
            backupDisc,
            DateTime.UtcNow);

        restoredDisc.Media.Should().Be(media);
        restoredDisc.FileFormat.Should().Be(format);
        restoredDisc.FileSampleRate.Should().Be(expectedSampleRate);
        restoredDisc.FileBitDepth.Should().Be(expectedBitDepth);
        restoredDisc.FileCodec.Should().Be(expectedCodec);
        restoredDisc.FileBitRate.Should().Be(expectedBitRate);
    }

    [Fact]
    public async Task Export_writes_versioned_catalog_backup()
    {
        var databaseName = $"Cadenza_BackupExport_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var options = CreateOptions(connectionString);
        var cancellationToken = TestContext.Current.CancellationToken;
        var backupPath = Path.Combine(
            Path.GetTempPath(),
            $"Cadenza-{Guid.NewGuid():N}.cadenza.json");

        try
        {
            await using (var dbContext = new CadenzaDbContext(options))
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);

                var disc = new Disc
                {
                    DiscIndex = 42,
                    Title = "Backup Disc",
                    Label = "Example Label",
                    FiledUnder = "Bach",
                    Media = DiscMedia.File,
                    FileFormat = DiscFileFormat.Lossless,
                    FileSampleRate = "96 kHz",
                    FileBitDepth = "24 bit",
                    Quality = DiscQuality.Good,
                    NotesMarkdown = "Disc notes"
                };
                disc.Tracks.Add(new Track
                {
                    TrackIndex = 1,
                    Genre = TrackGenre.Baroque,
                    Composer = "Bach, J. S.",
                    Opus = "BWV 42",
                    Title = "Backup Track",
                    Conductor = "Example Conductor",
                    Orchestra = "Example Orchestra",
                    PerformedBy = "Example Performer",
                    NotesMarkdown = "Track notes"
                });

                await dbContext.Discs.AddAsync(disc, cancellationToken);
                await dbContext.CatalogStates.AddAsync(
                    new CatalogState
                    {
                        Id = 1,
                        NextDiscIndex = 99
                    },
                    cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            var service = new CadenzaBackupService(new TestDbContextFactory(options));

            await service.ExportAsync(backupPath, cancellationToken);

            var json = await File.ReadAllTextAsync(backupPath, cancellationToken);
            var document = JsonSerializer.Deserialize<CadenzaBackupDocument>(
                json,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

            document.Should().NotBeNull();
            document!.FormatVersion.Should().Be(CadenzaBackupService.CurrentFormatVersion);
            document.NextDiscIndex.Should().Be(99);
            document.Discs.Should().ContainSingle();

            var exportedDisc = document.Discs.Single();
            exportedDisc.DiscIndex.Should().Be(42);
            exportedDisc.Title.Should().Be("Backup Disc");
            exportedDisc.Label.Should().Be("Example Label");
            exportedDisc.FiledUnder.Should().Be("Bach");
            exportedDisc.Media.Should().Be(nameof(DiscMedia.File));
            exportedDisc.FileFormat.Should().Be(nameof(DiscFileFormat.Lossless));
            exportedDisc.FileSampleRate.Should().Be("96 kHz");
            exportedDisc.FileBitDepth.Should().Be("24 bit");
            exportedDisc.FileCodec.Should().BeNull();
            exportedDisc.FileBitRate.Should().BeNull();
            exportedDisc.Quality.Should().Be(nameof(DiscQuality.Good));
            exportedDisc.NotesMarkdown.Should().Be("Disc notes");
            exportedDisc.Tracks.Should().ContainSingle();

            var exportedTrack = exportedDisc.Tracks.Single();
            exportedTrack.TrackIndex.Should().Be(1);
            exportedTrack.Genre.Should().Be(nameof(TrackGenre.Baroque));
            exportedTrack.Composer.Should().Be("Bach, J. S.");
            exportedTrack.Opus.Should().Be("BWV 42");
            exportedTrack.Title.Should().Be("Backup Track");
            exportedTrack.Conductor.Should().Be("Example Conductor");
            exportedTrack.Orchestra.Should().Be("Example Orchestra");
            exportedTrack.FiledUnder.Should().BeNull();
            exportedTrack.PerformedBy.Should().Be("Example Performer");
            exportedTrack.NotesMarkdown.Should().Be("Track notes");
        }
        finally
        {
            DeleteFileIfExists(backupPath);
            await DeleteDatabaseAsync(options);
        }
    }

    [Fact]
    public async Task Export_reads_every_query_inside_one_serializable_transaction()
    {
        var databaseName = $"Cadenza_BackupIsolation_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var interceptor = new ExportTransactionInterceptor();
        var options = CreateOptions(connectionString, interceptor);
        var cancellationToken = TestContext.Current.CancellationToken;
        var backupPath = Path.Combine(
            Path.GetTempPath(),
            $"Cadenza-{Guid.NewGuid():N}.cadenza.json");

        try
        {
            await using (var dbContext = new CadenzaDbContext(options))
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);
            }

            interceptor.Reset();
            var service = new CadenzaBackupService(new TestDbContextFactory(options));

            await service.ExportAsync(backupPath, cancellationToken);

            interceptor.ReaderIsolationLevels.Should().NotBeEmpty();
            interceptor.ReaderIsolationLevels.Should().OnlyContain(
                isolationLevel => isolationLevel == IsolationLevel.Serializable);

            var json = await File.ReadAllTextAsync(backupPath, cancellationToken);
            JsonSerializer.Deserialize<CadenzaBackupDocument>(
                    json,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                .Should()
                .NotBeNull();
        }
        finally
        {
            DeleteFileIfExists(backupPath);
            await DeleteDatabaseAsync(options);
        }
    }

    [Fact]
    public async Task Failed_backup_replacement_preserves_existing_file_and_removes_staged_file()
    {
        var databaseName = $"Cadenza_BackupExportFailure_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var options = CreateOptions(connectionString);
        var cancellationToken = TestContext.Current.CancellationToken;
        var backupPath = Path.Combine(
            Path.GetTempPath(),
            $"Cadenza-{Guid.NewGuid():N}.cadenza.json");
        const string existingBackup = "existing backup content";

        try
        {
            await using (var dbContext = new CadenzaDbContext(options))
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);
            }

            await File.WriteAllTextAsync(backupPath, existingBackup, cancellationToken);
            await using var lockedTarget = new FileStream(
                backupPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read);
            var service = new CadenzaBackupService(new TestDbContextFactory(options));
            var act = () => service.ExportAsync(backupPath, cancellationToken);

            var exception = await act.Should().ThrowAsync<Exception>();
            (exception.Which is IOException or UnauthorizedAccessException).Should().BeTrue();

            (await File.ReadAllTextAsync(backupPath, cancellationToken)).Should().Be(existingBackup);
            Directory.GetFiles(
                    Path.GetDirectoryName(backupPath)!,
                    $".{Path.GetFileName(backupPath)}.*.tmp")
                .Should().BeEmpty();
        }
        finally
        {
            DeleteFileIfExists(backupPath);
            await DeleteDatabaseAsync(options);
        }
    }

    [Fact]
    public async Task Replace_from_backup_validates_then_replaces_catalog()
    {
        var databaseName = $"Cadenza_BackupImport_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var options = CreateOptions(connectionString);
        var cancellationToken = TestContext.Current.CancellationToken;
        var backupPath = Path.Combine(
            Path.GetTempPath(),
            $"Cadenza-{Guid.NewGuid():N}.cadenza.json");
        var discModified = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        var trackModified = new DateTime(2026, 2, 3, 4, 5, 6, DateTimeKind.Utc);

        try
        {
            await using (var dbContext = new CadenzaDbContext(options))
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);
                var oldDisc = new Disc
                {
                    DiscIndex = 1,
                    Title = "Old Disc",
                    Label = string.Empty,
                    Quality = DiscQuality.Unknown,
                    NotesMarkdown = string.Empty
                };
                oldDisc.Tracks.Add(new Track
                {
                    TrackIndex = 1,
                    Genre = TrackGenre.Modern,
                    Composer = string.Empty,
                    Title = "Old Track",
                    NotesMarkdown = string.Empty
                });
                await dbContext.Discs.AddAsync(oldDisc, cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            var document = new CadenzaBackupDocument(
                5,
                DateTime.UtcNow,
                "Cadenza",
                "1.0",
                123,
                new[]
                {
                    new CadenzaBackupDisc(
                        77,
                        "Imported Disc",
                        "Imported Label",
                        "Imported Filed Under",
                        nameof(DiscMedia.File),
                        nameof(DiscFileFormat.Lossy),
                        "48 kHz",
                        null,
                        "Opus",
                        "320 kbps",
                        nameof(DiscQuality.Good),
                        "Imported disc notes",
                        discModified,
                        new[]
                        {
                            new CadenzaBackupTrack(
                                5,
                                nameof(TrackGenre.Baroque),
                                "Imported Composer",
                                "Imported Opus",
                                "Imported Track",
                                "Imported Conductor",
                                "Imported Orchestra",
                                null,
                                "Imported Performer",
                                "Imported track notes",
                                trackModified)
                        })
                });
            await WriteBackupAsync(backupPath, document, cancellationToken);

            var service = new CadenzaBackupService(new TestDbContextFactory(options));

            await service.ReplaceFromBackupAsync(backupPath, cancellationToken);

            await using var verifyContext = new CadenzaDbContext(options);
            var importedDisc = await verifyContext.Discs
                .Include(disc => disc.Tracks)
                .SingleAsync(cancellationToken);
            var importedTrack = importedDisc.Tracks.Single();
            var catalogState = await verifyContext.CatalogStates.SingleAsync(cancellationToken);

            importedDisc.DiscIndex.Should().Be(77);
            importedDisc.Title.Should().Be("Imported Disc");
            importedDisc.Label.Should().Be("Imported Label");
            importedDisc.FiledUnder.Should().Be("Imported Filed Under");
            importedDisc.Media.Should().Be(DiscMedia.File);
            importedDisc.FileFormat.Should().Be(DiscFileFormat.Lossy);
            importedDisc.FileSampleRate.Should().Be("48 kHz");
            importedDisc.FileBitDepth.Should().BeNull();
            importedDisc.FileCodec.Should().Be("Opus");
            importedDisc.FileBitRate.Should().Be("320 kbps");
            importedDisc.Quality.Should().Be(DiscQuality.Good);
            importedDisc.NotesMarkdown.Should().Be("Imported disc notes");
            importedDisc.LastModified.Should().Be(discModified);
            importedTrack.TrackIndex.Should().Be(5);
            importedTrack.Genre.Should().Be(TrackGenre.Baroque);
            importedTrack.Composer.Should().Be("Imported Composer");
            importedTrack.Opus.Should().Be("Imported Opus");
            importedTrack.Title.Should().Be("Imported Track");
            importedTrack.Conductor.Should().Be("Imported Conductor");
            importedTrack.Orchestra.Should().Be("Imported Orchestra");
            importedTrack.PerformedBy.Should().Be("Imported Performer");
            importedTrack.NotesMarkdown.Should().Be("Imported track notes");
            importedTrack.LastModified.Should().Be(trackModified);
            catalogState.NextDiscIndex.Should().Be(123);
        }
        finally
        {
            DeleteFileIfExists(backupPath);
            await DeleteDatabaseAsync(options);
        }
    }

    [Fact]
    public async Task Replace_from_legacy_backup_moves_track_filed_under_to_disc()
    {
        var databaseName = $"Cadenza_LegacyFiledUnder_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var options = CreateOptions(connectionString);
        var cancellationToken = TestContext.Current.CancellationToken;
        var backupPath = Path.Combine(
            Path.GetTempPath(),
            $"Cadenza-{Guid.NewGuid():N}.cadenza.json");

        try
        {
            await using (var dbContext = new CadenzaDbContext(options))
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);
            }

            var document = new CadenzaBackupDocument(
                3,
                DateTime.UtcNow,
                "Cadenza",
                "1.0",
                78,
                new[]
                {
                    new CadenzaBackupDisc(
                        77,
                        "Legacy Disc",
                        string.Empty,
                        null,
                        nameof(DiscMedia.CD),
                        null,
                        null,
                        null,
                        null,
                        null,
                        nameof(DiscQuality.Unknown),
                        string.Empty,
                        DateTime.UtcNow,
                        new[]
                        {
                            new CadenzaBackupTrack(
                                1,
                                nameof(TrackGenre.Baroque),
                                "Legacy Composer",
                                null,
                                "Legacy Track",
                                null,
                                null,
                                "Legacy Filed Under",
                                null,
                                string.Empty,
                                DateTime.UtcNow)
                        })
                });
            await WriteBackupAsync(backupPath, document, cancellationToken);

            var service = new CadenzaBackupService(new TestDbContextFactory(options));

            await service.ReplaceFromBackupAsync(backupPath, cancellationToken);

            await using var verifyContext = new CadenzaDbContext(options);
            var importedDisc = await verifyContext.Discs
                .Include(disc => disc.Tracks)
                .SingleAsync(cancellationToken);

            importedDisc.FiledUnder.Should().Be("Legacy Filed Under");
            importedDisc.Tracks.Single().Title.Should().Be("Legacy Track");
        }
        finally
        {
            DeleteFileIfExists(backupPath);
            await DeleteDatabaseAsync(options);
        }
    }

    [Fact]
    public async Task Replace_from_backup_infers_file_only_when_media_is_missing()
    {
        var databaseName = $"Cadenza_BackupMissingMediaInference_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var options = CreateOptions(connectionString);
        var cancellationToken = TestContext.Current.CancellationToken;
        var backupPath = Path.Combine(
            Path.GetTempPath(),
            $"Cadenza-{Guid.NewGuid():N}.cadenza.json");

        try
        {
            await using (var dbContext = new CadenzaDbContext(options))
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);
            }

            var document = new CadenzaBackupDocument(
                4,
                DateTime.UtcNow,
                "Cadenza",
                "1.0",
                79,
                new[]
                {
                    new CadenzaBackupDisc(
                        78,
                        "Legacy File Disc",
                        string.Empty,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        nameof(DiscQuality.Unknown),
                        "Downloaded FLAC album",
                        DateTime.UtcNow,
                        new[]
                        {
                            new CadenzaBackupTrack(
                                1,
                                nameof(TrackGenre.Modern),
                                "Composer",
                                null,
                                "Track",
                                null,
                                null,
                                null,
                                "Performer",
                                string.Empty,
                                DateTime.UtcNow)
                        }),
                    new CadenzaBackupDisc(
                        79,
                        "Explicit CD Disc",
                        string.Empty,
                        null,
                        nameof(DiscMedia.CD),
                        null,
                        null,
                        null,
                        null,
                        null,
                        nameof(DiscQuality.Unknown),
                        "Downloaded FLAC album",
                        DateTime.UtcNow,
                        new[]
                        {
                            new CadenzaBackupTrack(
                                1,
                                nameof(TrackGenre.Modern),
                                "Composer",
                                null,
                                "Track",
                                null,
                                null,
                                null,
                                "Performer",
                                string.Empty,
                                DateTime.UtcNow)
                        })
                });
            await WriteBackupAsync(backupPath, document, cancellationToken);

            var service = new CadenzaBackupService(new TestDbContextFactory(options));

            await service.ReplaceFromBackupAsync(backupPath, cancellationToken);

            await using var verifyContext = new CadenzaDbContext(options);
            var discs = await verifyContext.Discs
                .OrderBy(disc => disc.DiscIndex)
                .ToArrayAsync(cancellationToken);

            discs[0].Media.Should().Be(DiscMedia.File);
            discs[0].FileFormat.Should().Be(DiscFileFormat.Lossless);
            discs[1].Media.Should().Be(DiscMedia.CD);
            discs[1].FileFormat.Should().Be(DiscFileFormat.Unknown);
        }
        finally
        {
            DeleteFileIfExists(backupPath);
            await DeleteDatabaseAsync(options);
        }
    }

    [Fact]
    public async Task Replace_from_backup_accepts_classic_and_classical_genres_as_classical()
    {
        var databaseName = $"Cadenza_BackupClassicalGenre_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var options = CreateOptions(connectionString);
        var cancellationToken = TestContext.Current.CancellationToken;
        var backupPath = Path.Combine(
            Path.GetTempPath(),
            $"Cadenza-{Guid.NewGuid():N}.cadenza.json");

        try
        {
            await using (var dbContext = new CadenzaDbContext(options))
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);
            }

            var document = new CadenzaBackupDocument(
                5,
                DateTime.UtcNow,
                "Cadenza",
                "1.0",
                3,
                new[]
                {
                    CreateGenreBackupDisc(1, "Classic"),
                    CreateGenreBackupDisc(2, "Classical")
                });
            await WriteBackupAsync(backupPath, document, cancellationToken);

            var service = new CadenzaBackupService(new TestDbContextFactory(options));

            await service.ReplaceFromBackupAsync(backupPath, cancellationToken);

            await using var verifyContext = new CadenzaDbContext(options);
            var genres = await verifyContext.Tracks
                .OrderBy(track => track.DiscId)
                .Select(track => track.Genre)
                .ToArrayAsync(cancellationToken);

            genres.Should().Equal(TrackGenre.Classical, TrackGenre.Classical);
        }
        finally
        {
            DeleteFileIfExists(backupPath);
            await DeleteDatabaseAsync(options);
        }
    }

    [Fact]
    public async Task Replace_from_backup_assigns_missing_track_indexes()
    {
        var databaseName = $"Cadenza_BackupImportTrackIndex_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var options = CreateOptions(connectionString);
        var cancellationToken = TestContext.Current.CancellationToken;
        var backupPath = Path.Combine(
            Path.GetTempPath(),
            $"Cadenza-{Guid.NewGuid():N}.cadenza.json");

        try
        {
            await using (var dbContext = new CadenzaDbContext(options))
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);
            }

            var document = new CadenzaBackupDocument(
                5,
                DateTime.UtcNow,
                "Cadenza",
                "1.0",
                2,
                new[]
                {
                    new CadenzaBackupDisc(
                        1,
                        "Imported Disc",
                        string.Empty,
                        null,
                        nameof(DiscMedia.CD),
                        null,
                        null,
                        null,
                        null,
                        null,
                        nameof(DiscQuality.Unknown),
                        string.Empty,
                        DateTime.UtcNow,
                        new[]
                        {
                            new CadenzaBackupTrack(
                                0,
                                nameof(TrackGenre.Modern),
                                "Composer",
                                null,
                                "First Track",
                                null,
                                null,
                                null,
                                null,
                                string.Empty,
                                DateTime.UtcNow),
                            new CadenzaBackupTrack(
                                0,
                                nameof(TrackGenre.Modern),
                                "Composer",
                                null,
                                "Second Track",
                                null,
                                null,
                                null,
                                null,
                                string.Empty,
                                DateTime.UtcNow)
                        })
                });
            await WriteBackupAsync(backupPath, document, cancellationToken);

            var service = new CadenzaBackupService(new TestDbContextFactory(options));

            await service.ReplaceFromBackupAsync(backupPath, cancellationToken);

            await using var verifyContext = new CadenzaDbContext(options);
            var trackIndexes = await verifyContext.Tracks
                .OrderBy(track => track.Title)
                .Select(track => track.TrackIndex)
                .ToArrayAsync(cancellationToken);
            trackIndexes.Should().Equal(1, 2);
        }
        finally
        {
            DeleteFileIfExists(backupPath);
            await DeleteDatabaseAsync(options);
        }
    }

    [Fact]
    public async Task Replace_from_backup_accepts_sounds_other_track_without_composer_or_performer()
    {
        var databaseName = $"Cadenza_BackupImportSoundsOther_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var options = CreateOptions(connectionString);
        var cancellationToken = TestContext.Current.CancellationToken;
        var backupPath = Path.Combine(
            Path.GetTempPath(),
            $"Cadenza-{Guid.NewGuid():N}.cadenza.json");

        try
        {
            await using (var dbContext = new CadenzaDbContext(options))
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);
            }

            var document = new CadenzaBackupDocument(
                5,
                DateTime.UtcNow,
                "Cadenza",
                "1.0",
                655,
                new[]
                {
                    new CadenzaBackupDisc(
                        654,
                        "dawn chorus",
                        string.Empty,
                        null,
                        nameof(DiscMedia.CD),
                        null,
                        null,
                        null,
                        null,
                        null,
                        nameof(DiscQuality.Unknown),
                        "birdsong",
                        DateTime.UtcNow,
                        new[]
                        {
                            new CadenzaBackupTrack(
                                1,
                                nameof(TrackGenre.SoundsOther),
                                string.Empty,
                                null,
                                "dawn chorus",
                                null,
                                null,
                                string.Empty,
                                null,
                                string.Empty,
                                DateTime.UtcNow)
                        })
                });
            await WriteBackupAsync(backupPath, document, cancellationToken);

            var service = new CadenzaBackupService(new TestDbContextFactory(options));

            await service.ReplaceFromBackupAsync(backupPath, cancellationToken);

            await using var verificationContext = new CadenzaDbContext(options);
            var track = await verificationContext.Tracks.SingleAsync(cancellationToken);
            track.Genre.Should().Be(TrackGenre.SoundsOther);
            track.Composer.Should().BeEmpty();
            track.PerformedBy.Should().BeNull();
        }
        finally
        {
            DeleteFileIfExists(backupPath);
            await DeleteDatabaseAsync(options);
        }
    }

    [Fact]
    public async Task Replace_from_backup_normalizes_legacy_other_track_without_composer_or_performer()
    {
        var databaseName = $"Cadenza_BackupImportLegacyOther_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var options = CreateOptions(connectionString);
        var cancellationToken = TestContext.Current.CancellationToken;
        var backupPath = Path.Combine(
            Path.GetTempPath(),
            $"Cadenza-{Guid.NewGuid():N}.cadenza.json");

        try
        {
            await using (var dbContext = new CadenzaDbContext(options))
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);
            }

            var document = new CadenzaBackupDocument(
                5,
                DateTime.UtcNow,
                "Cadenza",
                "1.0",
                655,
                new[]
                {
                    new CadenzaBackupDisc(
                        654,
                        "dawn chorus",
                        string.Empty,
                        null,
                        nameof(DiscMedia.CD),
                        null,
                        null,
                        null,
                        null,
                        null,
                        nameof(DiscQuality.Unknown),
                        "birdsong",
                        DateTime.UtcNow,
                        new[]
                        {
                            new CadenzaBackupTrack(
                                1,
                                nameof(TrackGenre.Other),
                                string.Empty,
                                null,
                                "dawn chorus",
                                null,
                                null,
                                string.Empty,
                                null,
                                string.Empty,
                                DateTime.UtcNow)
                        })
                });
            await WriteBackupAsync(backupPath, document, cancellationToken);

            var service = new CadenzaBackupService(new TestDbContextFactory(options));

            await service.ReplaceFromBackupAsync(backupPath, cancellationToken);

            await using var verificationContext = new CadenzaDbContext(options);
            var track = await verificationContext.Tracks.SingleAsync(cancellationToken);
            track.Genre.Should().Be(TrackGenre.SoundsOther);
            track.Composer.Should().BeEmpty();
            track.PerformedBy.Should().BeNull();
        }
        finally
        {
            DeleteFileIfExists(backupPath);
            await DeleteDatabaseAsync(options);
        }
    }

    [Fact]
    public async Task Replace_from_backup_does_not_clear_catalog_when_validation_fails()
    {
        var databaseName = $"Cadenza_BackupImportValidation_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var options = CreateOptions(connectionString);
        var cancellationToken = TestContext.Current.CancellationToken;
        var backupPath = Path.Combine(
            Path.GetTempPath(),
            $"Cadenza-{Guid.NewGuid():N}.cadenza.json");

        try
        {
            await using (var dbContext = new CadenzaDbContext(options))
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);
                var seededDisc = new Disc
                {
                    DiscIndex = 9,
                    Title = "Existing Disc",
                    Label = string.Empty,
                    Quality = DiscQuality.Unknown,
                    NotesMarkdown = string.Empty
                };
                seededDisc.Tracks.Add(new Track
                {
                    TrackIndex = 1,
                    Genre = TrackGenre.Modern,
                    Composer = string.Empty,
                    Title = "Existing Track",
                    NotesMarkdown = string.Empty
                });
                await dbContext.Discs.AddAsync(seededDisc, cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            var invalidDocument = new CadenzaBackupDocument(
                5,
                DateTime.UtcNow,
                "Cadenza",
                "1.0",
                1,
                new[]
                {
                    CreateMinimalBackupDisc(5, "Duplicate A"),
                    CreateMinimalBackupDisc(5, "Duplicate B")
                });
            await WriteBackupAsync(backupPath, invalidDocument, cancellationToken);

            var service = new CadenzaBackupService(new TestDbContextFactory(options));

            await service.Invoking(candidate => candidate.ReplaceFromBackupAsync(backupPath, cancellationToken))
                .Should().ThrowAsync<InvalidDataException>();

            await using var verifyContext = new CadenzaDbContext(options);
            var existingDisc = await verifyContext.Discs
                .Include(disc => disc.Tracks)
                .SingleAsync(cancellationToken);
            existingDisc.DiscIndex.Should().Be(9);
            existingDisc.Title.Should().Be("Existing Disc");
            existingDisc.Tracks.Single().Title.Should().Be("Existing Track");
        }
        finally
        {
            DeleteFileIfExists(backupPath);
            await DeleteDatabaseAsync(options);
        }
    }

    [Fact]
    public async Task Import_new_or_modified_updates_only_rows_with_newer_lastmodified()
    {
        var databaseName = $"Cadenza_BackupIncremental_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var options = CreateOptions(connectionString);
        var cancellationToken = TestContext.Current.CancellationToken;
        var backupPath = Path.Combine(
            Path.GetTempPath(),
            $"Cadenza-{Guid.NewGuid():N}.cadenza.json");
        var existingModified = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var importedModified = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc);

        try
        {
            await using (var dbContext = new CadenzaDbContext(options)
            {
                PreserveSuppliedLastModified = true
            })
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);
                var existingDisc = new Disc
                {
                    DiscIndex = 3,
                    Title = "Existing Disc",
                    Label = string.Empty,
                    Quality = DiscQuality.Unknown,
                    NotesMarkdown = string.Empty,
                    LastModified = existingModified
                };
                existingDisc.Tracks.Add(new Track
                {
                    TrackIndex = 1,
                    Genre = TrackGenre.Modern,
                    Composer = string.Empty,
                    Title = "Existing Track",
                    NotesMarkdown = string.Empty,
                    LastModified = existingModified
                });
                await dbContext.Discs.AddAsync(existingDisc, cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            var document = new CadenzaBackupDocument(
                5,
                DateTime.UtcNow,
                "Cadenza",
                "1.0",
                4,
                new[]
                {
                    new CadenzaBackupDisc(
                        3,
                        string.Empty,
                        string.Empty,
                        null,
                        nameof(DiscMedia.CD),
                        null,
                        null,
                        null,
                        null,
                        null,
                        nameof(DiscQuality.Unknown),
                        string.Empty,
                        null,
                        new[]
                        {
                            new CadenzaBackupTrack(
                                1,
                                nameof(TrackGenre.Modern),
                                "Imported Composer",
                                null,
                                "Imported Track",
                                null,
                                null,
                                null,
                                null,
                                "Imported notes",
                                importedModified),
                            new CadenzaBackupTrack(
                                2,
                                "DefinitelyNotAValidGenre",
                                string.Empty,
                                null,
                                string.Empty,
                                null,
                                null,
                                null,
                                null,
                                string.Empty,
                                null)
                        })
                });
            await WriteBackupAsync(backupPath, document, cancellationToken);

            var service = new CadenzaBackupService(new TestDbContextFactory(options));

            var legacyPreview = await service.PrepareIncrementalImportAsync(backupPath, Guid.NewGuid(), cancellationToken);
            legacyPreview.Summary.AppliedCount.Should().Be(0);
            var match = legacyPreview.Changes.Single(change => change.LegacyMatch is not null);
            match.TrackIndex.Should().Be(1);
            var approval = (await service.ReviewLegacyImportMatchesAsync(
                legacyPreview, [match.LegacyMatch!], Guid.NewGuid(), cancellationToken))!;
            var preview = approval.Summary;

            preview.UpdatedTrackCount.Should().Be(1);
            preview.UpdatedDiscCount.Should().Be(0);
            preview.SkippedDiscCount.Should().Be(1);
            preview.SkippedTrackCount.Should().Be(1);

            await using (var previewContext = new CadenzaDbContext(options))
            {
                var previewTrack = await previewContext.Tracks.SingleAsync(cancellationToken);
                previewTrack.Title.Should().Be("Existing Track");
                previewTrack.LastModified.Should().Be(existingModified);
            }

            var outcome = await service.ApplyIncrementalImportAsync(approval, cancellationToken);
            outcome.Status.Should().Be(CadenzaIncrementalImportStatus.Committed);
            var result = outcome.Result!;

            result.UpdatedTrackCount.Should().Be(1);
            result.UpdatedDiscCount.Should().Be(0);
            result.SkippedDiscCount.Should().Be(1);
            result.SkippedTrackCount.Should().Be(1);

            await using var verifyContext = new CadenzaDbContext(options);
            var disc = await verifyContext.Discs
                .Include(candidate => candidate.Tracks)
                .SingleAsync(cancellationToken);
            disc.Title.Should().Be("Existing Disc");
            disc.LastModified.Should().Be(existingModified);

            var track = disc.Tracks.Single();
            track.TrackIndex.Should().Be(1);
            track.Title.Should().Be("Imported Track");
            track.Composer.Should().Be("Imported Composer");
            track.NotesMarkdown.Should().Be("Imported notes");
            track.LastModified.Should().Be(importedModified);
        }
        finally
        {
            DeleteFileIfExists(backupPath);
            await DeleteDatabaseAsync(options);
        }
    }

    [Fact]
    public async Task Import_new_or_modified_adds_new_disc_and_tracks()
    {
        var databaseName = $"Cadenza_BackupIncrementalAdd_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var options = CreateOptions(connectionString);
        var cancellationToken = TestContext.Current.CancellationToken;
        var backupPath = Path.Combine(
            Path.GetTempPath(),
            $"Cadenza-{Guid.NewGuid():N}.cadenza.json");
        var importedModified = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc);

        try
        {
            await using (var dbContext = new CadenzaDbContext(options))
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);
                await dbContext.CatalogStates.AddAsync(
                    new CatalogState
                    {
                        Id = 1,
                        NextDiscIndex = 2
                    },
                    cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            var document = new CadenzaBackupDocument(
                5,
                DateTime.UtcNow,
                "Cadenza",
                "1.0",
                2,
                new[]
                {
                    new CadenzaBackupDisc(
                        50,
                        "New Disc",
                        string.Empty,
                        null,
                        nameof(DiscMedia.CD),
                        null,
                        null,
                        null,
                        null,
                        null,
                        nameof(DiscQuality.Unknown),
                        string.Empty,
                        importedModified,
                        new[]
                        {
                            new CadenzaBackupTrack(
                                1,
                                nameof(TrackGenre.Modern),
                                "Composer",
                                null,
                                "New Track",
                                null,
                                null,
                                null,
                                null,
                                string.Empty,
                                importedModified)
                        })
                });
            await WriteBackupAsync(backupPath, document, cancellationToken);

            var service = new CadenzaBackupService(new TestDbContextFactory(options));

            var approval = await service.PrepareIncrementalImportAsync(backupPath, Guid.NewGuid(), cancellationToken);
            var outcome = await service.ApplyIncrementalImportAsync(approval, cancellationToken);
            outcome.Status.Should().Be(CadenzaIncrementalImportStatus.Committed);
            var result = outcome.Result!;

            result.AddedDiscCount.Should().Be(1);
            result.AddedTrackCount.Should().Be(1);

            await using var verifyContext = new CadenzaDbContext(options);
            var disc = await verifyContext.Discs
                .Include(candidate => candidate.Tracks)
                .SingleAsync(cancellationToken);
            var catalogState = await verifyContext.CatalogStates.SingleAsync(cancellationToken);
            disc.DiscIndex.Should().Be(50);
            disc.Tracks.Single().TrackIndex.Should().Be(1);
            catalogState.NextDiscIndex.Should().Be(51);
        }
        finally
        {
            DeleteFileIfExists(backupPath);
            await DeleteDatabaseAsync(options);
        }
    }

    [Fact]
    public async Task Replace_from_import_file_accepts_lotus_notes_csv()
    {
        var databaseName = $"Cadenza_BackupCsvReplace_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var options = CreateOptions(connectionString);
        var cancellationToken = TestContext.Current.CancellationToken;
        var csvPath = Path.Combine(Path.GetTempPath(), $"Cadenza-{Guid.NewGuid():N}.csv");

        try
        {
            await using (var dbContext = new CadenzaDbContext(options))
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);
            }

            await File.WriteAllTextAsync(
                csvPath,
                "genre;CDkey;CDtitle;composer;opus;title;conductor;orchestra;artist;FiledAs;SoundQuality;label;CDnotes;notes"
                + Environment.NewLine
                + "\"Modern\";\"23\";\"CSV Disc\";\"\";\"\";\"CSV Track\";\"\";\"\";\"CSV Artist\";\"CSV Filed Under\";\"\";\"CSV Label\";\"CSV FLAC disc notes\";\"CSV track notes\"",
                cancellationToken);

            var service = new CadenzaBackupService(
                new TestDbContextFactory(options),
                new CsvMusicImportService());

            await service.ReplaceFromImportFileAsync(csvPath, cancellationToken);

            await using var verifyContext = new CadenzaDbContext(options);
            var disc = await verifyContext.Discs
                .Include(candidate => candidate.Tracks)
                .SingleAsync(cancellationToken);
            var track = disc.Tracks.Single();

            disc.DiscIndex.Should().Be(23);
            disc.Title.Should().Be("CSV Disc");
            disc.Label.Should().Be("CSV Label");
            disc.FiledUnder.Should().Be("CSV Filed Under");
            disc.Media.Should().Be(DiscMedia.File);
            disc.FileFormat.Should().Be(DiscFileFormat.Lossless);
            disc.NotesMarkdown.Should().Be("CSV FLAC disc notes");
            track.TrackIndex.Should().Be(1);
            track.Title.Should().Be("CSV Track");
            track.PerformedBy.Should().Be("CSV Artist");
            track.NotesMarkdown.Should().Be("CSV track notes");
        }
        finally
        {
            DeleteFileIfExists(csvPath);
            await DeleteDatabaseAsync(options);
        }
    }

    [Fact]
    public async Task Csv_import_accepts_headerless_v1_sql_export_shape()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var csvPath = Path.Combine(Path.GetTempPath(), $"Cadenza-{Guid.NewGuid():N}.csv");

        try
        {
            await File.WriteAllTextAsync(
                csvPath,
                "2;Peter I. Tchaikovsky;37a;The Seasons;NULL;NULL;Classic;;Peter I. Tchaikovsky;Michael Ponti, piano;2026-05-22 22:57:10.1042434"
                + Environment.NewLine
                + "2;Peter I. Tchaikovsky;59;Doumka 'Russian Country Scene';NULL;NULL;Classical;;Peter I. Tchaikovsky;Peter Schmalfuss, piano;2026-05-22 22:57:10.1042434",
                cancellationToken);

            var discs = await new CsvMusicImportService().ImportAsync(csvPath, cancellationToken);

            var disc = discs.Should().ContainSingle().Subject;
            disc.DiscIndex.Should().Be(2);
            disc.Title.Should().Be("The Seasons");
            disc.FiledUnder.Should().Be("Peter I. Tchaikovsky");
            disc.Tracks.Should().HaveCount(2);
            disc.Tracks.Select(track => track.Genre).Should().OnlyContain(genre => genre == TrackGenre.Classical);
            disc.Tracks.First().Conductor.Should().BeNull();
            disc.Tracks.First().Orchestra.Should().BeNull();
            disc.Tracks.First().PerformedBy.Should().Be("Michael Ponti, piano");
        }
        finally
        {
            DeleteFileIfExists(csvPath);
        }
    }

    [Fact]
    public async Task Replace_from_import_file_uses_explicit_csv_media_instead_of_notes_inference()
    {
        var databaseName = $"Cadenza_BackupCsvExplicitMedia_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var options = CreateOptions(connectionString);
        var cancellationToken = TestContext.Current.CancellationToken;
        var csvPath = Path.Combine(Path.GetTempPath(), $"Cadenza-{Guid.NewGuid():N}.csv");

        try
        {
            await using (var dbContext = new CadenzaDbContext(options))
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);
            }

            await File.WriteAllTextAsync(
                csvPath,
                "genre;CDkey;CDtitle;media;composer;opus;title;conductor;orchestra;artist;FiledAs;SoundQuality;label;CDnotes;notes"
                + Environment.NewLine
                + "\"Modern\";\"23\";\"CSV Disc\";\"CD\";\"\";\"\";\"CSV Track\";\"\";\"\";\"CSV Artist\";\"CSV Filed Under\";\"\";\"CSV Label\";\"CSV FLAC disc notes\";\"download track notes\"",
                cancellationToken);

            var service = new CadenzaBackupService(
                new TestDbContextFactory(options),
                new CsvMusicImportService());

            await service.ReplaceFromImportFileAsync(csvPath, cancellationToken);

            await using var verifyContext = new CadenzaDbContext(options);
            var disc = await verifyContext.Discs.SingleAsync(cancellationToken);

            disc.Media.Should().Be(DiscMedia.CD);
            disc.FileFormat.Should().Be(DiscFileFormat.Unknown);
        }
        finally
        {
            DeleteFileIfExists(csvPath);
            await DeleteDatabaseAsync(options);
        }
    }

    [Theory]
    [InlineData("Classic", TrackGenre.Classical)]
    [InlineData("Classical", TrackGenre.Classical)]
    [InlineData("HeavyMetal", TrackGenre.HeavyMetal)]
    [InlineData("JazzNeo", TrackGenre.JazzNeo)]
    [InlineData("MusicalPlays", TrackGenre.MusicalPlays)]
    [InlineData("NewAge", TrackGenre.NewAge)]
    [InlineData("SingerSongwriter", TrackGenre.SingerSongwriter)]
    [InlineData("ClassicCompilations", TrackGenre.ClassicCompilations)]
    public async Task Replace_from_import_file_accepts_compact_enum_style_csv_genres(
        string csvGenre,
        TrackGenre expectedGenre)
    {
        var databaseName = $"Cadenza_BackupCsvCompactGenre_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var options = CreateOptions(connectionString);
        var cancellationToken = TestContext.Current.CancellationToken;
        var csvPath = Path.Combine(Path.GetTempPath(), $"Cadenza-{Guid.NewGuid():N}.csv");

        try
        {
            await using (var dbContext = new CadenzaDbContext(options))
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);
            }

            await File.WriteAllTextAsync(
                csvPath,
                "genre;CDkey;CDtitle;composer;opus;title;conductor;orchestra;artist;FiledAs;SoundQuality;label;CDnotes;notes"
                + Environment.NewLine
                + $"\"{csvGenre}\";\"23\";\"CSV Disc\";\"Composer\";\"\";\"CSV Track\";\"\";\"\";\"\";\"\";\"\";\"CSV Label\";\"CSV disc notes\";\"CSV track notes\"",
                cancellationToken);

            var service = new CadenzaBackupService(
                new TestDbContextFactory(options),
                new CsvMusicImportService());

            await service.ReplaceFromImportFileAsync(csvPath, cancellationToken);

            await using var verifyContext = new CadenzaDbContext(options);
            var track = await verifyContext.Tracks.SingleAsync(cancellationToken);
            track.Genre.Should().Be(expectedGenre);
        }
        finally
        {
            DeleteFileIfExists(csvPath);
            await DeleteDatabaseAsync(options);
        }
    }

    [Theory]
    [InlineData("SoundsOther")]
    [InlineData("other")]
    public async Task Replace_from_import_file_accepts_sounds_other_csv_without_composer_or_performer(
        string csvGenre)
    {
        var databaseName = $"Cadenza_BackupCsvSoundsOther_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var options = CreateOptions(connectionString);
        var cancellationToken = TestContext.Current.CancellationToken;
        var csvPath = Path.Combine(Path.GetTempPath(), $"Cadenza-{Guid.NewGuid():N}.csv");

        try
        {
            await using (var dbContext = new CadenzaDbContext(options))
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);
            }

            await File.WriteAllTextAsync(
                csvPath,
                "genre;CDkey;CDtitle;composer;opus;title;conductor;orchestra;artist;FiledAs;SoundQuality;label;CDnotes;notes"
                + Environment.NewLine
                + $"\"{csvGenre}\";\"654\";\"dawn chorus\";\"\";\"\";\"dawn chorus\";\"\";\"\";\"\";\"\";\"\";\"\";\"birdsong\";\"\"",
                cancellationToken);

            var service = new CadenzaBackupService(
                new TestDbContextFactory(options),
                new CsvMusicImportService());

            await service.ReplaceFromImportFileAsync(csvPath, cancellationToken);

            await using var verifyContext = new CadenzaDbContext(options);
            var track = await verifyContext.Tracks.SingleAsync(cancellationToken);
            track.Genre.Should().Be(TrackGenre.SoundsOther);
            track.Composer.Should().BeEmpty();
            track.PerformedBy.Should().BeNull();
        }
        finally
        {
            DeleteFileIfExists(csvPath);
            await DeleteDatabaseAsync(options);
        }
    }

    [Fact]
    public async Task Replace_from_import_file_rejects_csv_rows_that_do_not_pass_save_validation()
    {
        var databaseName = $"Cadenza_BackupCsvValidation_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var options = CreateOptions(connectionString);
        var cancellationToken = TestContext.Current.CancellationToken;
        var csvPath = Path.Combine(Path.GetTempPath(), $"Cadenza-{Guid.NewGuid():N}.csv");

        try
        {
            await using (var dbContext = new CadenzaDbContext(options))
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);
            }

            await File.WriteAllTextAsync(
                csvPath,
                "genre;CDkey;CDtitle;composer;opus;title;conductor;orchestra;artist;FiledAs;SoundQuality;label;CDnotes;notes"
                + Environment.NewLine
                + "\"Modern\";\"23\";\"CSV Disc\";\"\";\"\";\"CSV Track\";\"\";\"\";\"\";\"\";\"\";\"CSV Label\";\"CSV disc notes\";\"CSV track notes\"",
                cancellationToken);

            var service = new CadenzaBackupService(
                new TestDbContextFactory(options),
                new CsvMusicImportService());

            await service.Invoking(candidate => candidate.ReplaceFromImportFileAsync(csvPath, cancellationToken))
                .Should().ThrowAsync<InvalidDataException>()
                .WithMessage("*composer or performed by*");

            await using var verifyContext = new CadenzaDbContext(options);
            var discCount = await verifyContext.Discs.CountAsync(cancellationToken);
            discCount.Should().Be(0);
        }
        finally
        {
            DeleteFileIfExists(csvPath);
            await DeleteDatabaseAsync(options);
        }
    }

    [Theory]
    [InlineData("0", "CSV Disc", "CSV Track", "*non-positive CDkey*")]
    [InlineData("23", "", "", "*without a disc title*")]
    public async Task Replace_from_import_file_rejects_invalid_csv_catalog_rows_without_clearing_existing_data(
        string cdKey,
        string cdTitle,
        string trackTitle,
        string expectedMessage)
    {
        var databaseName = $"Cadenza_BackupCsvInvalidCatalogRow_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var options = CreateOptions(connectionString);
        var cancellationToken = TestContext.Current.CancellationToken;
        var csvPath = Path.Combine(Path.GetTempPath(), $"Cadenza-{Guid.NewGuid():N}.csv");

        try
        {
            await using (var dbContext = new CadenzaDbContext(options))
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);
                var existingDisc = new Disc
                {
                    DiscIndex = 11,
                    Title = "Existing Disc",
                    Label = string.Empty,
                    Quality = DiscQuality.Unknown,
                    NotesMarkdown = string.Empty
                };
                existingDisc.Tracks.Add(new Track
                {
                    TrackIndex = 1,
                    Genre = TrackGenre.Modern,
                    Composer = "Existing Composer",
                    Title = "Existing Track",
                    NotesMarkdown = string.Empty
                });
                await dbContext.Discs.AddAsync(existingDisc, cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            await File.WriteAllTextAsync(
                csvPath,
                "genre;CDkey;CDtitle;composer;opus;title;conductor;orchestra;artist;FiledAs;SoundQuality;label;CDnotes;notes"
                + Environment.NewLine
                + $"\"Modern\";\"{cdKey}\";\"{cdTitle}\";\"Composer\";\"\";\"{trackTitle}\";\"\";\"\";\"\";\"\";\"\";\"CSV Label\";\"CSV disc notes\";\"CSV track notes\"",
                cancellationToken);

            var service = new CadenzaBackupService(
                new TestDbContextFactory(options),
                new CsvMusicImportService());

            await service.Invoking(candidate => candidate.ReplaceFromImportFileAsync(csvPath, cancellationToken))
                .Should().ThrowAsync<InvalidDataException>()
                .WithMessage(expectedMessage);

            await using var verifyContext = new CadenzaDbContext(options);
            var verifyDisc = await verifyContext.Discs
                .Include(disc => disc.Tracks)
                .SingleAsync(cancellationToken);
            verifyDisc.DiscIndex.Should().Be(11);
            verifyDisc.Title.Should().Be("Existing Disc");
            verifyDisc.Tracks.Single().Title.Should().Be("Existing Track");
        }
        finally
        {
            DeleteFileIfExists(csvPath);
            await DeleteDatabaseAsync(options);
        }
    }

    [Fact]
    public async Task Replace_from_import_file_rejects_csv_rows_with_unsupported_genre()
    {
        var databaseName = $"Cadenza_BackupCsvUnsupportedGenre_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var options = CreateOptions(connectionString);
        var cancellationToken = TestContext.Current.CancellationToken;
        var csvPath = Path.Combine(Path.GetTempPath(), $"Cadenza-{Guid.NewGuid():N}.csv");

        try
        {
            await using (var dbContext = new CadenzaDbContext(options))
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);
            }

            await File.WriteAllTextAsync(
                csvPath,
                "genre;CDkey;CDtitle;composer;opus;title;conductor;orchestra;artist;FiledAs;SoundQuality;label;CDnotes;notes"
                + Environment.NewLine
                + "\"Mystery\";\"23\";\"CSV Disc\";\"Composer\";\"\";\"CSV Track\";\"\";\"\";\"\";\"\";\"\";\"CSV Label\";\"CSV disc notes\";\"CSV track notes\"",
                cancellationToken);

            var service = new CadenzaBackupService(
                new TestDbContextFactory(options),
                new CsvMusicImportService());

            await service.Invoking(candidate => candidate.ReplaceFromImportFileAsync(csvPath, cancellationToken))
                .Should().ThrowAsync<InvalidDataException>()
                .WithMessage("*unsupported genre*");

            await using var verifyContext = new CadenzaDbContext(options);
            var discCount = await verifyContext.Discs.CountAsync(cancellationToken);
            discCount.Should().Be(0);
        }
        finally
        {
            DeleteFileIfExists(csvPath);
            await DeleteDatabaseAsync(options);
        }
    }

    [Fact]
    public async Task Replace_from_backup_rejects_rows_that_do_not_pass_save_validation()
    {
        var databaseName = $"Cadenza_BackupImportSaveValidation_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var options = CreateOptions(connectionString);
        var cancellationToken = TestContext.Current.CancellationToken;
        var backupPath = Path.Combine(
            Path.GetTempPath(),
            $"Cadenza-{Guid.NewGuid():N}.cadenza.json");

        try
        {
            await using (var dbContext = new CadenzaDbContext(options))
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);
                var seededDisc = new Disc
                {
                    DiscIndex = 11,
                    Title = "Existing Disc",
                    Label = string.Empty,
                    Quality = DiscQuality.Unknown,
                    NotesMarkdown = string.Empty
                };
                seededDisc.Tracks.Add(new Track
                {
                    TrackIndex = 1,
                    Genre = TrackGenre.Modern,
                    Composer = "Existing Composer",
                    Title = "Existing Track",
                    NotesMarkdown = string.Empty
                });
                await dbContext.Discs.AddAsync(seededDisc, cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            var invalidDocument = new CadenzaBackupDocument(
                5,
                DateTime.UtcNow,
                "Cadenza",
                "1.0",
                2,
                new[]
                {
                    new CadenzaBackupDisc(
                        1,
                        "Invalid Disc",
                        string.Empty,
                        null,
                        nameof(DiscMedia.CD),
                        null,
                        null,
                        null,
                        null,
                        null,
                        nameof(DiscQuality.Unknown),
                        string.Empty,
                        DateTime.UtcNow,
                        new[]
                        {
                            new CadenzaBackupTrack(
                                1,
                                nameof(TrackGenre.Modern),
                                string.Empty,
                                null,
                                "Invalid Track",
                                null,
                                null,
                                null,
                                null,
                                string.Empty,
                                DateTime.UtcNow)
                        })
                });
            await WriteBackupAsync(backupPath, invalidDocument, cancellationToken);

            var service = new CadenzaBackupService(new TestDbContextFactory(options));

            await service.Invoking(candidate => candidate.ReplaceFromBackupAsync(backupPath, cancellationToken))
                .Should().ThrowAsync<InvalidDataException>()
                .WithMessage("*composer or performed by*");

            await using var verifyContext = new CadenzaDbContext(options);
            var existingDisc = await verifyContext.Discs
                .Include(disc => disc.Tracks)
                .SingleAsync(cancellationToken);
            existingDisc.DiscIndex.Should().Be(11);
            existingDisc.Title.Should().Be("Existing Disc");
            existingDisc.Tracks.Single().Title.Should().Be("Existing Track");
        }
        finally
        {
            DeleteFileIfExists(backupPath);
            await DeleteDatabaseAsync(options);
        }
    }

    [Fact]
    public async Task Import_new_or_modified_rejects_importable_rows_that_do_not_pass_save_validation()
    {
        var databaseName = $"Cadenza_BackupIncrementalValidation_{Guid.NewGuid():N}";
        var connectionString =
            $@"Server=(localdb)\MSSQLLocalDB;Database={databaseName};Trusted_Connection=True;TrustServerCertificate=True;Encrypt=False";
        var options = CreateOptions(connectionString);
        var cancellationToken = TestContext.Current.CancellationToken;
        var backupPath = Path.Combine(
            Path.GetTempPath(),
            $"Cadenza-{Guid.NewGuid():N}.cadenza.json");
        var existingModified = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var importedModified = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc);

        try
        {
            await using (var dbContext = new CadenzaDbContext(options)
            {
                PreserveSuppliedLastModified = true
            })
            {
                await dbContext.Database.EnsureCreatedAsync(cancellationToken);
                var existingDisc = new Disc
                {
                    DiscIndex = 4,
                    Title = "Existing Disc",
                    Label = string.Empty,
                    Quality = DiscQuality.Unknown,
                    NotesMarkdown = string.Empty,
                    LastModified = existingModified
                };
                existingDisc.Tracks.Add(new Track
                {
                    TrackIndex = 1,
                    Genre = TrackGenre.Modern,
                    Composer = "Existing Composer",
                    Title = "Existing Track",
                    NotesMarkdown = string.Empty,
                    LastModified = existingModified
                });
                await dbContext.Discs.AddAsync(existingDisc, cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            var invalidDocument = new CadenzaBackupDocument(
                5,
                DateTime.UtcNow,
                "Cadenza",
                "1.0",
                5,
                new[]
                {
                    new CadenzaBackupDisc(
                        4,
                        "Existing Disc",
                        string.Empty,
                        null,
                        nameof(DiscMedia.CD),
                        null,
                        null,
                        null,
                        null,
                        null,
                        nameof(DiscQuality.Unknown),
                        string.Empty,
                        null,
                        new[]
                        {
                            new CadenzaBackupTrack(
                                1,
                                nameof(TrackGenre.Modern),
                                string.Empty,
                                null,
                                "Invalid Imported Track",
                                null,
                                null,
                                null,
                                null,
                                string.Empty,
                                importedModified)
                        })
                });
            await WriteBackupAsync(backupPath, invalidDocument, cancellationToken);

            var service = new CadenzaBackupService(new TestDbContextFactory(options));

            var preview = await service.PrepareIncrementalImportAsync(backupPath, Guid.NewGuid(), cancellationToken);
            var match = preview.Changes.Single(change => change.LegacyMatch is not null).LegacyMatch!;
            await service.Invoking(candidate => candidate.ReviewLegacyImportMatchesAsync(
                    preview, [match], Guid.NewGuid(), cancellationToken))
                .Should().ThrowAsync<InvalidDataException>()
                .WithMessage("*composer or performed by*");

            await using var verifyContext = new CadenzaDbContext(options);
            var track = await verifyContext.Tracks.SingleAsync(cancellationToken);
            track.Title.Should().Be("Existing Track");
            track.Composer.Should().Be("Existing Composer");
            track.LastModified.Should().Be(existingModified);
        }
        finally
        {
            DeleteFileIfExists(backupPath);
            await DeleteDatabaseAsync(options);
        }
    }

    private static CadenzaBackupDisc CreateMinimalBackupDisc(int discIndex, string title)
    {
        return new CadenzaBackupDisc(
            discIndex,
            title,
            string.Empty,
            null,
            nameof(DiscMedia.CD),
            null,
            null,
            null,
            null,
            null,
            nameof(DiscQuality.Unknown),
            string.Empty,
            DateTime.UtcNow,
            new[]
            {
                new CadenzaBackupTrack(
                    1,
                    nameof(TrackGenre.Modern),
                    "Composer",
                    null,
                    "Track",
                    null,
                    null,
                    null,
                    null,
                    string.Empty,
                    DateTime.UtcNow)
            });
    }

    private static CadenzaBackupDisc CreateGenreBackupDisc(int discIndex, string genre)
    {
        return new CadenzaBackupDisc(
            discIndex,
            $"Imported Disc {discIndex}",
            string.Empty,
            null,
            nameof(DiscMedia.CD),
            null,
            null,
            null,
            null,
            null,
            nameof(DiscQuality.Unknown),
            string.Empty,
            DateTime.UtcNow,
            new[]
            {
                new CadenzaBackupTrack(
                    1,
                    genre,
                    "Composer",
                    null,
                    "Track",
                    null,
                    null,
                    null,
                    null,
                    string.Empty,
                    DateTime.UtcNow)
            });
    }

    private static DbContextOptions<CadenzaDbContext> CreateOptions(
        string connectionString,
        IInterceptor? interceptor = null)
    {
        var builder = new DbContextOptionsBuilder<CadenzaDbContext>()
            .UseSqlServer(connectionString);

        if (interceptor is not null)
        {
            builder.AddInterceptors(interceptor);
        }

        return builder.Options;
    }

    private static async Task WriteBackupAsync(
        string backupPath,
        CadenzaBackupDocument document,
        CancellationToken cancellationToken)
    {
        await using var stream = File.Create(backupPath);
        await JsonSerializer.SerializeAsync(
            stream,
            document,
            new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                WriteIndented = true
            },
            cancellationToken);
    }

    private static void DeleteFileIfExists(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private static async Task DeleteDatabaseAsync(DbContextOptions<CadenzaDbContext> options)
    {
        await using var cleanupContext = new CadenzaDbContext(options);
        await cleanupContext.Database.EnsureDeletedAsync(CancellationToken.None);
    }

    private sealed class TestDbContextFactory : IDbContextFactory<CadenzaDbContext>
    {
        private readonly DbContextOptions<CadenzaDbContext> options;

        public TestDbContextFactory(DbContextOptions<CadenzaDbContext> options)
        {
            this.options = options;
        }

        public CadenzaDbContext CreateDbContext()
        {
            return new CadenzaDbContext(options);
        }
    }

    private sealed class ExportTransactionInterceptor : DbCommandInterceptor
    {
        public List<IsolationLevel?> ReaderIsolationLevels { get; } = [];

        public void Reset()
        {
            ReaderIsolationLevels.Clear();
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            ReaderIsolationLevels.Add(command.Transaction?.IsolationLevel);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
