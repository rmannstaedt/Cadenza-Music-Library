using Microsoft.EntityFrameworkCore;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Application.Models;
using MusicLibrary.Infrastructure.Filesystem;

namespace MusicLibrary.Infrastructure.Persistence;

public sealed class AudioFileLocationRepository : IAudioFileLocationRepository
{
    private readonly IDbContextFactory<MusicLibraryDbContext> dbContextFactory;

    public AudioFileLocationRepository(IDbContextFactory<MusicLibraryDbContext> dbContextFactory)
    {
        this.dbContextFactory = dbContextFactory;
    }

    public async Task<AudioLocationSnapshotState> LoadSnapshotAsync(
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var roots = await dbContext.AudioStorageRoots
            .AsNoTracking()
            .OrderBy(root => root.PreferencePriority)
            .ThenBy(root => root.Id)
            .ToArrayAsync(cancellationToken);
        var catalogTracks = await dbContext.Tracks
            .AsNoTracking()
            .Include(track => track.Disc)
            .OrderBy(track => track.Disc.DiscIndex)
            .ThenBy(track => track.TrackIndex)
            .Select(track => new AudioCatalogTrack(
                track.DiscId,
                track.Disc.DiscIndex,
                track.Disc.Title,
                track.Id,
                track.TrackIndex,
                track.Title,
                EnumDisplay.FromTrackGenre(track.Genre),
                track.Composer,
                track.PerformedBy))
            .ToArrayAsync(cancellationToken);
        var discEntities = await dbContext.DiscFolderLocations
            .AsNoTracking()
            .Include(location => location.AudioStorageRoot)
            .OrderBy(location => location.Id)
            .ToArrayAsync(cancellationToken);
        var fileEntities = await dbContext.AudioFileLocations
            .AsNoTracking()
            .Include(location => location.DiscFolderLocation)
            .ThenInclude(location => location.AudioStorageRoot)
            .OrderBy(location => location.Id)
            .ToArrayAsync(cancellationToken);

        var discModelsById = discEntities.ToDictionary(location => location.Id, ToModel);
        var fileModels = fileEntities
            .Select(location => ToModel(location, discModelsById[location.DiscFolderLocationId]))
            .ToArray();

        return new AudioLocationSnapshotState(
            DateTime.UtcNow,
            roots.Select(ToModel).ToArray(),
            catalogTracks,
            discModelsById.Values.ToArray(),
            fileModels);
    }

    public Task ReconcileScanAsync(
        AudioLocationScanRequest request,
        AudioLocationScanResult result,
        CancellationToken cancellationToken = default)
    {
        if (!string.Equals(request.RootKey, result.RootKey, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Scan result root does not match its request.");
        }

        return DbContextRetryExecutor.ExecuteAsync(
            dbContextFactory,
            dbContext => ReconcileScanAttemptAsync(dbContext, request, result, cancellationToken),
            cancellationToken);
    }

    private static async Task ReconcileScanAttemptAsync(
        MusicLibraryDbContext dbContext,
        AudioLocationScanRequest request,
        AudioLocationScanResult result,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var root = await dbContext.AudioStorageRoots.SingleOrDefaultAsync(
            candidate => candidate.Key == request.RootKey,
            cancellationToken)
            ?? throw new InvalidOperationException($"Audio storage root '{request.RootKey}' was not found.");

        if (!result.RootEnumerationSucceeded)
        {
            root.LastFailedScanUtc = result.CompletedAtUtc;
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        var existingDiscLocations = await dbContext.DiscFolderLocations
            .Where(location => location.AudioStorageRootId == root.Id)
            .Include(location => location.AudioFiles)
            .ToArrayAsync(cancellationToken);
        var discIndexes = result.DiscLocations
            .Select(location => location.ObservedDiscIndex)
            .Distinct()
            .ToArray();
        var catalogDiscs = await dbContext.Discs
            .Where(disc => discIndexes.Contains(disc.DiscIndex))
            .ToDictionaryAsync(disc => disc.DiscIndex, cancellationToken);
        var existingDiscByPathKey = existingDiscLocations.ToDictionary(
            location => location.RelativeFolderPathKey,
            StringComparer.OrdinalIgnoreCase);
        var reconciledDiscs = new Dictionary<string, DiscFolderLocationEntity>(StringComparer.OrdinalIgnoreCase);

        foreach (var observation in result.DiscLocations)
        {
            var pathKey = AudioPathKey.Create(observation.RelativeFolderPath);
            if (!existingDiscByPathKey.TryGetValue(pathKey, out var entity))
            {
                entity = new DiscFolderLocationEntity
                {
                    AudioStorageRoot = root,
                    RelativeFolderPath = observation.RelativeFolderPath,
                    RelativeFolderPathKey = pathKey
                };
                dbContext.DiscFolderLocations.Add(entity);
                existingDiscByPathKey.Add(pathKey, entity);
            }
            else
            {
                EnsureSamePath(entity.RelativeFolderPath, observation.RelativeFolderPath, pathKey);
            }

            catalogDiscs.TryGetValue(observation.ObservedDiscIndex, out var catalogDisc);
            entity.DiscId = catalogDisc?.Id;
            entity.ObservedDiscIndex = observation.ObservedDiscIndex;
            entity.SegmentSuffix = observation.SegmentSuffix?.ToString();
            entity.NamingFormat = observation.NamingFormat;
            entity.Status = catalogDisc is null ? AudioLocationStatus.Stale : observation.Status;
            entity.LastSeenUtc = observation.LastSeenUtc;
            entity.LastVerifiedUtc = observation.LastVerifiedUtc;
            reconciledDiscs.Add(pathKey, entity);
        }

        var observedFileKeys = new HashSet<(DiscFolderLocationEntity Disc, string PathKey)>();
        foreach (var observation in result.AudioFileLocations)
        {
            var discPathKey = AudioPathKey.Create(observation.DiscLocation.RelativeFolderPath);
            if (!reconciledDiscs.TryGetValue(discPathKey, out var discLocation))
            {
                continue;
            }

            var pathKey = AudioPathKey.Create(observation.RelativeFilePath);
            var entity = discLocation.AudioFiles.SingleOrDefault(location => string.Equals(
                location.RelativeFilePathKey,
                pathKey,
                StringComparison.OrdinalIgnoreCase));

            if (entity is null)
            {
                entity = new AudioFileLocationEntity
                {
                    DiscFolderLocation = discLocation,
                    RelativeFilePath = observation.RelativeFilePath,
                    RelativeFilePathKey = pathKey
                };
                dbContext.AudioFileLocations.Add(entity);
            }
            else
            {
                EnsureSamePath(entity.RelativeFilePath, observation.RelativeFilePath, pathKey);
            }

            entity.PhysicalTrackIndex = observation.PhysicalTrackIndex;
            entity.Status = discLocation.DiscId.HasValue
                ? observation.Status
                : AudioLocationStatus.Stale;
            entity.LastSeenUtc = observation.LastSeenUtc;
            entity.LastVerifiedUtc = observation.LastVerifiedUtc;
            observedFileKeys.Add((discLocation, pathKey));
        }

        MarkMissingLocations(
            request,
            result,
            existingDiscLocations,
            reconciledDiscs.Values,
            observedFileKeys);
        root.LastSuccessfulScanUtc = result.CompletedAtUtc;
        root.LastFailedScanUtc = null;
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static void MarkMissingLocations(
        AudioLocationScanRequest request,
        AudioLocationScanResult result,
        IReadOnlyCollection<DiscFolderLocationEntity> existingDiscLocations,
        IEnumerable<DiscFolderLocationEntity> reconciledDiscLocations,
        IReadOnlySet<(DiscFolderLocationEntity Disc, string PathKey)> observedFileKeys)
    {
        var observedDiscs = reconciledDiscLocations.ToHashSet();
        var selectedDiscIndexes = request.SelectedDiscs
            .Select(disc => disc.DiscIndex)
            .ToHashSet();

        foreach (var discLocation in existingDiscLocations)
        {
            var discWasInScope = request.Scope == AudioLocationScanScope.Root
                || selectedDiscIndexes.Contains(discLocation.ObservedDiscIndex);

            if (discWasInScope && !observedDiscs.Contains(discLocation))
            {
                discLocation.Status = AudioLocationStatus.Missing;
                discLocation.LastVerifiedUtc = result.CompletedAtUtc;
            }

            foreach (var fileLocation in discLocation.AudioFiles)
            {
                var pathKey = (discLocation, fileLocation.RelativeFilePathKey);
                if (discWasInScope && !observedFileKeys.Contains(pathKey))
                {
                    fileLocation.Status = AudioLocationStatus.Missing;
                    fileLocation.LastVerifiedUtc = result.CompletedAtUtc;
                }
            }
        }
    }

    private static void EnsureSamePath(string persistedPath, string observedPath, string key)
    {
        if (!string.Equals(persistedPath, observedPath, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Audio path key collision detected for '{persistedPath}' and '{observedPath}' ({key}).");
        }
    }

    private static AudioStorageRoot ToModel(AudioStorageRootEntity entity) =>
        new(
            entity.Key,
            entity.DisplayName,
            entity.RootPath,
            entity.Role,
            entity.PreferencePriority,
            entity.LastSuccessfulScanUtc,
            entity.LastFailedScanUtc);

    private static AudioDiscLocationObservation ToModel(DiscFolderLocationEntity entity) =>
        new(
            entity.AudioStorageRoot.Key,
            entity.RelativeFolderPath,
            entity.ObservedDiscIndex,
            string.IsNullOrEmpty(entity.SegmentSuffix) ? null : entity.SegmentSuffix[0],
            entity.NamingFormat,
            entity.Status,
            entity.DiscId,
            entity.LastSeenUtc,
            entity.LastVerifiedUtc);

    private static AudioFileLocationObservation ToModel(
        AudioFileLocationEntity entity,
        AudioDiscLocationObservation discLocation) =>
        new(
            discLocation,
            entity.RelativeFilePath,
            entity.PhysicalTrackIndex,
            entity.Status,
            entity.LastSeenUtc,
            entity.LastVerifiedUtc);
}
