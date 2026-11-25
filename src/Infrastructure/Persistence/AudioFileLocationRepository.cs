using System.Data;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Domain.Enums;
using Cadenza.Infrastructure.Backup;
using Cadenza.Infrastructure.Filesystem;

namespace Cadenza.Infrastructure.Persistence;

// Reads coherent filepath evidence for the session and persists scan or user-initiated observation changes.
public sealed class AudioFileLocationRepository : IAudioFileLocationRepository, IAudioStorageRootReader
{
    private readonly IDbContextFactory<CadenzaDbContext> dbContextFactory;

    public AudioFileLocationRepository(IDbContextFactory<CadenzaDbContext> dbContextFactory)
    {
        this.dbContextFactory = dbContextFactory;
    }

    // Reads active bindings so an automated scan follows the roots the catalog has committed.
    public async Task<IReadOnlyList<AudioStorageRoot>> LoadEnabledRootsAsync(CancellationToken cancellationToken = default)
    {
        var roots = await DbContextRetryExecutor.ExecuteAsync(
            dbContextFactory, context => ReadEnabledRootRowsAsync(context, cancellationToken), cancellationToken);
        return roots.Select(root => root.ToModel()).ToArray();
    }

    // Maps one consistent set of detached SQL rows into the observations shared by browsing and editing.
    public async Task<AudioLocationSnapshotState> LoadSnapshotAsync(
        CancellationToken cancellationToken = default)
    {
        var rows = await DbContextRetryExecutor.ExecuteAsync(
            dbContextFactory,
            context => ReadSnapshotRowsAsync(context, cancellationToken),
            cancellationToken);
        var rootKeys = rows.Roots.ToDictionary(root => root.Id, root => root.Key);
        var discModelsById = rows.Folders.ToDictionary(
            folder => folder.Id,
            folder => ToModel(folder, rootKeys[folder.AudioStorageRootId]));
        var fileModels = rows.Files
            .Select(file => ToModel(file, discModelsById[file.DiscFolderLocationId]))
            .ToArray();

        return new AudioLocationSnapshotState(
            DateTime.UtcNow,
            rows.Roots.Select(root => root.ToModel()).ToArray(),
            rows.Tracks.Select(track => new AudioCatalogTrack(
                track.DiscId, track.DiscIndex, track.DiscTitle, track.TrackId, track.TrackIndex, track.Title,
                EnumDisplay.FromTrackGenre(track.Genre), track.Composer, track.PerformedBy, track.Opus)).ToArray(),
            discModelsById.Values.ToArray(),
            fileModels)
        {
            RepairIssues = rows.RepairIssues,
            GenreMoves = rows.GenreMoves
        };
    }

    // Reads tracks, roots, inventory, and repair evidence together under the shared filepath lock.
    private static async Task<SnapshotRows> ReadSnapshotRowsAsync(
        CadenzaDbContext dbContext,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        await AudioLocationSqlLock.AcquireAsync(dbContext, "Shared", cancellationToken);
        var roots = await ReadEnabledRootRowsAsync(dbContext, cancellationToken);
        var catalogTracks = await dbContext.Tracks
            .AsNoTracking()
            .OrderBy(track => track.Disc.DiscIndex)
            .ThenBy(track => track.TrackIndex)
            .Select(track => new SnapshotTrackRow(
                track.DiscId,
                track.Disc.DiscIndex,
                track.Disc.Title,
                track.Id,
                track.TrackIndex,
                track.Title,
                track.Genre,
                track.Composer,
                track.PerformedBy,
                track.Opus))
            .ToArrayAsync(cancellationToken);
        var discEntities = await dbContext.DiscFolderLocations
            .AsNoTracking()
            .Where(location => location.AudioStorageRoot.IsEnabled)
            .OrderBy(location => location.Id)
            .ToArrayAsync(cancellationToken);
        var fileEntities = await dbContext.AudioFileLocations
            .AsNoTracking()
            .Where(location => location.DiscFolderLocation.AudioStorageRoot.IsEnabled)
            .OrderBy(location => location.Id)
            .ToArrayAsync(cancellationToken);
        var repairIssues = await ReadCatalogRepairIssuesAsync(dbContext, catalogTracks, cancellationToken);
        var moves = await ReadGenreMovesAsync(dbContext, roots, discEntities, cancellationToken);
        var moveIssues = BuildGenreMoveIssues(moves, catalogTracks);

        // Release the SQL read locks before projecting the detached rows into the shared snapshot.
        await transaction.CommitAsync(cancellationToken);
        return new SnapshotRows(roots, catalogTracks, discEntities, fileEntities, repairIssues.Concat(moveIssues).ToArray(), moves);
    }

    // Checks whether pending destination folders remain observed under the same active bindings.
    private static async Task<IReadOnlyCollection<AudioGenreMoveEvidence>> ReadGenreMovesAsync(
        CadenzaDbContext dbContext, AudioStorageRootEntity[] roots, DiscFolderLocationEntity[] folders,
        CancellationToken cancellationToken)
    {
        var pending = await dbContext.AudioGenreMoveIssues.AsNoTracking().OrderBy(issue => issue.DiscId)
            .Select(issue => new { issue.DiscId, issue.Disc.DiscIndex, issue.DestinationGenre, issue.FoldersJson })
            .ToArrayAsync(cancellationToken);
        if (pending.Length == 0)
        {
            return [];
        }

        var rootsByKey = roots.ToDictionary(root => root.Key, StringComparer.OrdinalIgnoreCase);
        var knownFolders = folders.Where(folder => folder.DiscId.HasValue && folder.Status == AudioLocationStatus.Known)
            .Select(folder => (folder.DiscId!.Value, folder.AudioStorageRootId, folder.RelativeFolderPathKey))
            .ToHashSet();
        return pending.Select(issue =>
        {
            var placement = JsonSerializer.Deserialize<AudioGenreMoveFolder[]>(issue.FoldersJson) ?? [];
            var stillObserved = placement.Length > 0 && placement.All(folder => rootsByKey.TryGetValue(folder.RootKey, out var root)
                && string.Equals(AudioStorageRootBinding.Normalize(root.RootPath),
                    AudioStorageRootBinding.Normalize(folder.RootPath), StringComparison.OrdinalIgnoreCase)
                && knownFolders.Contains((issue.DiscId, root.Id, AudioPathKey.Create(folder.RelativeFolderPath))));
            return new AudioGenreMoveEvidence(issue.DiscId, issue.DiscIndex, issue.DestinationGenre, placement, stillObserved);
        }).ToArray();
    }

    // Derives per-track repair messages or a refresh message from pending move evidence.
    private static IEnumerable<CatalogRepairIssue> BuildGenreMoveIssues(
        IReadOnlyCollection<AudioGenreMoveEvidence> moves, IEnumerable<SnapshotTrackRow> tracks)
    {
        if (moves.Count == 0)
        {
            yield break;
        }

        var tracksByDisc = tracks.ToLookup(track => track.DiscId);
        foreach (var move in moves)
        {
            var folder = move.Folders.FirstOrDefault();
            var destination = EnumDisplay.FromTrackGenre(move.DestinationGenre);
            var blocked = tracksByDisc[move.DiscId].Where(track =>
                CatalogRepairRules.GetGenreProblem(move.DestinationGenre, track.Composer, track.PerformedBy) is not null);
            var reported = false;
            foreach (var track in blocked)
            {
                reported = true;
                yield return new CatalogRepairIssue($"{destination} requires a composer or performer for this track.",
                    move.DiscIndex, track.TrackIndex, destination, folder?.RootKey, folder?.RelativeFolderPath,
                    move.DiscId, track.TrackId, IsGenreMove: true);
            }
            if (!reported)
            {
                yield return new CatalogRepairIssue($"Refresh the audio folders to verify the move to {destination}.",
                    move.DiscIndex, Genre: destination, RootKey: folder?.RootKey, RelativePath: folder?.RelativeFolderPath,
                    DiscId: move.DiscId, IsGenreMove: true);
            }
        }
    }

    // Combines still-current restore evidence with metadata problems detected in the current catalog.
    private static async Task<IReadOnlyCollection<CatalogRepairIssue>> ReadCatalogRepairIssuesAsync(
        CadenzaDbContext dbContext, IEnumerable<SnapshotTrackRow> tracks, CancellationToken cancellationToken)
    {
        var issues = (await CadenzaRestoreEvidenceProjection.ReadPersistedIssuesAsync(dbContext, cancellationToken)).ToList();
        foreach (var track in tracks)
        {
            foreach (var reason in CatalogRepairRules.GetTrackProblems(track.Title, track.Genre, track.Composer, track.PerformedBy))
            {
                issues.Add(new CatalogRepairIssue(reason, track.DiscIndex, track.TrackIndex,
                    EnumDisplay.FromTrackGenre(track.Genre), DiscId: track.DiscId, TrackId: track.TrackId));
            }
        }

        var discs = await dbContext.Discs.AsNoTracking().Where(disc => disc.Title.Trim() == ""
            || disc.Media == DiscMedia.Unknown || disc.FileSampleRate != null || disc.FileBitDepth != null
            || disc.FileCodec != null || disc.FileBitRate != null)
            .Select(disc => new Domain.Entities.Disc
            {
                Id = disc.Id, DiscIndex = disc.DiscIndex, Title = disc.Title, Media = disc.Media,
                FileSampleRate = disc.FileSampleRate, FileBitDepth = disc.FileBitDepth,
                FileCodec = disc.FileCodec, FileBitRate = disc.FileBitRate
            }).ToArrayAsync(cancellationToken);
        foreach (var disc in discs)
        {
            CadenzaNativeRestorePlanner.AddDiscIssues(disc, issues);
        }

        return issues.Distinct().ToArray();
    }

    private static Task<AudioStorageRootEntity[]> ReadEnabledRootRowsAsync(
        CadenzaDbContext dbContext,
        CancellationToken cancellationToken) =>
        dbContext.AudioStorageRoots.AsNoTracking()
            .Where(root => root.IsEnabled)
            .OrderBy(root => root.PreferencePriority)
            .ThenBy(root => root.Id)
            .ToArrayAsync(cancellationToken);

    // Holds only the materialized rows from one successful SQL read transaction.
    private sealed record SnapshotRows(
        AudioStorageRootEntity[] Roots,
        SnapshotTrackRow[] Tracks,
        DiscFolderLocationEntity[] Folders,
        AudioFileLocationEntity[] Files,
        IReadOnlyCollection<CatalogRepairIssue> RepairIssues,
        IReadOnlyCollection<AudioGenreMoveEvidence> GenreMoves);

    // Carries the track and disc fields used by the filepath projection.
    private sealed record SnapshotTrackRow(
        int DiscId,
        int DiscIndex,
        string DiscTitle,
        int TrackId,
        int TrackIndex,
        string Title,
        TrackGenre Genre,
        string Composer,
        string? PerformedBy,
        string? Opus);

    // Validates the scan scope and observed binding before retrying the SQL reconciliation as one operation.
    public Task ReconcileScanAsync(
        AudioLocationScanRequest request,
        AudioLocationScanResult result,
        string observedRootPath,
        CancellationToken cancellationToken = default)
    {
        if (!string.Equals(request.RootKey, result.RootKey, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Scan result root does not match its request.");
        }

        var normalizedRootPath = AudioStorageRootBinding.Normalize(observedRootPath);
        return DbContextRetryExecutor.ExecuteAsync(
            dbContextFactory,
            dbContext => ReconcileScanAttemptAsync(dbContext, request, result, normalizedRootPath, cancellationToken),
            cancellationToken);
    }

    // Canonicalizes and deduplicates selected items before clearing their retained observations.
    public Task<AudioLocationForgetResult> ForgetLocationsAsync(
        IReadOnlyCollection<AudioLocationForgetTarget> targets,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(targets);

        var normalizedTargets = targets
            .Select(NormalizeForgetTarget)
            .DistinctBy(TargetKey, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (normalizedTargets.Length == 0)
        {
            throw new InvalidOperationException("Select at least one stale or missing folder observation to forget.");
        }

        var selectedFolderKeys = normalizedTargets
            .Where(target => target.RelativeFilePath is null)
            .Select(FolderTargetKey)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        normalizedTargets = normalizedTargets
            .Where(target =>
                target.RelativeFilePath is null
                || !selectedFolderKeys.Contains(FolderTargetKey(target)))
            .ToArray();

        AudioLocationForgetResult? validatedResult = null;
        return DbContextRetryExecutor.ExecuteAsync(
            dbContextFactory,
            dbContext => ForgetLocationsAttemptAsync(
                dbContext,
                normalizedTargets,
                () => validatedResult,
                result => validatedResult = result,
                cancellationToken),
            cancellationToken);
    }

    // Validates eligible observations and removes them atomically so a retry can recognize the prior outcome.
    private static async Task<AudioLocationForgetResult> ForgetLocationsAttemptAsync(
        CadenzaDbContext dbContext,
        IReadOnlyCollection<AudioLocationForgetTarget> targets,
        Func<AudioLocationForgetResult?> getValidatedResult,
        Action<AudioLocationForgetResult> setValidatedResult,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var rootKeys = targets
            .Select(target => target.RootKey)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var roots = await dbContext.AudioStorageRoots
            .Where(root => rootKeys.Contains(root.Key))
            .ToArrayAsync(cancellationToken);
        var rootsByKey = roots.ToDictionary(root => root.Key, StringComparer.OrdinalIgnoreCase);
        var missingRoot = rootKeys.FirstOrDefault(rootKey => !rootsByKey.ContainsKey(rootKey));
        if (missingRoot is not null)
        {
            throw new InvalidOperationException($"Audio storage root '{missingRoot}' was not found.");
        }

        var rootIds = roots.Select(root => root.Id).ToArray();
        var pathKeys = targets
            .Select(target => AudioPathKey.Create(target.RelativeFolderPath))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var locations = await dbContext.DiscFolderLocations
            .Where(location =>
                rootIds.Contains(location.AudioStorageRootId)
                && pathKeys.Contains(location.RelativeFolderPathKey))
            .Include(location => location.AudioStorageRoot)
            .Include(location => location.AudioFiles)
            .ToArrayAsync(cancellationToken);
        var locationsByKey = locations.ToDictionary(
            location => FolderTargetKey(
                location.AudioStorageRoot.Key,
                location.RelativeFolderPath),
            StringComparer.OrdinalIgnoreCase);

        var missingTargets = targets
            .Where(target => !TargetExists(target, locationsByKey))
            .ToArray();
        if (missingTargets.Length == targets.Count
            && getValidatedResult() is { } previouslyValidatedResult)
        {
            // A transient commit response can retry after the first attempt already deleted every target.
            return previouslyValidatedResult;
        }

        if (missingTargets.FirstOrDefault() is { } missingTarget)
        {
            var description = missingTarget.RelativeFilePath is null
                ? missingTarget.RelativeFolderPath
                : Path.Combine(missingTarget.RelativeFolderPath, missingTarget.RelativeFilePath);
            throw new InvalidOperationException(
                $"The retained audio observation '{description}' no longer exists.");
        }

        var foldersToDelete = new List<DiscFolderLocationEntity>();
        var filesToDelete = new List<AudioFileLocationEntity>();
        foreach (var target in targets)
        {
            var location = locationsByKey[FolderTargetKey(target)];

            if (location.ObservedDiscIndex != target.ObservedDiscIndex)
            {
                throw new InvalidOperationException(
                    $"The retained audio observation '{target.RelativeFolderPath}' changed before it could be forgotten.");
            }

            if (target.RelativeFilePath is null)
            {
                if (!IsForgettable(location.Status))
                {
                    throw new InvalidOperationException(
                        $"The retained folder observation '{target.RelativeFolderPath}' is now {location.Status} and cannot be forgotten.");
                }

                foldersToDelete.Add(location);
                continue;
            }

            var filePathKey = AudioPathKey.Create(target.RelativeFilePath);
            var file = location.AudioFiles.Single(candidate => string.Equals(
                candidate.RelativeFilePathKey,
                filePathKey,
                StringComparison.OrdinalIgnoreCase));
            if (!IsForgettable(file.Status))
            {
                throw new InvalidOperationException(
                    $"The retained file observation '{target.RelativeFilePath}' is now {file.Status} and cannot be forgotten.");
            }

            filesToDelete.Add(file);
        }

        var result = new AudioLocationForgetResult(
            foldersToDelete.Count,
            foldersToDelete.Sum(location => location.AudioFiles.Count) + filesToDelete.Count);
        setValidatedResult(result);
        dbContext.AudioFileLocations.RemoveRange(filesToDelete);
        dbContext.DiscFolderLocations.RemoveRange(foldersToDelete);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    private static AudioLocationForgetTarget NormalizeForgetTarget(AudioLocationForgetTarget target)
    {
        if (string.IsNullOrWhiteSpace(target.RootKey))
        {
            throw new InvalidOperationException("A retained folder observation must identify its audio storage root.");
        }

        if (string.IsNullOrWhiteSpace(target.RelativeFolderPath))
        {
            throw new InvalidOperationException("A retained folder observation must identify its relative folder path.");
        }

        if (target.ObservedDiscIndex <= 0)
        {
            throw new InvalidOperationException("A retained folder observation must identify its observed Disc ID.");
        }

        return target with
        {
            RootKey = target.RootKey.Trim(),
            RelativeFolderPath = Path.TrimEndingDirectorySeparator(target.RelativeFolderPath.Trim()),
            RelativeFilePath = string.IsNullOrWhiteSpace(target.RelativeFilePath)
                ? null
                : Path.TrimEndingDirectorySeparator(target.RelativeFilePath.Trim())
        };
    }

    private static bool IsForgettable(AudioLocationStatus status) =>
        status is AudioLocationStatus.Stale or AudioLocationStatus.Missing;

    private static bool TargetExists(
        AudioLocationForgetTarget target,
        IReadOnlyDictionary<string, DiscFolderLocationEntity> locationsByKey)
    {
        if (!locationsByKey.TryGetValue(FolderTargetKey(target), out var location))
        {
            return false;
        }

        return target.RelativeFilePath is null
            || location.AudioFiles.Any(file => string.Equals(
                file.RelativeFilePathKey,
                AudioPathKey.Create(target.RelativeFilePath),
                StringComparison.OrdinalIgnoreCase));
    }

    private static string TargetKey(AudioLocationForgetTarget target) =>
        $"{FolderTargetKey(target)}\0{(target.RelativeFilePath is null ? string.Empty : AudioPathKey.Create(target.RelativeFilePath))}";

    private static string FolderTargetKey(AudioLocationForgetTarget target) =>
        FolderTargetKey(target.RootKey, target.RelativeFolderPath);

    private static string FolderTargetKey(string rootKey, string relativeFolderPath) =>
        $"{rootKey}\0{AudioPathKey.Create(relativeFolderPath)}";

    // Records root availability and reconciles observed, missing, and relocated inventory within the scan's scope.
    private static async Task ReconcileScanAttemptAsync(
        CadenzaDbContext dbContext,
        AudioLocationScanRequest request,
        AudioLocationScanResult result,
        string normalizedRootPath,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await AudioLocationSqlLock.AcquireAsync(dbContext, "Exclusive", cancellationToken);
        var root = await dbContext.AudioStorageRoots.SingleOrDefaultAsync(
            candidate => candidate.Key == request.RootKey,
            cancellationToken)
            ?? throw new InvalidOperationException($"Audio storage root '{request.RootKey}' was not found.");

        if (!root.IsEnabled || !string.Equals(
                AudioStorageRootBinding.Normalize(root.RootPath),
                normalizedRootPath,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"The binding for audio storage root '{request.RootKey}' changed during the scan. Refresh its current location and try again.");
        }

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
        var affectedDiscIds = CollectAffectedCatalogDiscIds(
            request,
            existingDiscLocations,
            reconciledDiscs.Values);
        root.LastSuccessfulScanUtc = result.CompletedAtUtc;
        root.LastFailedScanUtc = null;
        await dbContext.SaveChangesAsync(cancellationToken);
        await ForgetRelocatedMissingFilesAsync(
            dbContext,
            affectedDiscIds,
            reconciledDiscs.Values,
            cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static int[] CollectAffectedCatalogDiscIds(
        AudioLocationScanRequest request,
        IEnumerable<DiscFolderLocationEntity> existingDiscLocations,
        IEnumerable<DiscFolderLocationEntity> reconciledDiscLocations)
    {
        var selectedDiscIndexes = request.SelectedDiscs
            .Select(disc => disc.DiscIndex)
            .ToHashSet();
        return existingDiscLocations
            .Where(location =>
                request.Scope == AudioLocationScanScope.Root
                || selectedDiscIndexes.Contains(location.ObservedDiscIndex))
            .Concat(reconciledDiscLocations)
            .Where(location => location.DiscId.HasValue)
            .Select(location => location.DiscId!.Value)
            .Distinct()
            .ToArray();
    }

    // Clears missing evidence only when current observations account for the relocated folders or files.
    private static async Task ForgetRelocatedMissingFilesAsync(
        CadenzaDbContext dbContext,
        IReadOnlyCollection<int> affectedDiscIds,
        IEnumerable<DiscFolderLocationEntity> scannedFolders,
        CancellationToken cancellationToken)
    {
        if (affectedDiscIds.Count == 0)
        {
            return;
        }

        var locations = await dbContext.DiscFolderLocations
            .Where(location =>
                location.DiscId.HasValue
                && affectedDiscIds.Contains(location.DiscId.Value))
            .Include(location => location.AudioStorageRoot)
            .Include(location => location.AudioFiles)
            .ToArrayAsync(cancellationToken);
        // Compare every retained part before exact filename matches remove individual observations.
        var foldersToDelete = locations.GroupBy(location => location.DiscId)
            .SelectMany(FindRelocatedFoldersByTrackNumber)
            .ToHashSet();
        var availableLocations = locations.Where(location => IsAvailableForReconciliation(location.AudioStorageRoot)).ToArray();
        var knownFiles = availableLocations
            .Where(location => location.Status == AudioLocationStatus.Known && location.LastVerifiedUtc.HasValue)
            .SelectMany(location => location.AudioFiles
                .Where(file => file.Status == AudioLocationStatus.Known && file.LastVerifiedUtc.HasValue)
                .Select(file => ExactFileIdentity(location, file)))
            .ToHashSet();

        var filesToDelete = scannedFolders.SelectMany(FindRelocatedFilesWithinFolder).ToHashSet();
        foreach (var location in availableLocations)
        {
            if (foldersToDelete.Contains(location))
            {
                continue;
            }

            var matchingMissingFiles = location.AudioFiles
                .Where(file =>
                    file.Status == AudioLocationStatus.Missing
                    && knownFiles.Contains(ExactFileIdentity(location, file)))
                .ToArray();
            if (matchingMissingFiles.Length == 0)
            {
                continue;
            }

            filesToDelete.UnionWith(matchingMissingFiles);
            if (location.Status == AudioLocationStatus.Missing
                && matchingMissingFiles.Length == location.AudioFiles.Count)
            {
                foldersToDelete.Add(location);
            }
        }

        dbContext.AudioFileLocations.RemoveRange(filesToDelete);
        dbContext.DiscFolderLocations.RemoveRange(foldersToDelete);
    }

    private static (int DiscId, int DiscIndex, string Segment, int? TrackIndex, string FileName) ExactFileIdentity(
        DiscFolderLocationEntity folder, AudioFileLocationEntity file) =>
        (folder.DiscId!.Value, folder.ObservedDiscIndex, (folder.SegmentSuffix ?? string.Empty).ToUpperInvariant(),
            file.PhysicalTrackIndex, Path.GetFileName(file.RelativeFilePath).ToUpperInvariant());

    private static bool IsAvailableForReconciliation(AudioStorageRootEntity root) =>
        root.IsEnabled && root.LastSuccessfulScanUtc.HasValue
        && !(root.LastFailedScanUtc > root.LastSuccessfulScanUtc);

    // Requires complete work and movement matching before clearing old file paths within one folder.
    private static IReadOnlyCollection<AudioFileLocationEntity> FindRelocatedFilesWithinFolder(DiscFolderLocationEntity folder)
    {
        if (folder.Status != AudioLocationStatus.Known)
        {
            return [];
        }

        var missing = folder.AudioFiles.Where(file => file.Status == AudioLocationStatus.Missing).ToArray();
        if (missing.Length == 0 || missing.Any(file => !file.LastSeenUtc.HasValue))
        {
            return [];
        }

        var knownPaths = folder.AudioFiles.Where(file => file.Status == AudioLocationStatus.Known)
            .Select(file => file.RelativeFilePath)
            .ToArray();
        return AudioWorkAndMovementMatcher.HaveCompleteMatch(
            missing.Select(file => file.RelativeFilePath).ToArray(), knownPaths)
            ? missing
            : [];
    }

    // Pairs old and new disc inventory by physical track numbers before removing displaced folder evidence.
    private static IReadOnlyCollection<DiscFolderLocationEntity> FindRelocatedFoldersByTrackNumber(
        IEnumerable<DiscFolderLocationEntity> locations)
    {
        var enabledLocations = locations.Where(location => location.AudioStorageRoot.IsEnabled).ToArray();
        var missing = enabledLocations.Where(location => location.Status == AudioLocationStatus.Missing).ToArray();
        var known = enabledLocations.Where(location => location.Status == AudioLocationStatus.Known).ToArray();
        if (missing.Length == 0 || known.Length == 0 || missing.Length + known.Length != enabledLocations.Length
            || enabledLocations.Any(location => !IsAvailableForReconciliation(location.AudioStorageRoot)))
        {
            return [];
        }

        return AudioDiscMoveMatcher.HaveMatchingTrackNumbers(
            missing.Select(BuildTrackInventory).ToArray(),
            known.Select(BuildTrackInventory).ToArray())
            ? missing
            : [];
    }

    private static AudioFolderTrackInventory BuildTrackInventory(DiscFolderLocationEntity folder)
    {
        var files = folder.Status == AudioLocationStatus.Missing
            ? folder.AudioFiles
            : folder.AudioFiles.Where(file => file.Status == AudioLocationStatus.Known);
        // Historical folder and file observations can have independent last-seen timestamps.
        var trackNumbers = files.Select(file =>
            file.Status == folder.Status && file.LastSeenUtc.HasValue
                ? file.PhysicalTrackIndex
                : null).ToArray();
        return new AudioFolderTrackInventory(folder.ObservedDiscIndex, folder.SegmentSuffix, trackNumbers);
    }

    // Marks absent observations missing only within the part of the root the scan can verify.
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

    private static AudioDiscLocationObservation ToModel(DiscFolderLocationEntity entity, string rootKey) =>
        new(
            rootKey,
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
