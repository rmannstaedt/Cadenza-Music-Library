using Microsoft.EntityFrameworkCore;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Application.Models;
using MusicLibrary.Infrastructure.Filesystem;
using MusicLibrary.Infrastructure.Persistence;

namespace MusicLibrary.Infrastructure.Backup;

internal static class BackupAudioLocationImporter
{
    public static async Task PrepareForReplacementAsync(
        MusicLibraryDbContext dbContext,
        CancellationToken cancellationToken)
    {
        var discLocations = await dbContext.DiscFolderLocations.ToArrayAsync(cancellationToken);
        var audioFileLocations = await dbContext.AudioFileLocations.ToArrayAsync(cancellationToken);

        foreach (var location in discLocations)
        {
            location.DiscId = null;
            location.Status = AudioLocationStatus.Stale;
        }

        foreach (var location in audioFileLocations)
        {
            location.Status = AudioLocationStatus.Stale;
        }
    }

    public static async Task ApplyReplacementAsync(
        MusicLibraryDbContext dbContext,
        MusicLibraryBackupDocument? document,
        CancellationToken cancellationToken)
    {
        await ReassociateExistingStaleObservationsAsync(dbContext, cancellationToken);

        if (document is { FormatVersion: >= 6 })
        {
            await ApplyPayloadAsync(dbContext, document, affectedDiscIndexes: null, cancellationToken);
        }
    }

    public static async Task ApplyIncrementalAsync(
        MusicLibraryDbContext dbContext,
        MusicLibraryBackupDocument document,
        IReadOnlyCollection<(int DiscIndex, int TrackIndex)> selectedTrackKeys,
        CancellationToken cancellationToken)
    {
        if (selectedTrackKeys.Count == 0)
        {
            return;
        }

        var affectedDiscIndexes = selectedTrackKeys
            .Select(key => key.DiscIndex)
            .ToHashSet();
        var affectedDiscIds = await dbContext.Discs
            .Where(disc => affectedDiscIndexes.Contains(disc.DiscIndex))
            .Select(disc => disc.Id)
            .ToArrayAsync(cancellationToken);
        var existingLocations = await dbContext.DiscFolderLocations
            .Include(location => location.AudioFiles)
            .Where(location =>
                affectedDiscIndexes.Contains(location.ObservedDiscIndex)
                || (location.DiscId.HasValue && affectedDiscIds.Contains(location.DiscId.Value)))
            .ToArrayAsync(cancellationToken);

        foreach (var discLocation in existingLocations)
        {
            discLocation.Status = AudioLocationStatus.Stale;
            foreach (var audioFile in discLocation.AudioFiles)
            {
                audioFile.Status = AudioLocationStatus.Stale;
            }
        }

        if (document.FormatVersion >= 6)
        {
            await ApplyPayloadAsync(dbContext, document, affectedDiscIndexes, cancellationToken);
        }
    }

    private static async Task ApplyPayloadAsync(
        MusicLibraryDbContext dbContext,
        MusicLibraryBackupDocument document,
        IReadOnlySet<int>? affectedDiscIndexes,
        CancellationToken cancellationToken)
    {
        var roots = await UpsertRootsAsync(dbContext, document.AudioStorageRoots!, cancellationToken);
        var catalogDiscs = await dbContext.Discs
            .ToDictionaryAsync(disc => disc.DiscIndex, cancellationToken);
        var sourceDiscLocations = affectedDiscIndexes is null
            ? document.DiscFileLocations!
            : document.DiscFileLocations!
                .Where(location =>
                    location.CatalogDiscIndex.HasValue
                    && affectedDiscIndexes.Contains(location.CatalogDiscIndex.Value))
                .ToArray();
        var requiredDiscLocationKeys = sourceDiscLocations
            .Select(location => LocationKey(location.RootKey, location.RelativeFolderPath))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var sourceAudioFileLocations = document.AudioFileLocations!
            .Where(location => requiredDiscLocationKeys.Contains(
                LocationKey(location.RootKey, location.DiscRelativeFolderPath)))
            .ToArray();
        var discLocations = await UpsertDiscLocationsAsync(
            dbContext,
            roots,
            catalogDiscs,
            sourceDiscLocations,
            cancellationToken);

        await UpsertAudioFileLocationsAsync(
            dbContext,
            discLocations,
            sourceAudioFileLocations,
            cancellationToken);
    }

    private static async Task<Dictionary<string, AudioStorageRootEntity>> UpsertRootsAsync(
        MusicLibraryDbContext dbContext,
        IReadOnlyCollection<MusicLibraryBackupStorageRoot> sourceRoots,
        CancellationToken cancellationToken)
    {
        var roots = await dbContext.AudioStorageRoots.ToArrayAsync(cancellationToken);
        var rootsByKey = roots.ToDictionary(root => root.Key, StringComparer.OrdinalIgnoreCase);

        foreach (var source in sourceRoots)
        {
            if (!rootsByKey.TryGetValue(source.Key, out var root))
            {
                root = new AudioStorageRootEntity { Key = source.Key };
                dbContext.AudioStorageRoots.Add(root);
                rootsByKey.Add(source.Key, root);
            }

            root.DisplayName = source.DisplayName;
            root.RootPath = source.RootPath;
            root.Role = Enum.Parse<AudioStorageRootRole>(source.Role, ignoreCase: true);
            root.PreferencePriority = source.PreferencePriority;
            root.IsEnabled = source.IsEnabled;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return rootsByKey;
    }

    private static async Task<Dictionary<string, DiscFolderLocationEntity>> UpsertDiscLocationsAsync(
        MusicLibraryDbContext dbContext,
        IReadOnlyDictionary<string, AudioStorageRootEntity> roots,
        IReadOnlyDictionary<int, Domain.Entities.Disc> catalogDiscs,
        IReadOnlyCollection<MusicLibraryBackupDiscLocation> sourceLocations,
        CancellationToken cancellationToken)
    {
        var existing = await dbContext.DiscFolderLocations
            .Include(location => location.AudioStorageRoot)
            .ToArrayAsync(cancellationToken);
        var existingByKey = existing.ToDictionary(
            location => LocationKey(location.AudioStorageRoot.Key, location.RelativeFolderPath),
            StringComparer.OrdinalIgnoreCase);

        foreach (var source in sourceLocations)
        {
            var key = LocationKey(source.RootKey, source.RelativeFolderPath);
            if (!existingByKey.TryGetValue(key, out var location))
            {
                location = new DiscFolderLocationEntity
                {
                    AudioStorageRoot = roots[source.RootKey],
                    RelativeFolderPath = source.RelativeFolderPath,
                    RelativeFolderPathKey = AudioPathKey.Create(source.RelativeFolderPath)
                };
                dbContext.DiscFolderLocations.Add(location);
                existingByKey.Add(key, location);
            }

            Domain.Entities.Disc? catalogDisc = null;
            if (source.CatalogDiscIndex.HasValue)
            {
                catalogDiscs.TryGetValue(source.CatalogDiscIndex.Value, out catalogDisc);
            }

            location.DiscId = catalogDisc?.Id;
            location.ObservedDiscIndex = source.ObservedDiscIndex;
            location.SegmentSuffix = source.SegmentSuffix;
            location.NamingFormat = Enum.Parse<AudioFolderNamingFormat>(source.NamingFormat, true);
            location.Status = catalogDisc is null || IsStale(source.Status)
                ? AudioLocationStatus.Stale
                : AudioLocationStatus.Unverified;
            location.LastSeenUtc = source.LastSeenUtc;
            location.LastVerifiedUtc = source.LastVerifiedUtc;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return existingByKey;
    }

    private static async Task UpsertAudioFileLocationsAsync(
        MusicLibraryDbContext dbContext,
        IReadOnlyDictionary<string, DiscFolderLocationEntity> discLocations,
        IReadOnlyCollection<MusicLibraryBackupAudioFileLocation> sourceLocations,
        CancellationToken cancellationToken)
    {
        var existing = await dbContext.AudioFileLocations
            .Include(location => location.DiscFolderLocation)
            .ThenInclude(location => location.AudioStorageRoot)
            .ToArrayAsync(cancellationToken);
        var existingByKey = existing.ToDictionary(
            location => AudioFileLocationKey(
                location.DiscFolderLocation.AudioStorageRoot.Key,
                location.DiscFolderLocation.RelativeFolderPath,
                location.RelativeFilePath),
            StringComparer.OrdinalIgnoreCase);

        foreach (var source in sourceLocations)
        {
            var key = AudioFileLocationKey(
                source.RootKey,
                source.DiscRelativeFolderPath,
                source.RelativeFilePath);
            if (!existingByKey.TryGetValue(key, out var location))
            {
                location = new AudioFileLocationEntity
                {
                    DiscFolderLocation = discLocations[
                        LocationKey(source.RootKey, source.DiscRelativeFolderPath)],
                    RelativeFilePath = source.RelativeFilePath,
                    RelativeFilePathKey = AudioPathKey.Create(source.RelativeFilePath)
                };
                dbContext.AudioFileLocations.Add(location);
                existingByKey.Add(key, location);
            }

            location.PhysicalTrackIndex = source.PhysicalTrackIndex;
            location.Status = location.DiscFolderLocation.DiscId is null || IsStale(source.Status)
                ? AudioLocationStatus.Stale
                : AudioLocationStatus.Unverified;
            location.LastSeenUtc = source.LastSeenUtc;
            location.LastVerifiedUtc = source.LastVerifiedUtc;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static async Task ReassociateExistingStaleObservationsAsync(
        MusicLibraryDbContext dbContext,
        CancellationToken cancellationToken)
    {
        var discs = await dbContext.Discs
            .ToDictionaryAsync(disc => disc.DiscIndex, cancellationToken);
        var discLocations = await dbContext.DiscFolderLocations.ToArrayAsync(cancellationToken);

        foreach (var discLocation in discLocations)
        {
            if (discs.TryGetValue(discLocation.ObservedDiscIndex, out var disc))
            {
                discLocation.DiscId = disc.Id;
            }
        }
    }

    private static bool IsStale(string status) =>
        Enum.Parse<AudioLocationStatus>(status, ignoreCase: true)
            is AudioLocationStatus.Stale or AudioLocationStatus.Missing;

    private static string LocationKey(string rootKey, string relativeFolderPath) =>
        $"{rootKey}\0{relativeFolderPath}";

    private static string AudioFileLocationKey(
        string rootKey,
        string relativeFolderPath,
        string relativeFilePath) =>
        $"{rootKey}\0{relativeFolderPath}\0{relativeFilePath}";
}
