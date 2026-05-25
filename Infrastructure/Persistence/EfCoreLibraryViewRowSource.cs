using Microsoft.EntityFrameworkCore;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Models;
using MusicLibrary.Application.Services;
using MusicLibrary.Domain.Enums;
using System.Runtime.CompilerServices;

namespace MusicLibrary.Infrastructure.Persistence;

public sealed class EfCoreLibraryViewRowSource : ILibraryViewRowSource
{
    private readonly IDbContextFactory<MusicLibraryDbContext> dbContextFactory;

    public EfCoreLibraryViewRowSource(IDbContextFactory<MusicLibraryDbContext> dbContextFactory)
    {
        this.dbContextFactory = dbContextFactory;
    }

    public async Task<IReadOnlyCollection<CatalogTrackRow>> GetPreviewTrackRowsAsync(
        LibraryPreviewRowShape rowShape,
        LibraryViewMode viewMode,
        string viewName,
        string? genreFilter,
        int itemCount,
        CancellationToken cancellationToken = default)
    {
        if (itemCount <= 0)
        {
            return Array.Empty<CatalogTrackRow>();
        }

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        return rowShape switch
        {
            LibraryPreviewRowShape.ModernDiscRows => await GetModernPreviewTrackRowsAsync(
                    dbContext,
                    viewMode,
                    genreFilter,
                    itemCount,
                    cancellationToken)
                .ConfigureAwait(false),
            LibraryPreviewRowShape.IndexDiscTrackRows => await GetIndexPreviewTrackRowsAsync(
                    dbContext,
                    genreFilter,
                    itemCount,
                    cancellationToken)
                .ConfigureAwait(false),
            _ => await GetOrderedPreviewTrackRowsAsync(
                    dbContext,
                    viewMode,
                    viewName,
                    genreFilter,
                    itemCount,
                    cancellationToken)
                .ConfigureAwait(false)
        };
    }

    public async IAsyncEnumerable<CatalogTrackRow> StreamIndexTrackRowsAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query =
            from track in dbContext.Tracks.AsNoTracking()
            join disc in dbContext.Discs.AsNoTracking() on track.DiscId equals disc.Id
            orderby disc.DiscIndex, track.TrackIndex, track.Id
            select new CatalogTrackRow(
                disc.Id,
                track.Id,
                track.TrackIndex,
                disc.DiscIndex,
                disc.Title,
                track.Composer,
                track.Opus,
                track.Title,
                track.Conductor,
                track.Orchestra,
                track.PerformedBy,
                track.Genre);

        await foreach (var row in query
            .AsAsyncEnumerable()
            .WithCancellation(cancellationToken)
            .ConfigureAwait(false))
        {
            yield return row;
        }
    }

    private static async Task<IReadOnlyCollection<CatalogTrackRow>> GetIndexPreviewTrackRowsAsync(
        MusicLibraryDbContext dbContext,
        string? genreFilter,
        int discCount,
        CancellationToken cancellationToken)
    {
        var parsedGenre = TryParseGenreFilter(genreFilter);
        var discQuery = dbContext.Discs.AsNoTracking();

        if (parsedGenre is not null)
        {
            discQuery = discQuery.Where(disc => disc.Tracks.Any(track => track.Genre == parsedGenre));
        }

        var discIds = await discQuery
            .OrderBy(disc => disc.DiscIndex)
            .ThenBy(disc => disc.Id)
            .Take(discCount)
            .Select(disc => disc.Id)
            .ToArrayAsync(cancellationToken)
            .ConfigureAwait(false);

        if (discIds.Length == 0)
        {
            return Array.Empty<CatalogTrackRow>();
        }

        var rows =
            from track in dbContext.Tracks.AsNoTracking()
            join disc in dbContext.Discs.AsNoTracking() on track.DiscId equals disc.Id
            where discIds.Contains(disc.Id)
            select new { Track = track, Disc = disc };

        if (parsedGenre is not null)
        {
            rows = rows.Where(row => row.Track.Genre == parsedGenre);
        }

        return await rows
            .OrderBy(row => row.Disc.DiscIndex)
            .ThenBy(row => row.Track.TrackIndex)
            .ThenBy(row => row.Track.Id)
            .Select(row => new CatalogTrackRow(
                row.Disc.Id,
                row.Track.Id,
                row.Track.TrackIndex,
                row.Disc.DiscIndex,
                row.Disc.Title,
                row.Track.Composer,
                row.Track.Opus,
                row.Track.Title,
                row.Track.Conductor,
                row.Track.Orchestra,
                row.Track.PerformedBy,
                row.Track.Genre))
            .ToArrayAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task<IReadOnlyCollection<CatalogTrackRow>> GetModernPreviewTrackRowsAsync(
        MusicLibraryDbContext dbContext,
        LibraryViewMode viewMode,
        string? genreFilter,
        int itemCount,
        CancellationToken cancellationToken)
    {
        var parsedGenre = TryParseGenreFilter(genreFilter);

        if (parsedGenre is null)
        {
            return Array.Empty<CatalogTrackRow>();
        }

        var rows = await (
                from track in dbContext.Tracks.AsNoTracking()
                join disc in dbContext.Discs.AsNoTracking() on track.DiscId equals disc.Id
                where track.Genre == parsedGenre
                orderby disc.DiscIndex, track.TrackIndex, track.Id
                select new CatalogTrackRow(
                    disc.Id,
                    track.Id,
                    track.TrackIndex,
                    disc.DiscIndex,
                    disc.Title,
                    track.Composer,
                    track.Opus,
                    track.Title,
                    track.Conductor,
                    track.Orchestra,
                    track.PerformedBy,
                    track.Genre))
            .ToArrayAsync(cancellationToken)
            .ConfigureAwait(false);

        var representativeRows = rows
            .GroupBy(row => row.DiscId)
            .Select(group => group.First());

        representativeRows = viewMode == LibraryViewMode.ByPerformer
            ? representativeRows
                .OrderBy(row => row.PerformedBy)
                .ThenBy(row => row.DiscIndex)
            : representativeRows
                .OrderBy(row => row.DiscIndex);

        return representativeRows
            .Take(itemCount)
            .ToArray();
    }

    private static async Task<IReadOnlyCollection<CatalogTrackRow>> GetOrderedPreviewTrackRowsAsync(
        MusicLibraryDbContext dbContext,
        LibraryViewMode viewMode,
        string viewName,
        string? genreFilter,
        int itemCount,
        CancellationToken cancellationToken)
    {
        var parsedGenre = TryParseGenreFilter(genreFilter);
        var rows =
            from track in dbContext.Tracks.AsNoTracking()
            join disc in dbContext.Discs.AsNoTracking() on track.DiscId equals disc.Id
            select new { Track = track, Disc = disc };

        if (parsedGenre is not null)
        {
            rows = rows.Where(row => row.Track.Genre == parsedGenre);
        }

        rows = viewMode switch
        {
            LibraryViewMode.ByPerformer => rows.Where(row => row.Track.PerformedBy != null && row.Track.PerformedBy != ""),
            LibraryViewMode.ByConductor => rows.Where(row => row.Track.Conductor != null && row.Track.Conductor != ""),
            LibraryViewMode.ByOrchestra => rows.Where(row => row.Track.Orchestra != null && row.Track.Orchestra != ""),
            LibraryViewMode.ByComposer or LibraryViewMode.ByComposerTitle => rows.Where(row => row.Track.Composer != ""),
            LibraryViewMode.ByInstrument => rows.Where(row => row.Track.PerformedBy != null && row.Track.PerformedBy != ""),
            _ => rows
        };

        var orderedRows = viewMode switch
        {
            LibraryViewMode.ByPerformer => rows
                .OrderBy(row => row.Track.PerformedBy)
                .ThenBy(row => row.Track.Composer)
                .ThenBy(row => row.Disc.DiscIndex),
            LibraryViewMode.ByConductor => rows
                .OrderBy(row => row.Track.Conductor)
                .ThenBy(row => row.Track.Composer)
                .ThenBy(row => row.Disc.DiscIndex),
            LibraryViewMode.ByOrchestra => rows
                .OrderBy(row => row.Track.Orchestra)
                .ThenBy(row => row.Track.Composer)
                .ThenBy(row => row.Disc.DiscIndex),
            LibraryViewMode.ByComposerTitle => rows
                .OrderBy(row => row.Track.Composer)
                .ThenBy(row => row.Track.Title)
                .ThenBy(row => row.Track.Opus)
                .ThenBy(row => row.Disc.DiscIndex),
            LibraryViewMode.ByComposer when viewName == "composer - opus" => rows
                .OrderBy(row => row.Track.Composer)
                .ThenBy(row => row.Track.Opus)
                .ThenBy(row => row.Track.Title)
                .ThenBy(row => row.Disc.DiscIndex),
            LibraryViewMode.ByComposer when viewName == "composer - disc title" => rows
                .OrderBy(row => row.Track.Composer)
                .ThenBy(row => row.Disc.Title)
                .ThenBy(row => row.Disc.DiscIndex),
            LibraryViewMode.ByComposer => rows
                .OrderBy(row => row.Track.Composer)
                .ThenBy(row => row.Disc.DiscIndex),
            LibraryViewMode.ByDiscTitle => rows
                .OrderBy(row => row.Disc.Title)
                .ThenBy(row => row.Disc.Id),
            LibraryViewMode.ByMusicTitle => rows
                .OrderBy(row => row.Track.Title)
                .ThenBy(row => row.Disc.Title),
            LibraryViewMode.ByInstrument => rows
                .OrderBy(row => row.Track.PerformedBy)
                .ThenBy(row => row.Track.Composer)
                .ThenBy(row => row.Disc.DiscIndex),
            _ => rows
                .OrderBy(row => row.Disc.DiscIndex)
                .ThenBy(row => row.Track.TrackIndex)
                .ThenBy(row => row.Track.Id)
        };

        return await orderedRows
            .Take(itemCount)
            .Select(row => new CatalogTrackRow(
                row.Disc.Id,
                row.Track.Id,
                row.Track.TrackIndex,
                row.Disc.DiscIndex,
                row.Disc.Title,
                row.Track.Composer,
                row.Track.Opus,
                row.Track.Title,
                row.Track.Conductor,
                row.Track.Orchestra,
                row.Track.PerformedBy,
                row.Track.Genre))
            .ToArrayAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    private static TrackGenre? TryParseGenreFilter(string? genreFilter)
    {
        return !string.IsNullOrWhiteSpace(genreFilter)
            && EnumDisplay.TryParseTrackGenre(genreFilter, out var parsedGenre)
                ? parsedGenre
                : null;
    }
}
