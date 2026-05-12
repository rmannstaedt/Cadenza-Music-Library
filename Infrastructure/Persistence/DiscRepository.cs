using Microsoft.EntityFrameworkCore;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Models;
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

    public async Task<DiscEditorModel?> GetForEditingAsync(
        int discId,
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        var disc = await dbContext.Discs
            .AsNoTracking()
            .Include(candidate => candidate.Tracks)
            .SingleOrDefaultAsync(candidate => candidate.Id == discId, cancellationToken);

        if (disc is null)
        {
            return null;
        }

        var model = new DiscEditorModel
        {
            Id = disc.Id,
            DiscIndex = disc.DiscIndex,
            Title = disc.Title,
            Label = disc.Label,
            Quality = EnumDisplay.FromDiscQuality(disc.Quality),
            NotesMarkdown = disc.NotesMarkdown
        };

        foreach (var track in disc.Tracks.OrderBy(track => track.Id))
        {
            model.Tracks.Add(new TrackEditorModel
            {
                Id = track.Id,
                DiscId = track.DiscId,
                Genre = EnumDisplay.FromTrackGenre(track.Genre),
                Composer = track.Composer,
                Opus = track.Opus,
                Title = track.Title,
                Conductor = track.Conductor,
                Orchestra = track.Orchestra,
                Artist = track.Artist,
                FiledUnder = track.FiledUnder,
                PerformedBy = track.PerformedBy,
                NotesMarkdown = track.NotesMarkdown
            });
        }

        return model;
    }

    public async Task UpdateDiscAsync(
        DiscEditorModel disc,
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

        if (await dbContext.Discs.AnyAsync(
                candidate => candidate.Id != disc.Id && candidate.DiscIndex == disc.DiscIndex,
                cancellationToken))
        {
            throw new MusicLibraryValidationException(new[] { "Disc id must be unique." });
        }

        entity.DiscIndex = disc.DiscIndex;
        entity.Title = disc.Title.Trim();
        entity.Label = disc.Label.Trim();
        entity.Quality = EnumDisplay.ToDiscQuality(disc.Quality);
        entity.NotesMarkdown = disc.NotesMarkdown;

        foreach (var trackModel in disc.Tracks)
        {
            var track = entity.Tracks.SingleOrDefault(candidate => candidate.Id == trackModel.Id);

            if (track is null)
            {
                continue;
            }

            track.Genre = EnumDisplay.ToTrackGenre(trackModel.Genre);
            track.Composer = trackModel.Composer.Trim();
            track.Opus = NormalizeOptional(trackModel.Opus);
            track.Title = trackModel.Title.Trim();
            track.Conductor = NormalizeOptional(trackModel.Conductor);
            track.Orchestra = NormalizeOptional(trackModel.Orchestra);
            track.Artist = NormalizeOptional(trackModel.Artist);
            track.FiledUnder = NormalizeOptional(trackModel.FiledUnder);
            track.PerformedBy = NormalizeOptional(trackModel.PerformedBy);
            track.NotesMarkdown = trackModel.NotesMarkdown;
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
                || disc.Title.Contains(trimmedSearchText)
                || disc.Label.Contains(trimmedSearchText)
                || disc.Tracks.Any(track =>
                    track.Title.Contains(trimmedSearchText)
                    || track.Composer.Contains(trimmedSearchText)
                    || (track.Artist != null && track.Artist.Contains(trimmedSearchText))
                    || (track.FiledUnder != null && track.FiledUnder.Contains(trimmedSearchText))
                    || (track.PerformedBy != null && track.PerformedBy.Contains(trimmedSearchText))));
        }

        return query;
    }

}
