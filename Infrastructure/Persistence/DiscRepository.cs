using Microsoft.EntityFrameworkCore;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Domain.Entities;
using MusicLibrary.Domain.Enums;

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
        await dbContext.Discs.AddRangeAsync(discList, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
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
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        });
    }

    public async Task<IReadOnlyCollection<Disc>> GetDiscsWithTracksAsync(
        string? searchText,
        string? genreFilter,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(searchText) && string.IsNullOrWhiteSpace(genreFilter))
        {
            return await GetAllDiscsWithTracksAsync(cancellationToken);
        }

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = ApplyFilters(dbContext.Discs.AsNoTracking(), searchText, genreFilter);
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

        entity.DiscIndex = disc.DiscIndex;
        entity.Title = disc.Title.Trim();
        entity.Label = disc.Label.Trim();
        entity.Quality = disc.Quality;
        entity.NotesMarkdown = disc.NotesMarkdown;

        foreach (var sourceTrack in disc.Tracks)
        {
            var track = entity.Tracks.SingleOrDefault(candidate => candidate.Id == sourceTrack.Id);

            if (track is null)
            {
                continue;
            }

            track.Genre = sourceTrack.Genre;
            track.Composer = sourceTrack.Composer.Trim();
            track.Opus = NormalizeOptional(sourceTrack.Opus);
            track.Title = sourceTrack.Title.Trim();
            track.Conductor = NormalizeOptional(sourceTrack.Conductor);
            track.Orchestra = NormalizeOptional(sourceTrack.Orchestra);
            track.Artist = NormalizeOptional(sourceTrack.Artist);
            track.FiledUnder = NormalizeOptional(sourceTrack.FiledUnder);
            track.PerformedBy = NormalizeOptional(sourceTrack.PerformedBy);
            track.NotesMarkdown = sourceTrack.NotesMarkdown;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static string? NormalizeOptional(string? value)
    {
        var trimmedValue = value?.Trim();
        return string.IsNullOrWhiteSpace(trimmedValue) ? null : trimmedValue;
    }

    private static IQueryable<Disc> ApplyFilters(
        IQueryable<Disc> query,
        string? searchText,
        string? genreFilter)
    {
        var trimmedSearchText = searchText?.Trim();
        var hasGenreFilter = Enum.TryParse<TrackGenre>(genreFilter, ignoreCase: true, out var parsedGenreFilter);

        if (hasGenreFilter)
        {
            query = query.Where(disc => disc.Tracks.Any(track => track.Genre == parsedGenreFilter));
        }

        if (!string.IsNullOrWhiteSpace(trimmedSearchText))
        {
            query = query.Where(disc =>
                disc.DiscIndex.ToString().Contains(trimmedSearchText)
                || EF.Functions.Collate(disc.Title, MusicLibraryDbContext.CaseInsensitiveCollation).Contains(trimmedSearchText)
                || EF.Functions.Collate(disc.Label, MusicLibraryDbContext.CaseInsensitiveCollation).Contains(trimmedSearchText)
                || disc.Tracks.Any(track =>
                    EF.Functions.Collate(track.Title, MusicLibraryDbContext.CaseInsensitiveCollation).Contains(trimmedSearchText)
                    || EF.Functions.Collate(track.Composer, MusicLibraryDbContext.CaseInsensitiveCollation).Contains(trimmedSearchText)
                    || (track.Artist != null
                        && EF.Functions.Collate(track.Artist, MusicLibraryDbContext.CaseInsensitiveCollation).Contains(trimmedSearchText))
                    || (track.FiledUnder != null
                        && EF.Functions.Collate(track.FiledUnder, MusicLibraryDbContext.CaseInsensitiveCollation).Contains(trimmedSearchText))
                    || (track.PerformedBy != null
                        && EF.Functions.Collate(track.PerformedBy, MusicLibraryDbContext.CaseInsensitiveCollation).Contains(trimmedSearchText))));
        }

        return query;
    }

}
