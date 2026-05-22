using Microsoft.EntityFrameworkCore;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Models;
using MusicLibrary.Domain.Entities;
using MusicLibrary.Domain.Enums;
using System.Data;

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

            await dbContext.Discs.AddRangeAsync(discList, cancellationToken);
            await SetNextDiscIndexAsync(dbContext, GetNextDiscIndexAfter(discList), cancellationToken);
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
                await dbContext.Discs.AddRangeAsync(discList, cancellationToken);
            }

            await SetNextDiscIndexAsync(dbContext, GetNextDiscIndexAfter(discList), cancellationToken);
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
        var hasGenreFilter = Enum.TryParse<TrackGenre>(genreFilter, ignoreCase: true, out var parsedGenreFilter);

        if (hasGenreFilter)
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

    public async Task<int> GetNextDiscIndexAsync(CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var executionStrategy = dbContext.Database.CreateExecutionStrategy();
        var nextDiscIndex = 0;

        await executionStrategy.ExecuteAsync(async () =>
        {
            await using var transaction = await dbContext.Database.BeginTransactionAsync(
                IsolationLevel.Serializable,
                cancellationToken);

            var catalogState = await GetOrCreateCatalogStateAsync(dbContext, cancellationToken);
            nextDiscIndex = catalogState.NextDiscIndex;
            catalogState.NextDiscIndex++;
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });

        return nextDiscIndex;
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
        await dbContext.Discs.AddAsync(disc, cancellationToken);
        await EnsureNextDiscIndexAtLeastAsync(dbContext, disc.DiscIndex + 1, cancellationToken);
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
        entity.FiledUnder = NormalizeOptional(track.FiledUnder);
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
        entity.DiscIndex = disc.DiscIndex;
        entity.Title = disc.Title;
        entity.Label = disc.Label;
        entity.Quality = disc.Quality;
        entity.NotesMarkdown = disc.NotesMarkdown;
        await EnsureNextDiscIndexAtLeastAsync(dbContext, disc.DiscIndex + 1, cancellationToken);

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
            track.FiledUnder = sourceTrack.FiledUnder;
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
                    Title = discToCreate.Title,
                    Label = discToCreate.Label,
                    Quality = discToCreate.Quality,
                    NotesMarkdown = discToCreate.NotesMarkdown
                };

                NormalizeDiscMetadata(newDisc);
                await dbContext.Discs.AddAsync(newDisc, cancellationToken);
                await EnsureNextDiscIndexAtLeastAsync(dbContext, newDisc.DiscIndex + 1, cancellationToken);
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
                entity.Title = sourceDisc.Title;
                entity.Label = sourceDisc.Label;
                entity.Quality = sourceDisc.Quality;
                entity.NotesMarkdown = sourceDisc.NotesMarkdown;
            }

            var trackIds = tracks.Select(track => track.Id).ToArray();
            var entities = await dbContext.Tracks
                .Where(track => trackIds.Contains(track.Id))
                .ToDictionaryAsync(track => track.Id, cancellationToken);

            foreach (var sourceTrack in tracks)
            {
                if (!entities.TryGetValue(sourceTrack.Id, out var entity))
                {
                    throw new InvalidOperationException("One or more selected tracks no longer exist.");
                }

                entity.DiscId = sourceTrack.DiscId == 0 && newDiscId.HasValue
                    ? newDiscId.Value
                    : sourceTrack.DiscId;
                entity.Genre = sourceTrack.Genre;
                entity.Composer = sourceTrack.Composer.Trim();
                entity.Opus = NormalizeOptional(sourceTrack.Opus);
                entity.Title = sourceTrack.Title.Trim();
                entity.Conductor = NormalizeOptional(sourceTrack.Conductor);
                entity.Orchestra = NormalizeOptional(sourceTrack.Orchestra);
                entity.FiledUnder = NormalizeOptional(sourceTrack.FiledUnder);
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

    private static void NormalizeDiscMetadata(Disc disc)
    {
        disc.Title = disc.Title.Trim();
        disc.Label = disc.Label.Trim();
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
        track.FiledUnder = NormalizeOptional(track.FiledUnder);
        track.PerformedBy = NormalizeOptional(track.PerformedBy);
    }

    private static IQueryable<Disc> ApplyGenreFilter(
        IQueryable<Disc> query,
        string? genreFilter)
    {
        var hasGenreFilter = Enum.TryParse<TrackGenre>(genreFilter, ignoreCase: true, out var parsedGenreFilter);

        if (hasGenreFilter)
        {
            query = query.Where(disc => disc.Tracks.Any(track => track.Genre == parsedGenreFilter));
        }

        return query;
    }

    private static int GetNextDiscIndexAfter(IReadOnlyCollection<Disc> discs)
    {
        return discs.Count == 0
            ? 1
            : discs.Max(disc => disc.DiscIndex) + 1;
    }

    private static async Task<CatalogState> GetOrCreateCatalogStateAsync(
        MusicLibraryDbContext dbContext,
        CancellationToken cancellationToken)
    {
        var catalogState = await dbContext.CatalogStates
            .SingleOrDefaultAsync(state => state.Id == 1, cancellationToken);

        if (catalogState is not null)
        {
            return catalogState;
        }

        var highestDiscIndex = await dbContext.Discs
            .Select(disc => (int?)disc.DiscIndex)
            .MaxAsync(cancellationToken);
        catalogState = new CatalogState
        {
            Id = 1,
            NextDiscIndex = (highestDiscIndex ?? 0) + 1
        };
        await dbContext.CatalogStates.AddAsync(catalogState, cancellationToken);
        return catalogState;
    }

    private static async Task SetNextDiscIndexAsync(
        MusicLibraryDbContext dbContext,
        int nextDiscIndex,
        CancellationToken cancellationToken)
    {
        var catalogState = await dbContext.CatalogStates
            .SingleOrDefaultAsync(state => state.Id == 1, cancellationToken);

        if (catalogState is null)
        {
            await dbContext.CatalogStates.AddAsync(
                new CatalogState
                {
                    Id = 1,
                    NextDiscIndex = nextDiscIndex
                },
                cancellationToken);
            return;
        }

        catalogState.NextDiscIndex = nextDiscIndex;
    }

    private static async Task EnsureNextDiscIndexAtLeastAsync(
        MusicLibraryDbContext dbContext,
        int minimumNextDiscIndex,
        CancellationToken cancellationToken)
    {
        var catalogState = await GetOrCreateCatalogStateAsync(dbContext, cancellationToken);

        if (catalogState.NextDiscIndex < minimumNextDiscIndex)
        {
            catalogState.NextDiscIndex = minimumNextDiscIndex;
        }
    }
}
