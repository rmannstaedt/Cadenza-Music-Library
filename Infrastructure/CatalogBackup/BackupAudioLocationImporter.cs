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
        var discLocations = await dbContext.DiscFileLocations.ToArrayAsync(cancellationToken);
        var trackLocations = await dbContext.TrackFileLocations.ToArrayAsync(cancellationToken);

        foreach (var location in discLocations)
        {
            location.DiscId = null;
            location.Status = AudioLocationStatus.Stale;
        }

        foreach (var location in trackLocations)
        {
            location.TrackId = null;
            location.Status = AudioLocationStatus.Stale;
            location.IsPreferred = false;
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
            await ApplyPayloadAsync(
                dbContext,
                document,
                selectedTrackKeys: null,
                cancellationToken);
        }

        await AudioFileLocationRepository.RecalculateTrackConflictsAndPreferencesAsync(
            dbContext,
            cancellationToken);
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

        var selectedKeySet = selectedTrackKeys.ToHashSet();
        var catalogTracks = await dbContext.Tracks
            .Include(track => track.Disc)
            .Where(track => selectedKeySet.Select(key => key.DiscIndex).Contains(track.Disc.DiscIndex))
            .ToArrayAsync(cancellationToken);
        var selectedTracks = catalogTracks
            .Where(track => selectedKeySet.Contains((track.Disc.DiscIndex, track.TrackIndex)))
            .ToArray();
        var selectedTrackIds = selectedTracks.Select(track => track.Id).ToArray();
        var existingLocations = await dbContext.TrackFileLocations
            .Where(location => location.TrackId != null && selectedTrackIds.Contains(location.TrackId.Value))
            .ToArrayAsync(cancellationToken);

        foreach (var location in existingLocations)
        {
            location.Status = AudioLocationStatus.Stale;
            location.IsPreferred = false;
        }

        // Clear the unique preferred constraint before importing the replacement
        // filepath set, while keeping both changes in the surrounding transaction.
        await dbContext.SaveChangesAsync(cancellationToken);

        if (document.FormatVersion >= 6)
        {
            await ApplyPayloadAsync(dbContext, document, selectedKeySet, cancellationToken);
        }

        await AudioFileLocationRepository.RecalculateTrackConflictsAndPreferencesAsync(
            dbContext,
            cancellationToken);
    }

    private static async Task ApplyPayloadAsync(
        MusicLibraryDbContext dbContext,
        MusicLibraryBackupDocument document,
        IReadOnlySet<(int DiscIndex, int TrackIndex)>? selectedTrackKeys,
        CancellationToken cancellationToken)
    {
        var roots = await UpsertRootsAsync(dbContext, document.AudioStorageRoots!, cancellationToken);
        var catalogDiscs = await dbContext.Discs
            .Include(disc => disc.Tracks)
            .ToDictionaryAsync(disc => disc.DiscIndex, cancellationToken);
        var sourceTrackLocations = selectedTrackKeys is null
            ? document.TrackFileLocations!
            : document.TrackFileLocations!
                .Where(location =>
                    location.CatalogDiscIndex.HasValue
                    && location.CatalogTrackIndex.HasValue
                    && selectedTrackKeys.Contains((
                        location.CatalogDiscIndex.Value,
                        location.CatalogTrackIndex.Value)))
                .ToArray();
        var requiredDiscLocationKeys = sourceTrackLocations
            .Select(location => LocationKey(location.RootKey, location.DiscRelativeFolderPath))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var sourceDiscLocations = selectedTrackKeys is null
            ? document.DiscFileLocations!
            : document.DiscFileLocations!
                .Where(location => requiredDiscLocationKeys.Contains(
                    LocationKey(location.RootKey, location.RelativeFolderPath)))
                .ToArray();
        var discLocations = await UpsertDiscLocationsAsync(
            dbContext,
            roots,
            catalogDiscs,
            sourceDiscLocations,
            cancellationToken);

        await UpsertTrackLocationsAsync(
            dbContext,
            catalogDiscs,
            discLocations,
            sourceTrackLocations,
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

    private static async Task<Dictionary<string, DiscFileLocationEntity>> UpsertDiscLocationsAsync(
        MusicLibraryDbContext dbContext,
        IReadOnlyDictionary<string, AudioStorageRootEntity> roots,
        IReadOnlyDictionary<int, Domain.Entities.Disc> catalogDiscs,
        IReadOnlyCollection<MusicLibraryBackupDiscLocation> sourceLocations,
        CancellationToken cancellationToken)
    {
        var existing = await dbContext.DiscFileLocations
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
                location = new DiscFileLocationEntity
                {
                    AudioStorageRoot = roots[source.RootKey],
                    RelativeFolderPath = source.RelativeFolderPath,
                    RelativeFolderPathKey = AudioPathKey.Create(source.RelativeFolderPath)
                };
                dbContext.DiscFileLocations.Add(location);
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

    private static async Task UpsertTrackLocationsAsync(
        MusicLibraryDbContext dbContext,
        IReadOnlyDictionary<int, Domain.Entities.Disc> catalogDiscs,
        IReadOnlyDictionary<string, DiscFileLocationEntity> discLocations,
        IReadOnlyCollection<MusicLibraryBackupTrackLocation> sourceLocations,
        CancellationToken cancellationToken)
    {
        var existing = await dbContext.TrackFileLocations
            .Include(location => location.DiscFileLocation)
            .ThenInclude(location => location.AudioStorageRoot)
            .ToArrayAsync(cancellationToken);
        var existingByKey = existing.ToDictionary(
            location => TrackLocationKey(
                location.DiscFileLocation.AudioStorageRoot.Key,
                location.DiscFileLocation.RelativeFolderPath,
                location.RelativeFilePath),
            StringComparer.OrdinalIgnoreCase);

        foreach (var source in sourceLocations)
        {
            var key = TrackLocationKey(
                source.RootKey,
                source.DiscRelativeFolderPath,
                source.RelativeFilePath);
            if (!existingByKey.TryGetValue(key, out var location))
            {
                location = new TrackFileLocationEntity
                {
                    DiscFileLocation = discLocations[
                        LocationKey(source.RootKey, source.DiscRelativeFolderPath)],
                    RelativeFilePath = source.RelativeFilePath,
                    RelativeFilePathKey = AudioPathKey.Create(source.RelativeFilePath)
                };
                dbContext.TrackFileLocations.Add(location);
                existingByKey.Add(key, location);
            }

            var catalogTrack = FindCatalogTrack(catalogDiscs, source);
            location.TrackId = catalogTrack?.Id;
            location.ObservedTrackIndex = source.ObservedTrackIndex;
            location.Status = catalogTrack is null || IsStale(source.Status)
                ? AudioLocationStatus.Stale
                : AudioLocationStatus.Unverified;
            location.IsPreferred = catalogTrack is not null
                && location.Status == AudioLocationStatus.Unverified
                && source.IsPreferred;
            location.LastSeenUtc = source.LastSeenUtc;
            location.LastVerifiedUtc = source.LastVerifiedUtc;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static Domain.Entities.Track? FindCatalogTrack(
        IReadOnlyDictionary<int, Domain.Entities.Disc> catalogDiscs,
        MusicLibraryBackupTrackLocation source)
    {
        if (!source.CatalogDiscIndex.HasValue
            || !source.CatalogTrackIndex.HasValue
            || !catalogDiscs.TryGetValue(source.CatalogDiscIndex.Value, out var disc))
        {
            return null;
        }

        return disc.Tracks.SingleOrDefault(
            track => track.TrackIndex == source.CatalogTrackIndex.Value);
    }

    private static async Task ReassociateExistingStaleObservationsAsync(
        MusicLibraryDbContext dbContext,
        CancellationToken cancellationToken)
    {
        var discs = await dbContext.Discs
            .Include(disc => disc.Tracks)
            .ToDictionaryAsync(disc => disc.DiscIndex, cancellationToken);
        var discLocations = await dbContext.DiscFileLocations
            .Include(location => location.TrackLocations)
            .ToArrayAsync(cancellationToken);

        foreach (var discLocation in discLocations)
        {
            if (!discs.TryGetValue(discLocation.ObservedDiscIndex, out var disc))
            {
                continue;
            }

            discLocation.DiscId = disc.Id;
            foreach (var trackLocation in discLocation.TrackLocations)
            {
                trackLocation.TrackId = disc.Tracks.SingleOrDefault(
                    track => track.TrackIndex == trackLocation.ObservedTrackIndex)?.Id;
            }
        }
    }

    private static bool IsStale(string status) =>
        Enum.Parse<AudioLocationStatus>(status, ignoreCase: true)
            is AudioLocationStatus.Stale or AudioLocationStatus.Missing;

    private static string LocationKey(string rootKey, string relativeFolderPath) =>
        $"{rootKey}\0{relativeFolderPath}";

    private static string TrackLocationKey(
        string rootKey,
        string relativeFolderPath,
        string relativeFilePath) =>
        $"{rootKey}\0{relativeFolderPath}\0{relativeFilePath}";
}
