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
                EnumDisplay.FromTrackGenre(track.Genre)))
            .ToArrayAsync(cancellationToken);
        var discEntities = await dbContext.DiscFileLocations
            .AsNoTracking()
            .Include(location => location.AudioStorageRoot)
            .OrderBy(location => location.Id)
            .ToArrayAsync(cancellationToken);
        var trackEntities = await dbContext.TrackFileLocations
            .AsNoTracking()
            .Include(location => location.DiscFileLocation)
            .ThenInclude(location => location.AudioStorageRoot)
            .OrderBy(location => location.Id)
            .ToArrayAsync(cancellationToken);

        var discModelsById = discEntities.ToDictionary(
            location => location.Id,
            ToModel);
        var trackModels = trackEntities
            .Select(location => ToModel(location, discModelsById[location.DiscFileLocationId]))
            .ToArray();

        return new AudioLocationSnapshotState(
            DateTime.UtcNow,
            roots.Select(ToModel).ToArray(),
            catalogTracks,
            discModelsById.Values.ToArray(),
            trackModels);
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

    public Task SetPreferredTrackLocationAsync(
        int trackId,
        string rootKey,
        string discRelativeFolderPath,
        string relativeFilePath,
        CancellationToken cancellationToken = default)
    {
        return DbContextRetryExecutor.ExecuteAsync(
            dbContextFactory,
            async dbContext =>
            {
                await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
                var locations = await dbContext.TrackFileLocations
                    .Include(location => location.DiscFileLocation)
                    .ThenInclude(location => location.AudioStorageRoot)
                    .Where(location => location.TrackId == trackId)
                    .ToArrayAsync(cancellationToken);
                var selected = locations.SingleOrDefault(location =>
                    string.Equals(
                        location.DiscFileLocation.AudioStorageRoot.Key,
                        rootKey,
                        StringComparison.OrdinalIgnoreCase)
                    && string.Equals(
                        location.DiscFileLocation.RelativeFolderPath,
                        discRelativeFolderPath,
                        StringComparison.OrdinalIgnoreCase)
                    && string.Equals(
                        location.RelativeFilePath,
                        relativeFilePath,
                        StringComparison.OrdinalIgnoreCase));

                if (selected is null || !IsVerifiedCandidate(selected.Status))
                {
                    throw new InvalidOperationException("The selected filepath is no longer a verified candidate.");
                }

                foreach (var location in locations)
                {
                    location.IsPreferred = false;
                }

                await dbContext.SaveChangesAsync(cancellationToken);
                selected.IsPreferred = true;
                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            },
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

        var existingDiscLocations = await dbContext.DiscFileLocations
            .Where(location => location.AudioStorageRootId == root.Id)
            .Include(location => location.TrackLocations)
            .ToArrayAsync(cancellationToken);
        var discIndexes = result.DiscLocations
            .Select(location => location.ObservedDiscIndex)
            .Distinct()
            .ToArray();
        var catalogDiscs = await dbContext.Discs
            .Where(disc => discIndexes.Contains(disc.DiscIndex))
            .ToDictionaryAsync(disc => disc.DiscIndex, cancellationToken);
        var catalogDiscIds = catalogDiscs.Values.Select(disc => disc.Id).ToArray();
        var catalogTracks = await dbContext.Tracks
            .Where(track => catalogDiscIds.Contains(track.DiscId))
            .ToDictionaryAsync(track => (track.DiscId, track.TrackIndex), cancellationToken);
        var existingDiscByPathKey = existingDiscLocations.ToDictionary(
            location => location.RelativeFolderPathKey,
            StringComparer.OrdinalIgnoreCase);
        var reconciledDiscs = new Dictionary<string, DiscFileLocationEntity>(StringComparer.OrdinalIgnoreCase);

        foreach (var observation in result.DiscLocations)
        {
            var pathKey = AudioPathKey.Create(observation.RelativeFolderPath);
            if (!existingDiscByPathKey.TryGetValue(pathKey, out var entity))
            {
                entity = new DiscFileLocationEntity
                {
                    AudioStorageRoot = root,
                    RelativeFolderPath = observation.RelativeFolderPath,
                    RelativeFolderPathKey = pathKey
                };
                dbContext.DiscFileLocations.Add(entity);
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

        var observedTrackKeys = new HashSet<(DiscFileLocationEntity Disc, string PathKey)>();
        foreach (var observation in result.TrackLocations)
        {
            var discPathKey = AudioPathKey.Create(observation.DiscLocation.RelativeFolderPath);
            if (!reconciledDiscs.TryGetValue(discPathKey, out var discLocation))
            {
                continue;
            }

            var pathKey = AudioPathKey.Create(observation.RelativeFilePath);
            var entity = discLocation.TrackLocations.SingleOrDefault(
                location => string.Equals(
                    location.RelativeFilePathKey,
                    pathKey,
                    StringComparison.OrdinalIgnoreCase));

            if (entity is null)
            {
                entity = new TrackFileLocationEntity
                {
                    DiscFileLocation = discLocation,
                    RelativeFilePath = observation.RelativeFilePath,
                    RelativeFilePathKey = pathKey
                };
                dbContext.TrackFileLocations.Add(entity);
            }
            else
            {
                EnsureSamePath(entity.RelativeFilePath, observation.RelativeFilePath, pathKey);
            }

            if (discLocation.DiscId.HasValue
                && catalogTracks.TryGetValue(
                    (discLocation.DiscId.Value, observation.ObservedTrackIndex),
                    out var catalogTrack))
            {
                entity.TrackId = catalogTrack.Id;
                entity.Status = observation.Status;
            }
            else
            {
                entity.TrackId = null;
                entity.Status = AudioLocationStatus.Stale;
            }

            entity.ObservedTrackIndex = observation.ObservedTrackIndex;
            entity.LastSeenUtc = observation.LastSeenUtc;
            entity.LastVerifiedUtc = observation.LastVerifiedUtc;
            entity.IsPreferred = false;
            observedTrackKeys.Add((discLocation, pathKey));
        }

        MarkMissingLocations(
            request,
            result,
            existingDiscLocations,
            reconciledDiscs.Values,
            observedTrackKeys);
        root.LastSuccessfulScanUtc = result.CompletedAtUtc;
        root.LastFailedScanUtc = null;
        await dbContext.SaveChangesAsync(cancellationToken);
        await RecalculateTrackConflictsAndPreferencesAsync(dbContext, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static void MarkMissingLocations(
        AudioLocationScanRequest request,
        AudioLocationScanResult result,
        IReadOnlyCollection<DiscFileLocationEntity> existingDiscLocations,
        IEnumerable<DiscFileLocationEntity> reconciledDiscLocations,
        IReadOnlySet<(DiscFileLocationEntity Disc, string PathKey)> observedTrackKeys)
    {
        var observedDiscs = reconciledDiscLocations.ToHashSet();
        var selectedDiscIds = request.SelectedTracks.Select(track => track.DiscId).ToHashSet();
        var selectedTrackIds = request.SelectedTracks.Select(track => track.TrackId).ToHashSet();

        foreach (var discLocation in existingDiscLocations)
        {
            var discWasInScope = request.Scope == AudioLocationScanScope.Root
                || (discLocation.DiscId.HasValue && selectedDiscIds.Contains(discLocation.DiscId.Value));

            if (discWasInScope && !observedDiscs.Contains(discLocation))
            {
                discLocation.Status = AudioLocationStatus.Missing;
                discLocation.LastVerifiedUtc = result.CompletedAtUtc;
            }

            foreach (var trackLocation in discLocation.TrackLocations)
            {
                var trackWasInScope = request.Scope == AudioLocationScanScope.Root
                    || (trackLocation.TrackId.HasValue
                        && selectedTrackIds.Contains(trackLocation.TrackId.Value));
                var pathKey = (discLocation, trackLocation.RelativeFilePathKey);

                if (trackWasInScope && !observedTrackKeys.Contains(pathKey))
                {
                    trackLocation.Status = AudioLocationStatus.Missing;
                    trackLocation.IsPreferred = false;
                    trackLocation.LastVerifiedUtc = result.CompletedAtUtc;
                }
            }
        }
    }

    internal static async Task RecalculateTrackConflictsAndPreferencesAsync(
        MusicLibraryDbContext dbContext,
        CancellationToken cancellationToken)
    {
        var locations = await dbContext.TrackFileLocations
            .Include(location => location.DiscFileLocation)
            .ThenInclude(location => location.AudioStorageRoot)
            .Where(location => location.TrackId != null)
            .ToArrayAsync(cancellationToken);
        var retainedPreferredIds = locations
            .Where(location =>
                location.IsPreferred && location.Status == AudioLocationStatus.Conflict)
            .Select(location => location.Id)
            .ToHashSet();

        // SQL Server can otherwise observe the new preferred row before the old
        // row's update in the same batch and reject the transient duplicate.
        if (locations.Any(location => location.IsPreferred))
        {
            foreach (var location in locations)
            {
                location.IsPreferred = false;
            }

            await dbContext.SaveChangesAsync(cancellationToken);
        }

        foreach (var group in locations.GroupBy(location => location.TrackId!.Value))
        {
            var allTrackLocations = group.ToArray();
            var verifiedCandidates = allTrackLocations
                .Where(location => IsVerifiedCandidate(location.Status))
                .ToArray();
            var candidates = verifiedCandidates.Length > 0
                ? verifiedCandidates
                : allTrackLocations
                    .Where(location => location.Status == AudioLocationStatus.Unverified)
                    .ToArray();

            foreach (var inactive in allTrackLocations.Except(candidates))
            {
                inactive.IsPreferred = false;
            }

            if (candidates.Length == 0)
            {
                continue;
            }

            // A preferred row that already participated in a conflict represents
            // a retained user/precedence choice. A single-copy Known row was only
            // preferred by default and must not outrank a newly discovered root.
            var preferred = candidates.SingleOrDefault(location =>
                retainedPreferredIds.Contains(location.Id));

            if (verifiedCandidates.Length > 0)
            {
                foreach (var candidate in candidates)
                {
                    candidate.Status = candidates.Length > 1
                        ? AudioLocationStatus.Conflict
                        : AudioLocationStatus.Known;
                }
            }

            if (preferred is not null)
            {
                preferred.IsPreferred = true;
                continue;
            }

            var bestPriority = candidates.Min(
                location => location.DiscFileLocation.AudioStorageRoot.PreferencePriority);
            var bestCandidates = candidates
                .Where(location =>
                    location.DiscFileLocation.AudioStorageRoot.PreferencePriority == bestPriority)
                .ToArray();

            if (bestCandidates.Length == 1)
            {
                bestCandidates[0].IsPreferred = true;
            }
        }
    }

    private static bool IsVerifiedCandidate(AudioLocationStatus status) =>
        status is AudioLocationStatus.Known or AudioLocationStatus.Conflict;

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

    private static AudioDiscLocationObservation ToModel(DiscFileLocationEntity entity) =>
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

    private static AudioTrackLocationObservation ToModel(
        TrackFileLocationEntity entity,
        AudioDiscLocationObservation discLocation) =>
        new(
            discLocation,
            entity.RelativeFilePath,
            entity.ObservedTrackIndex,
            entity.Status,
            entity.TrackId,
            entity.IsPreferred,
            entity.LastSeenUtc,
            entity.LastVerifiedUtc);
}
