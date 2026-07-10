using Microsoft.EntityFrameworkCore;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Models;
using MusicLibrary.Application.Services;
using MusicLibrary.Domain.Entities;

namespace MusicLibrary.Infrastructure.Persistence;

public sealed class DiscRepository : IDiscRepository
{
    private readonly IDbContextFactory<MusicLibraryDbContext> dbContextFactory;

    public DiscRepository(IDbContextFactory<MusicLibraryDbContext> dbContextFactory)
    {
        this.dbContextFactory = dbContextFactory;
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

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();

        await executionStrategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

            AssignMissingTrackIndexes(discList);
            await dbContext.Discs.AddRangeAsync(discList, cancellationToken);
            await DiscIndexAllocator.EnsureNextDiscIndexAtLeastAsync(
                dbContext,
                DiscIndexAllocator.GetNextDiscIndexAfter(discList),
                cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });
    }

    public async Task ReplaceAllAsync(IEnumerable<Disc> discs, CancellationToken cancellationToken = default)
    {
        var discList = discs.ToList();

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();

        await executionStrategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

            dbContext.Tracks.RemoveRange(dbContext.Tracks);
            dbContext.Discs.RemoveRange(dbContext.Discs);
            await dbContext.SaveChangesAsync(cancellationToken);

            if (discList.Count > 0)
            {
                AssignMissingTrackIndexes(discList);
                await dbContext.Discs.AddRangeAsync(discList, cancellationToken);
            }

            await DiscIndexAllocator.ResetNextDiscIndexAsync(
                dbContext,
                DiscIndexAllocator.GetNextDiscIndexAfter(discList),
                cancellationToken);
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });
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
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await DiscIndexAllocator.AllocateNextDiscIndexAsync(dbContext, cancellationToken);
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

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();

        await executionStrategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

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
        });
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
        ApplyDiscMetadata(entity, disc);
        await DiscIndexAllocator.EnsureNextDiscIndexAtLeastAsync(dbContext, disc.DiscIndex + 1, cancellationToken);

        track.Id = 0;
        track.DiscId = entity.Id;
        track.TrackIndex = await GetNextTrackIndexAsync(dbContext, entity.Id, cancellationToken);
        NormalizeTrack(track);
        await dbContext.Tracks.AddAsync(track, cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);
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

        await dbContext.SaveChangesAsync(cancellationToken);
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

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();
        IReadOnlyCollection<SavedTrackIdentity> identities = Array.Empty<SavedTrackIdentity>();

        await executionStrategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
            var savedIdentities = new List<SavedTrackIdentity>();
            var newDiscId = default(int?);

            if (discToCreate is not null)
            {
                var newDisc = new Disc
                {
                    DiscIndex = discToCreate.DiscIndex,
                    Media = discToCreate.Media,
                    Title = discToCreate.Title,
                    Label = discToCreate.Label,
                    FiledUnder = discToCreate.FiledUnder,
                    FileFormat = discToCreate.FileFormat,
                    FileSampleRate = discToCreate.FileSampleRate,
                    FileBitDepth = discToCreate.FileBitDepth,
                    FileCodec = discToCreate.FileCodec,
                    FileBitRate = discToCreate.FileBitRate,
                    Quality = discToCreate.Quality,
                    NotesMarkdown = discToCreate.NotesMarkdown
                };

                NormalizeDiscMetadata(newDisc);
                await dbContext.Discs.AddAsync(newDisc, cancellationToken);
                await DiscIndexAllocator.EnsureNextDiscIndexAtLeastAsync(
                    dbContext,
                    newDisc.DiscIndex + 1,
                    cancellationToken);
                await dbContext.SaveChangesAsync(cancellationToken);
                newDiscId = newDisc.Id;
            }

            foreach (var sourceDisc in discsToUpdate)
            {
                var entity = await dbContext.Discs.SingleOrDefaultAsync(
                    disc => disc.Id == sourceDisc.Id,
                    cancellationToken);

                if (entity is null)
                {
                    throw new InvalidOperationException("One or more selected discs no longer exist.");
                }

                NormalizeDiscMetadata(sourceDisc);
                entity.Media = sourceDisc.Media;
                entity.Title = sourceDisc.Title;
                entity.Label = sourceDisc.Label;
                entity.FiledUnder = sourceDisc.FiledUnder;
                entity.FileFormat = sourceDisc.FileFormat;
                entity.FileSampleRate = sourceDisc.FileSampleRate;
                entity.FileBitDepth = sourceDisc.FileBitDepth;
                entity.FileCodec = sourceDisc.FileCodec;
                entity.FileBitRate = sourceDisc.FileBitRate;
                entity.Quality = sourceDisc.Quality;
                entity.NotesMarkdown = sourceDisc.NotesMarkdown;
            }

            var trackIds = tracks.Select(track => track.Id).ToArray();
            var entities = await dbContext.Tracks
                .Where(track => trackIds.Contains(track.Id))
                .ToDictionaryAsync(track => track.Id, cancellationToken);
            var nextTrackIndexesByDiscId = new Dictionary<int, int>();

            foreach (var sourceTrack in tracks)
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

            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            identities = savedIdentities.ToArray();
        });

        return identities;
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
