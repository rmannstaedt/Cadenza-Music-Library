using Microsoft.EntityFrameworkCore;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Application.Models;
using MusicLibrary.Application.Services;
using MusicLibrary.Domain.Entities;

namespace MusicLibrary.Infrastructure.Persistence;

public sealed class DiscRepository : IDiscRepository
{
    private readonly IDbContextFactory<MusicLibraryDbContext> dbContextFactory;
    private readonly IAudioLocationSnapshot? audioLocationSnapshot;

    public DiscRepository(
        IDbContextFactory<MusicLibraryDbContext> dbContextFactory,
        IAudioLocationSnapshot? audioLocationSnapshot = null)
    {
        this.dbContextFactory = dbContextFactory;
        this.audioLocationSnapshot = audioLocationSnapshot;
    }

    public async Task<bool> HasAnyAsync(CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.Discs.AnyAsync(cancellationToken);
    }

    public async Task AddRangeAsync(IEnumerable<Disc> discs, CancellationToken cancellationToken = default)
    {
        var discList = discs.ToList();

        if (discList.Count == 0)
        {
            return;
        }

        AssignMissingTrackIndexes(discList);
        var snapshots = discList.Select(CatalogEntityCloner.CloneDisc).ToArray();

        var persistedDiscs = await DbContextRetryExecutor.ExecuteAsync(
            dbContextFactory,
            async dbContext =>
            {
                var committedDiscs = await TryLoadCommittedAddRangeAsync(
                    dbContext,
                    snapshots,
                    cancellationToken);

                if (committedDiscs is not null)
                {
                    return committedDiscs;
                }

                var attemptDiscs = snapshots.Select(CatalogEntityCloner.CloneDisc).ToArray();
                await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

                await dbContext.Discs.AddRangeAsync(attemptDiscs, cancellationToken);
                await DiscIndexAllocator.EnsureNextDiscIndexAtLeastAsync(
                    dbContext,
                    DiscIndexAllocator.GetNextDiscIndexAfter(attemptDiscs),
                    cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return attemptDiscs;
            },
            cancellationToken);

        ApplyPersistedIdentities(discList, persistedDiscs);
    }

    public async Task ReplaceAllAsync(IEnumerable<Disc> discs, CancellationToken cancellationToken = default)
    {
        var discList = discs.ToList();
        AssignMissingTrackIndexes(discList);
        var snapshots = discList.Select(CatalogEntityCloner.CloneDisc).ToArray();

        var persistedDiscs = await DbContextRetryExecutor.ExecuteAsync(
            dbContextFactory,
            async dbContext =>
            {
                var attemptDiscs = snapshots.Select(CatalogEntityCloner.CloneDisc).ToArray();
                await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

                dbContext.Tracks.RemoveRange(dbContext.Tracks);
                dbContext.Discs.RemoveRange(dbContext.Discs);
                await dbContext.SaveChangesAsync(cancellationToken);

                if (attemptDiscs.Length > 0)
                {
                    await dbContext.Discs.AddRangeAsync(attemptDiscs, cancellationToken);
                }

                await DiscIndexAllocator.ResetNextDiscIndexAsync(
                    dbContext,
                    DiscIndexAllocator.GetNextDiscIndexAfter(attemptDiscs),
                    cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return attemptDiscs;
            },
            cancellationToken);

        ApplyPersistedIdentities(discList, persistedDiscs);
    }

    public async Task<IReadOnlyCollection<Disc>> GetDiscsWithTracksAsync(
        string? genreFilter,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(genreFilter))
        {
            return await GetAllDiscsWithTracksAsync(cancellationToken);
        }

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = ApplyGenreFilter(dbContext.Discs.AsNoTracking(), genreFilter);
        return await query
            .OrderBy(disc => disc.DiscIndex)
            .ThenBy(disc => disc.Id)
            .Include(disc => disc.Tracks)
            .ToArrayAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<Disc>> GetPreviewDiscsWithTracksAsync(
        string? genreFilter,
        int discCount,
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = dbContext.Discs.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(genreFilter)
            && EnumDisplay.TryParseTrackGenre(genreFilter, out var parsedGenreFilter))
        {
            query = query.Where(disc => disc.Tracks.Any(track => track.Genre == parsedGenreFilter));
        }

        var discs = await query
            .OrderBy(disc => disc.Title)
            .ThenBy(disc => disc.Id)
            .Take(discCount)
            .ToArrayAsync(cancellationToken);

        var discIds = discs
            .Select(disc => disc.Id)
            .ToArray();

        var tracksByDiscId = (await dbContext.Tracks
                .AsNoTracking()
                .Where(track => discIds.Contains(track.DiscId))
                .OrderBy(track => track.DiscId)
                .ThenBy(track => track.Id)
                .ToArrayAsync(cancellationToken))
            .GroupBy(track => track.DiscId)
            .ToDictionary(group => group.Key, group => group.ToArray());

        foreach (var disc in discs)
        {
            if (!tracksByDiscId.TryGetValue(disc.Id, out var tracks))
            {
                continue;
            }

            foreach (var track in tracks)
            {
                disc.Tracks.Add(track);
            }
        }

        return discs;
    }

    private async Task<IReadOnlyCollection<Disc>> GetAllDiscsWithTracksAsync(
        CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        var discs = await dbContext.Discs
            .AsNoTracking()
            .OrderBy(disc => disc.DiscIndex)
            .ThenBy(disc => disc.Id)
            .ToArrayAsync(cancellationToken);

        var tracksByDiscId = (await dbContext.Tracks
                .AsNoTracking()
                .OrderBy(track => track.DiscId)
                .ThenBy(track => track.Id)
                .ToArrayAsync(cancellationToken))
            .GroupBy(track => track.DiscId)
            .ToDictionary(group => group.Key, group => group.ToArray());

        foreach (var disc in discs)
        {
            if (!tracksByDiscId.TryGetValue(disc.Id, out var tracks))
            {
                continue;
            }

            foreach (var track in tracks)
            {
                disc.Tracks.Add(track);
            }
        }

        return discs;
    }

    public async Task<Disc?> GetDiscWithTracksByIdAsync(
        int discId,
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        return await dbContext.Discs
            .AsNoTracking()
            .Include(candidate => candidate.Tracks)
            .SingleOrDefaultAsync(candidate => candidate.Id == discId, cancellationToken);
    }

    public async Task<bool> DiscIndexExistsAsync(
        int discIndex,
        int? excludingDiscId = null,
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        return await dbContext.Discs.AnyAsync(
            candidate => candidate.DiscIndex == discIndex
                && (!excludingDiscId.HasValue || candidate.Id != excludingDiscId.Value),
            cancellationToken);
    }

    public async Task<int> AllocateNextDiscIndexAsync(CancellationToken cancellationToken = default)
    {
        return await DiscIndexAllocator.AllocateNextDiscIndexAsync(dbContextFactory, cancellationToken);
    }

    public async Task DeleteTracksAndDiscsAsync(
        IReadOnlyCollection<int> trackIds,
        IReadOnlyCollection<int> discIds,
        CancellationToken cancellationToken = default)
    {
        var distinctTrackIds = trackIds
            .Where(trackId => trackId > 0)
            .Distinct()
            .ToArray();
        var distinctDiscIds = discIds
            .Where(discId => discId > 0)
            .Distinct()
            .ToArray();

        if (distinctTrackIds.Length == 0 && distinctDiscIds.Length == 0)
        {
            return;
        }

        await DbContextRetryExecutor.ExecuteAsync(
            dbContextFactory,
            async dbContext =>
            {
                await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

                await MarkTrackLocationsStaleAsync(
                    dbContext,
                    distinctTrackIds,
                    cancellationToken);
                await MarkDiscLocationsStaleAsync(
                    dbContext,
                    distinctDiscIds,
                    cancellationToken);

                if (distinctTrackIds.Length > 0)
                {
                    var tracks = await dbContext.Tracks
                        .Where(track => distinctTrackIds.Contains(track.Id)
                            && !distinctDiscIds.Contains(track.DiscId))
                        .ToArrayAsync(cancellationToken);

                    dbContext.Tracks.RemoveRange(tracks);
                }

                if (distinctDiscIds.Length > 0)
                {
                    var discs = await dbContext.Discs
                        .Where(disc => distinctDiscIds.Contains(disc.Id))
                        .ToArrayAsync(cancellationToken);

                    dbContext.Discs.RemoveRange(discs);
                }

                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            },
            cancellationToken);
        await RefreshLocationSnapshotAsync(cancellationToken);
    }

    public async Task<Disc> AddDiscAsync(
        Disc disc,
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        NormalizeDisc(disc);
        AssignMissingTrackIndexes(disc);
        await dbContext.Discs.AddAsync(disc, cancellationToken);
        await DiscIndexAllocator.EnsureNextDiscIndexAtLeastAsync(dbContext, disc.DiscIndex + 1, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return disc;
    }

    public async Task<Track> AddTrackAsync(
        int discId,
        Track track,
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        if (!await dbContext.Discs.AnyAsync(disc => disc.Id == discId, cancellationToken))
        {
            throw new InvalidOperationException("The selected disc no longer exists.");
        }

        track.Id = 0;
        track.DiscId = discId;
        track.TrackIndex = await GetNextTrackIndexAsync(dbContext, discId, cancellationToken);
        NormalizeTrack(track);
        await dbContext.Tracks.AddAsync(track, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return track;
    }

    public async Task<Track> UpdateDiscAndAddTrackAsync(
        Disc disc,
        Track track,
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        var entity = await dbContext.Discs
            .SingleOrDefaultAsync(candidate => candidate.Id == disc.Id, cancellationToken);

        if (entity is null)
        {
            throw new InvalidOperationException("The selected disc no longer exists.");
        }

        NormalizeDiscMetadata(disc);
        var discIndexChanged = entity.DiscIndex != disc.DiscIndex;
        ApplyDiscMetadata(entity, disc);
        await DiscIndexAllocator.EnsureNextDiscIndexAtLeastAsync(dbContext, disc.DiscIndex + 1, cancellationToken);

        track.Id = 0;
        track.DiscId = entity.Id;
        track.TrackIndex = await GetNextTrackIndexAsync(dbContext, entity.Id, cancellationToken);
        NormalizeTrack(track);
        await dbContext.Tracks.AddAsync(track, cancellationToken);

        if (discIndexChanged)
        {
            await MarkDiscLocationsStaleAsync(dbContext, [entity.Id], cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await RefreshLocationSnapshotAsync(cancellationToken);
        return track;
    }

    public async Task<Track> UpdateTrackAsync(
        int discId,
        Track track,
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        var entity = await dbContext.Tracks
            .SingleOrDefaultAsync(
                candidate => candidate.Id == track.Id && candidate.DiscId == discId,
                cancellationToken);

        if (entity is null)
        {
            throw new InvalidOperationException("The selected track no longer exists.");
        }

        entity.Genre = track.Genre;
        entity.Composer = track.Composer.Trim();
        entity.Opus = NormalizeOptional(track.Opus);
        entity.Title = track.Title.Trim();
        entity.Conductor = NormalizeOptional(track.Conductor);
        entity.Orchestra = NormalizeOptional(track.Orchestra);
        entity.PerformedBy = NormalizeOptional(track.PerformedBy);
        entity.NotesMarkdown = track.NotesMarkdown;

        await dbContext.SaveChangesAsync(cancellationToken);
        return entity;
    }

    public async Task UpdateDiscAsync(
        Disc disc,
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        var entity = await dbContext.Discs
            .Include(candidate => candidate.Tracks)
            .SingleOrDefaultAsync(candidate => candidate.Id == disc.Id, cancellationToken);

        if (entity is null)
        {
            throw new InvalidOperationException("The selected disc no longer exists.");
        }

        NormalizeDisc(disc);
        var discIndexChanged = entity.DiscIndex != disc.DiscIndex;
        ApplyDiscMetadata(entity, disc);
        await DiscIndexAllocator.EnsureNextDiscIndexAtLeastAsync(dbContext, disc.DiscIndex + 1, cancellationToken);

        foreach (var sourceTrack in disc.Tracks)
        {
            var track = entity.Tracks.SingleOrDefault(candidate => candidate.Id == sourceTrack.Id);

            if (track is null)
            {
                continue;
            }

            NormalizeTrack(sourceTrack);
            track.Genre = sourceTrack.Genre;
            track.Composer = sourceTrack.Composer;
            track.Opus = sourceTrack.Opus;
            track.Title = sourceTrack.Title;
            track.Conductor = sourceTrack.Conductor;
            track.Orchestra = sourceTrack.Orchestra;
            track.PerformedBy = sourceTrack.PerformedBy;
            track.NotesMarkdown = sourceTrack.NotesMarkdown;
        }

        if (discIndexChanged)
        {
            await MarkDiscLocationsStaleAsync(dbContext, [entity.Id], cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await RefreshLocationSnapshotAsync(cancellationToken);
    }

    public async Task<IReadOnlyCollection<SavedTrackIdentity>> UpdateDiscsAndTracksAsync(
        IReadOnlyCollection<Disc> discsToUpdate,
        IReadOnlyCollection<Track> tracks,
        Disc? discToCreate,
        CancellationToken cancellationToken = default)
    {
        if (discsToUpdate.Count == 0 && tracks.Count == 0 && discToCreate is null)
        {
            return Array.Empty<SavedTrackIdentity>();
        }

        foreach (var disc in discsToUpdate)
        {
            NormalizeDiscMetadata(disc);
        }

        if (discToCreate is not null)
        {
            NormalizeDiscMetadata(discToCreate);
        }

        var discSnapshots = discsToUpdate.Select(CatalogEntityCloner.CloneDisc).ToArray();
        var trackSnapshots = tracks.Select(CatalogEntityCloner.CloneTrack).ToArray();
        var newDiscSnapshot = discToCreate is null ? null : CatalogEntityCloner.CloneDisc(discToCreate);

        var result = await DbContextRetryExecutor.ExecuteAsync(
            dbContextFactory,
            async dbContext =>
            {
                await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
                var savedIdentities = new List<SavedTrackIdentity>();
                var newDiscId = default(int?);
                var changedDiscIndexIds = new HashSet<int>();

                if (newDiscSnapshot is not null)
                {
                    var newDisc = await dbContext.Discs.SingleOrDefaultAsync(
                        disc => disc.DiscIndex == newDiscSnapshot.DiscIndex,
                        cancellationToken);

                    if (newDisc is null)
                    {
                        newDisc = CatalogEntityCloner.CloneDisc(newDiscSnapshot);
                        newDisc.Id = 0;
                        await dbContext.Discs.AddAsync(newDisc, cancellationToken);
                        await DiscIndexAllocator.EnsureNextDiscIndexAtLeastAsync(
                            dbContext,
                            newDisc.DiscIndex + 1,
                            cancellationToken);
                        await dbContext.SaveChangesAsync(cancellationToken);
                    }
                    else if (!HasSameDiscMetadata(newDisc, newDiscSnapshot))
                    {
                        throw new InvalidOperationException(
                            $"Disc index {newDiscSnapshot.DiscIndex} is already in use.");
                    }

                    newDiscId = newDisc.Id;
                }

                foreach (var sourceDisc in discSnapshots)
                {
                    var entity = await dbContext.Discs.SingleOrDefaultAsync(
                        disc => disc.Id == sourceDisc.Id,
                        cancellationToken);

                    if (entity is null)
                    {
                        throw new InvalidOperationException("One or more selected discs no longer exist.");
                    }

                    if (entity.DiscIndex != sourceDisc.DiscIndex)
                    {
                        changedDiscIndexIds.Add(entity.Id);
                    }

                    ApplyDiscMetadata(entity, sourceDisc);
                }

                var trackIds = trackSnapshots.Select(track => track.Id).ToArray();
                var entities = await dbContext.Tracks
                    .Where(track => trackIds.Contains(track.Id))
                    .ToDictionaryAsync(track => track.Id, cancellationToken);
                var nextTrackIndexesByDiscId = new Dictionary<int, int>();
                var movedTrackIdsBySourceDiscId = new Dictionary<int, List<int>>();

                foreach (var sourceTrack in trackSnapshots)
                {
                    if (!entities.TryGetValue(sourceTrack.Id, out var entity))
                    {
                        throw new InvalidOperationException("One or more selected tracks no longer exist.");
                    }

                    var targetDiscId = sourceTrack.DiscId == 0 && newDiscId.HasValue
                        ? newDiscId.Value
                        : sourceTrack.DiscId;

                    if (entity.DiscId != targetDiscId)
                    {
                        if (!movedTrackIdsBySourceDiscId.TryGetValue(entity.DiscId, out var movedTrackIds))
                        {
                            movedTrackIds = new List<int>();
                            movedTrackIdsBySourceDiscId.Add(entity.DiscId, movedTrackIds);
                        }

                        movedTrackIds.Add(entity.Id);
                        entity.TrackIndex = await GetNextTrackIndexAsync(
                            dbContext,
                            targetDiscId,
                            nextTrackIndexesByDiscId,
                            cancellationToken);
                    }

                    entity.DiscId = targetDiscId;
                    entity.Genre = sourceTrack.Genre;
                    entity.Composer = sourceTrack.Composer.Trim();
                    entity.Opus = NormalizeOptional(sourceTrack.Opus);
                    entity.Title = sourceTrack.Title.Trim();
                    entity.Conductor = NormalizeOptional(sourceTrack.Conductor);
                    entity.Orchestra = NormalizeOptional(sourceTrack.Orchestra);
                    entity.PerformedBy = NormalizeOptional(sourceTrack.PerformedBy);
                    entity.NotesMarkdown = sourceTrack.NotesMarkdown;
                    savedIdentities.Add(new SavedTrackIdentity(entity.DiscId, entity.Id));
                }

                foreach (var (sourceDiscId, movedTrackIds) in movedTrackIdsBySourceDiscId)
                {
                    var hasRemainingTracks = await dbContext.Tracks
                        .AsNoTracking()
                        .AnyAsync(
                            track => track.DiscId == sourceDiscId && !movedTrackIds.Contains(track.Id),
                            cancellationToken);

                    if (hasRemainingTracks)
                    {
                        continue;
                    }

                    var emptySourceDisc = await dbContext.Discs.SingleOrDefaultAsync(
                        disc => disc.Id == sourceDiscId,
                        cancellationToken);

                    if (emptySourceDisc is not null)
                    {
                        await MarkDiscLocationsStaleAsync(
                            dbContext,
                            [sourceDiscId],
                            cancellationToken);
                        dbContext.Discs.Remove(emptySourceDisc);
                    }
                }

                await MarkTrackLocationsStaleAsync(
                    dbContext,
                    movedTrackIdsBySourceDiscId.Values.SelectMany(ids => ids),
                    cancellationToken);
                await MarkDiscLocationsStaleAsync(
                    dbContext,
                    changedDiscIndexIds,
                    cancellationToken);

                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return (IReadOnlyCollection<SavedTrackIdentity>)savedIdentities.ToArray();
            },
            cancellationToken);
        await RefreshLocationSnapshotAsync(cancellationToken);
        return result;
    }

    private static async Task<Disc[]?> TryLoadCommittedAddRangeAsync(
        MusicLibraryDbContext dbContext,
        IReadOnlyCollection<Disc> expectedDiscs,
        CancellationToken cancellationToken)
    {
        var discIndexes = expectedDiscs.Select(disc => disc.DiscIndex).ToArray();
        var persistedDiscs = await dbContext.Discs
            .AsNoTracking()
            .Include(disc => disc.Tracks)
            .Where(disc => discIndexes.Contains(disc.DiscIndex))
            .ToArrayAsync(cancellationToken);

        if (persistedDiscs.Length == 0)
        {
            return null;
        }

        if (persistedDiscs.Length != expectedDiscs.Count
            || expectedDiscs.Any(expected => !persistedDiscs.Any(
                persisted => HasSameCatalogContent(persisted, expected))))
        {
            throw new InvalidOperationException("One or more imported disc indexes are already in use.");
        }

        return persistedDiscs;
    }

    private static bool HasSameCatalogContent(Disc persisted, Disc expected)
    {
        if (persisted.DiscIndex != expected.DiscIndex
            || !HasSameDiscMetadata(persisted, expected)
            || persisted.Tracks.Count != expected.Tracks.Count)
        {
            return false;
        }

        return expected.Tracks.All(expectedTrack => persisted.Tracks.Any(
            persistedTrack => HasSameTrackContent(persistedTrack, expectedTrack)));
    }

    private static bool HasSameDiscMetadata(Disc left, Disc right)
    {
        return left.DiscIndex == right.DiscIndex
            && left.Media == right.Media
            && left.Title == right.Title
            && left.Label == right.Label
            && left.FiledUnder == right.FiledUnder
            && left.FileFormat == right.FileFormat
            && left.FileSampleRate == right.FileSampleRate
            && left.FileBitDepth == right.FileBitDepth
            && left.FileCodec == right.FileCodec
            && left.FileBitRate == right.FileBitRate
            && left.Quality == right.Quality
            && left.NotesMarkdown == right.NotesMarkdown;
    }

    private static bool HasSameTrackContent(Track left, Track right)
    {
        return left.TrackIndex == right.TrackIndex
            && left.Genre == right.Genre
            && left.Composer == right.Composer
            && left.Opus == right.Opus
            && left.Title == right.Title
            && left.Conductor == right.Conductor
            && left.Orchestra == right.Orchestra
            && left.PerformedBy == right.PerformedBy
            && left.NotesMarkdown == right.NotesMarkdown;
    }

    private static void ApplyPersistedIdentities(
        IReadOnlyCollection<Disc> targets,
        IReadOnlyCollection<Disc> persistedDiscs)
    {
        foreach (var targetDisc in targets)
        {
            var persistedDisc = persistedDiscs.Single(disc => disc.DiscIndex == targetDisc.DiscIndex);
            targetDisc.Id = persistedDisc.Id;
            targetDisc.LastModified = persistedDisc.LastModified;

            foreach (var targetTrack in targetDisc.Tracks)
            {
                var persistedTrack = persistedDisc.Tracks.Single(
                    track => track.TrackIndex == targetTrack.TrackIndex);
                targetTrack.Id = persistedTrack.Id;
                targetTrack.DiscId = persistedDisc.Id;
                targetTrack.LastModified = persistedTrack.LastModified;
            }
        }
    }

    private static void ApplyDiscMetadata(Disc target, Disc source)
    {
        target.DiscIndex = source.DiscIndex;
        target.Media = source.Media;
        target.Title = source.Title;
        target.Label = source.Label;
        target.FiledUnder = source.FiledUnder;
        target.FileFormat = source.FileFormat;
        target.FileSampleRate = source.FileSampleRate;
        target.FileBitDepth = source.FileBitDepth;
        target.FileCodec = source.FileCodec;
        target.FileBitRate = source.FileBitRate;
        target.Quality = source.Quality;
        target.NotesMarkdown = source.NotesMarkdown;
    }

    private static void NormalizeDiscMetadata(Disc disc)
    {
        disc.Title = disc.Title.Trim();
        disc.Label = disc.Label.Trim();
        disc.FiledUnder = NormalizeOptional(disc.FiledUnder);
        NormalizeFileMetadata(disc);
    }

    private static string? NormalizeOptional(string? value)
    {
        var trimmedValue = value?.Trim();
        return string.IsNullOrWhiteSpace(trimmedValue) ? null : trimmedValue;
    }

    private static void NormalizeDisc(Disc disc)
    {
        disc.Title = disc.Title.Trim();
        disc.Label = disc.Label.Trim();
        disc.FiledUnder = NormalizeOptional(disc.FiledUnder);
        NormalizeFileMetadata(disc);

        foreach (var track in disc.Tracks)
        {
            NormalizeTrack(track);
        }
    }

    private static void NormalizeTrack(Track track)
    {
        track.Composer = track.Composer.Trim();
        track.Opus = NormalizeOptional(track.Opus);
        track.Title = track.Title.Trim();
        track.Conductor = NormalizeOptional(track.Conductor);
        track.Orchestra = NormalizeOptional(track.Orchestra);
        track.PerformedBy = NormalizeOptional(track.PerformedBy);
    }

    private static void NormalizeFileMetadata(Disc disc)
    {
        disc.FileSampleRate = NormalizeOptional(disc.FileSampleRate);
        disc.FileBitDepth = NormalizeOptional(disc.FileBitDepth);
        disc.FileCodec = NormalizeOptional(disc.FileCodec);
        disc.FileBitRate = NormalizeOptional(disc.FileBitRate);

        DiscMediaMetadataRules.NormalizeFileMetadata(
            disc,
            defaultUnknownFileFormatToLossless: true);
    }

    private static IQueryable<Disc> ApplyGenreFilter(
        IQueryable<Disc> query,
        string? genreFilter)
    {
        if (!string.IsNullOrWhiteSpace(genreFilter)
            && EnumDisplay.TryParseTrackGenre(genreFilter, out var parsedGenreFilter))
        {
            query = query.Where(disc => disc.Tracks.Any(track => track.Genre == parsedGenreFilter));
        }

        return query;
    }

    private static void AssignMissingTrackIndexes(IEnumerable<Disc> discs)
    {
        foreach (var disc in discs)
        {
            AssignMissingTrackIndexes(disc);
        }
    }

    private static void AssignMissingTrackIndexes(Disc disc)
    {
        var nextTrackIndex = disc.Tracks
            .Where(track => track.TrackIndex > 0)
            .Select(track => track.TrackIndex)
            .DefaultIfEmpty(0)
            .Max() + 1;

        foreach (var track in disc.Tracks.Where(track => track.TrackIndex <= 0))
        {
            track.TrackIndex = nextTrackIndex++;
        }
    }

    private static async Task MarkTrackLocationsStaleAsync(
        MusicLibraryDbContext dbContext,
        IEnumerable<int> trackIds,
        CancellationToken cancellationToken)
    {
        var ids = trackIds.Distinct().ToArray();
        if (ids.Length == 0)
        {
            return;
        }

        var locations = await dbContext.TrackFileLocations
            .Where(location => location.TrackId.HasValue && ids.Contains(location.TrackId.Value))
            .ToArrayAsync(cancellationToken);

        foreach (var location in locations)
        {
            location.Status = AudioLocationStatus.Stale;
            location.IsPreferred = false;
        }
    }

    private static async Task MarkDiscLocationsStaleAsync(
        MusicLibraryDbContext dbContext,
        IEnumerable<int> discIds,
        CancellationToken cancellationToken)
    {
        var ids = discIds.Distinct().ToArray();
        if (ids.Length == 0)
        {
            return;
        }

        var discLocations = await dbContext.DiscFileLocations
            .Where(location => location.DiscId.HasValue && ids.Contains(location.DiscId.Value))
            .ToArrayAsync(cancellationToken);
        var trackLocations = await dbContext.TrackFileLocations
            .Where(location => location.Track != null && ids.Contains(location.Track.DiscId))
            .ToArrayAsync(cancellationToken);

        foreach (var location in discLocations)
        {
            location.Status = AudioLocationStatus.Stale;
        }

        foreach (var location in trackLocations)
        {
            location.Status = AudioLocationStatus.Stale;
            location.IsPreferred = false;
        }
    }

    private Task RefreshLocationSnapshotAsync(CancellationToken cancellationToken)
    {
        return audioLocationSnapshot?.RefreshAsync(cancellationToken) ?? Task.CompletedTask;
    }

    private static async Task<int> GetNextTrackIndexAsync(
        MusicLibraryDbContext dbContext,
        int discId,
        CancellationToken cancellationToken)
    {
        return await GetNextTrackIndexAsync(
            dbContext,
            discId,
            new Dictionary<int, int>(),
            cancellationToken);
    }

    private static async Task<int> GetNextTrackIndexAsync(
        MusicLibraryDbContext dbContext,
        int discId,
        Dictionary<int, int> nextTrackIndexesByDiscId,
        CancellationToken cancellationToken)
    {
        if (nextTrackIndexesByDiscId.TryGetValue(discId, out var nextTrackIndex))
        {
            nextTrackIndexesByDiscId[discId] = nextTrackIndex + 1;
            return nextTrackIndex;
        }

        var highestTrackIndex = await dbContext.Tracks
            .Where(track => track.DiscId == discId)
            .Select(track => (int?)track.TrackIndex)
            .MaxAsync(cancellationToken);

        nextTrackIndex = highestTrackIndex.GetValueOrDefault() + 1;
        nextTrackIndexesByDiscId[discId] = nextTrackIndex + 1;
        return nextTrackIndex;
    }

}
