using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Models;
using MusicLibrary.Domain.Entities;
using MusicLibrary.Infrastructure.Persistence;

namespace MusicLibrary.Infrastructure.Backup;

public sealed class MusicLibraryBackupService : IMusicLibraryBackupService
{
    public const int CurrentFormatVersion = 6;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    private readonly IDbContextFactory<MusicLibraryDbContext> dbContextFactory;
    private readonly IMusicImportService? musicImportService;
    private readonly IAudioLocationSnapshot? audioLocationSnapshot;

    public MusicLibraryBackupService(
        IDbContextFactory<MusicLibraryDbContext> dbContextFactory,
        IMusicImportService? musicImportService = null,
        IAudioLocationSnapshot? audioLocationSnapshot = null)
    {
        this.dbContextFactory = dbContextFactory;
        this.musicImportService = musicImportService;
        this.audioLocationSnapshot = audioLocationSnapshot;
    }

    public async Task ExportAsync(string filePath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("A backup file path is required.", nameof(filePath));
        }

        var document = await BuildDocumentAsync(cancellationToken);
        await WriteDocumentAsync(filePath, document, cancellationToken);
    }

    private static async Task WriteDocumentAsync(
        string filePath,
        MusicLibraryBackupDocument document,
        CancellationToken cancellationToken)
    {
        var fullPath = Path.GetFullPath(filePath);
        var directory = Path.GetDirectoryName(fullPath);

        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporaryPath = Path.Combine(
            directory ?? Directory.GetCurrentDirectory(),
            $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");

        try
        {
            await using (var stream = new FileStream(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 81920,
                useAsync: true))
            {
                await JsonSerializer.SerializeAsync(stream, document, JsonOptions, cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }

            File.Move(temporaryPath, fullPath, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }

    public async Task ReplaceFromBackupAsync(string filePath, CancellationToken cancellationToken = default)
    {
        var document = await ReadAndValidateDocumentAsync(filePath, validateReplacementRows: true, cancellationToken);
        var discs = MusicLibraryBackupMapper.ToImportedDiscs(document);
        var nextDiscIndex = Math.Max(
            document.NextDiscIndex,
            DiscIndexAllocator.GetNextDiscIndexAfter(discs));

        await ReplaceWithDiscsAsync(
            discs,
            nextDiscIndex,
            preserveSuppliedLastModified: true,
            document,
            cancellationToken);
        await RefreshSnapshotAsync(cancellationToken);
    }

    public async Task ReplaceFromImportFileAsync(string filePath, CancellationToken cancellationToken = default)
    {
        var extension = Path.GetExtension(filePath);

        if (string.Equals(extension, ".csv", StringComparison.OrdinalIgnoreCase))
        {
            if (musicImportService is null)
            {
                throw new InvalidOperationException("CSV import is not available.");
            }

            var discs = await musicImportService.ImportAsync(filePath, cancellationToken);
            MusicLibraryBackupValidator.ValidateImportedDiscs(discs);
            await ReplaceWithDiscsAsync(
                discs,
                DiscIndexAllocator.GetNextDiscIndexAfter(discs),
                preserveSuppliedLastModified: false,
                backupDocument: null,
                cancellationToken);
            await RefreshSnapshotAsync(cancellationToken);
            return;
        }

        await ReplaceFromBackupAsync(filePath, cancellationToken);
    }

    public async Task<MusicLibraryBackupImportResult> ImportNewOrModifiedFromBackupAsync(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        var document = await ReadAndValidateDocumentAsync(filePath, validateReplacementRows: false, cancellationToken);
        MusicLibraryBackupImportResult? plannedResult = null;

        var result = await DbContextRetryExecutor.ExecuteAsync(
            dbContextFactory,
            async dbContext =>
            {
                dbContext.PreserveSuppliedLastModified = true;
                var plan = await IncrementalMusicLibraryImportPlanner.BuildPlanAsync(
                    dbContext,
                    document,
                    cancellationToken);
                MusicLibraryBackupValidator.ValidateIncrementalImportPlan(plan);
                plannedResult ??= plan.ToResult();

                await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
                IncrementalMusicLibraryImportApplier.Apply(dbContext, plan);

                if (plan.AddedDiscs.Count > 0 || plan.UpdatedDiscs.Count > 0)
                {
                    await DiscIndexAllocator.EnsureNextDiscIndexAtLeastAsync(
                        dbContext,
                        plan.NextDiscIndexAfterImportedDiscs(),
                        cancellationToken);
                }

                await dbContext.SaveChangesAsync(cancellationToken);
                var selectedTrackKeys = plan.AddedTracks
                    .Select(track => (track.SourceDisc.DiscIndex, track.SourceTrack.TrackIndex))
                    .Concat(plan.UpdatedTracks.Select(track =>
                        (track.SourceDisc.DiscIndex, track.SourceTrack.TrackIndex)))
                    .ToArray();
                await BackupAudioLocationImporter.ApplyIncrementalAsync(
                    dbContext,
                    document,
                    selectedTrackKeys,
                    cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return plannedResult;
            },
            cancellationToken);
        await RefreshSnapshotAsync(cancellationToken);
        return result;
    }

    public async Task<MusicLibraryBackupImportResult> PreviewNewOrModifiedFromBackupAsync(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        var document = await ReadAndValidateDocumentAsync(filePath, validateReplacementRows: false, cancellationToken);

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var plan = await IncrementalMusicLibraryImportPlanner.BuildPlanAsync(
            dbContext,
            document,
            cancellationToken);
        MusicLibraryBackupValidator.ValidateIncrementalImportPlan(plan);
        return plan.ToResult();
    }

    private async Task ReplaceWithDiscsAsync(
        IReadOnlyCollection<Disc> discs,
        int nextDiscIndex,
        bool preserveSuppliedLastModified,
        MusicLibraryBackupDocument? backupDocument,
        CancellationToken cancellationToken)
    {
        var snapshots = discs.Select(CatalogEntityCloner.CloneDisc).ToArray();

        await DbContextRetryExecutor.ExecuteAsync(
            dbContextFactory,
            async dbContext =>
            {
                dbContext.PreserveSuppliedLastModified = preserveSuppliedLastModified;
                var attemptDiscs = snapshots.Select(CatalogEntityCloner.CloneDisc).ToArray();
                await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

                await BackupAudioLocationImporter.PrepareForReplacementAsync(
                    dbContext,
                    cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);

                dbContext.Tracks.RemoveRange(dbContext.Tracks);
                dbContext.Discs.RemoveRange(dbContext.Discs);
                await dbContext.SaveChangesAsync(cancellationToken);

                if (attemptDiscs.Length > 0)
                {
                    await dbContext.Discs.AddRangeAsync(attemptDiscs, cancellationToken);
                }

                await DiscIndexAllocator.ResetNextDiscIndexAsync(
                    dbContext,
                    nextDiscIndex,
                    cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);
                await BackupAudioLocationImporter.ApplyReplacementAsync(
                    dbContext,
                    backupDocument,
                    cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            },
            cancellationToken);
    }

    private async Task<MusicLibraryBackupDocument> BuildDocumentAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        var discs = await dbContext.Discs
            .AsNoTracking()
            .OrderBy(disc => disc.DiscIndex)
            .ThenBy(disc => disc.Id)
            .ToArrayAsync(cancellationToken);

        var discIds = discs.Select(disc => disc.Id).ToArray();
        var tracksByDiscId = (await dbContext.Tracks
                .AsNoTracking()
                .Where(track => discIds.Contains(track.DiscId))
                .OrderBy(track => track.DiscId)
                .ThenBy(track => track.TrackIndex)
                .ThenBy(track => track.Id)
                .ToArrayAsync(cancellationToken))
            .GroupBy(track => track.DiscId)
            .ToDictionary(group => group.Key, group => group.ToArray());

        var nextDiscIndex = await GetNextDiscIndexAsync(dbContext, discs, cancellationToken);
        var roots = await dbContext.AudioStorageRoots
            .AsNoTracking()
            .OrderBy(root => root.PreferencePriority)
            .ThenBy(root => root.Id)
            .ToArrayAsync(cancellationToken);
        var discLocations = await dbContext.DiscFileLocations
            .AsNoTracking()
            .Include(location => location.AudioStorageRoot)
            .Include(location => location.Disc)
            .OrderBy(location => location.Id)
            .ToArrayAsync(cancellationToken);
        var trackLocations = await dbContext.TrackFileLocations
            .AsNoTracking()
            .Include(location => location.Track)
            .ThenInclude(track => track!.Disc)
            .Include(location => location.DiscFileLocation)
            .ThenInclude(location => location.AudioStorageRoot)
            .OrderBy(location => location.Id)
            .ToArrayAsync(cancellationToken);

        return new MusicLibraryBackupDocument(
            CurrentFormatVersion,
            DateTime.UtcNow,
            "Music Library",
            GetApplicationVersion(),
            nextDiscIndex,
            discs.Select(disc => MusicLibraryBackupMapper.ToBackupDisc(disc, tracksByDiscId)).ToArray(),
            roots.Select(root => new MusicLibraryBackupStorageRoot(
                    root.Key,
                    root.DisplayName,
                    root.RootPath,
                    root.Role.ToString(),
                    root.PreferencePriority,
                    root.IsEnabled))
                .ToArray(),
            discLocations.Select(location => new MusicLibraryBackupDiscLocation(
                    location.Disc?.DiscIndex,
                    location.ObservedDiscIndex,
                    location.AudioStorageRoot.Key,
                    location.RelativeFolderPath,
                    location.SegmentSuffix,
                    location.NamingFormat.ToString(),
                    location.Status.ToString(),
                    location.LastSeenUtc,
                    location.LastVerifiedUtc))
                .ToArray(),
            trackLocations.Select(location => new MusicLibraryBackupTrackLocation(
                    location.Track?.Disc.DiscIndex,
                    location.Track?.TrackIndex,
                    location.ObservedTrackIndex,
                    location.DiscFileLocation.AudioStorageRoot.Key,
                    location.DiscFileLocation.RelativeFolderPath,
                    location.RelativeFilePath,
                    location.IsPreferred,
                    location.Status.ToString(),
                    location.LastSeenUtc,
                    location.LastVerifiedUtc))
                .ToArray());
    }

    private static async Task<int> GetNextDiscIndexAsync(
        MusicLibraryDbContext dbContext,
        IReadOnlyCollection<Disc> discs,
        CancellationToken cancellationToken)
    {
        var catalogState = await dbContext.CatalogStates
            .AsNoTracking()
            .SingleOrDefaultAsync(state => state.Id == 1, cancellationToken);

        return catalogState?.NextDiscIndex ?? DiscIndexAllocator.GetNextDiscIndexAfter(discs);
    }

    private static string? GetApplicationVersion()
    {
        return Assembly.GetEntryAssembly()?
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;
    }

    private static async Task<MusicLibraryBackupDocument> ReadAndValidateDocumentAsync(
        string filePath,
        bool validateReplacementRows,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("A backup file path is required.", nameof(filePath));
        }

        await using var stream = File.OpenRead(filePath);
        var document = await JsonSerializer.DeserializeAsync<MusicLibraryBackupDocument>(
            stream,
            JsonOptions,
            cancellationToken);

        if (document is null)
        {
            throw new InvalidDataException("The backup file is empty or invalid.");
        }

        MusicLibraryBackupValidator.ValidateDocument(
            document,
            CurrentFormatVersion,
            validateReplacementRows);
        return document;
    }

    private Task RefreshSnapshotAsync(CancellationToken cancellationToken) =>
        audioLocationSnapshot?.RefreshAsync(cancellationToken) ?? Task.CompletedTask;
}
