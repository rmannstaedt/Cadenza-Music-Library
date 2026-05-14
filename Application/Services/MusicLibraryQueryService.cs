using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Models;
using MusicLibrary.Domain.Entities;
using MusicLibrary.Domain.Enums;

namespace MusicLibrary.Application.Services;

public sealed class MusicLibraryQueryService : IMusicLibraryQueryService
{
    private readonly IDiscRepository discRepository;
    private readonly object catalogLock = new();
    private Task<IReadOnlyCollection<Disc>>? catalogLoadTask;

    public MusicLibraryQueryService(IDiscRepository discRepository)
    {
        this.discRepository = discRepository;
    }

    public async Task<IReadOnlyCollection<DiscSummary>> SearchDiscsAsync(
        string? searchText,
        LibraryViewMode viewMode,
        string? genreFilter,
        CancellationToken cancellationToken = default)
    {
        var discs = await GetDiscsForQueryAsync(searchText, genreFilter, cancellationToken);
        return LibraryViewProjector.BuildSummaries(discs, viewMode);
    }

    public async Task<IReadOnlyCollection<LibraryViewRow>> SearchRowsAsync(
        string? searchText,
        LibraryViewMode viewMode,
        string viewName,
        string? genreFilter,
        CancellationToken cancellationToken = default)
    {
        var discs = await GetDiscsForQueryAsync(searchText, genreFilter, cancellationToken);
        return LibraryViewProjector.BuildRows(discs, viewMode, viewName, genreFilter);
    }

    public async Task<IReadOnlyCollection<LibraryViewRow>> SearchPreviewRowsAsync(
        LibraryViewMode viewMode,
        string viewName,
        string? genreFilter,
        int discCount,
        CancellationToken cancellationToken = default)
    {
        var discs = await discRepository.GetPreviewDiscsWithTracksAsync(genreFilter, discCount, cancellationToken);
        return LibraryViewProjector.BuildRows(discs, viewMode, viewName, genreFilter);
    }

    public async IAsyncEnumerable<LibraryViewRow> StreamRowsAsync(
        string? searchText,
        LibraryViewMode viewMode,
        string viewName,
        string? genreFilter,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var discs = await GetDiscsForQueryAsync(searchText, genreFilter, cancellationToken);

        foreach (var row in LibraryViewProjector.EnumerateRows(discs, viewMode, viewName, genreFilter))
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return row;
        }
    }

    public async Task PreloadCatalogAsync(CancellationToken cancellationToken = default)
    {
        await GetCatalogLoadTask().WaitAsync(cancellationToken);
    }

    public void InvalidateCatalog()
    {
        lock (catalogLock)
        {
            catalogLoadTask = null;
        }
    }

    private async Task<IReadOnlyCollection<Disc>> GetDiscsForQueryAsync(
        string? searchText,
        string? genreFilter,
        CancellationToken cancellationToken)
    {
        var searchTerms = SearchTerms.Parse(searchText);
        var catalogTask = GetExistingCatalogLoadTask();
        IReadOnlyCollection<Disc> discs;

        if (catalogTask is not null)
        {
            discs = await catalogTask.WaitAsync(cancellationToken);
            return ApplyFilters(discs, searchTerms, genreFilter);
        }

        if (searchTerms.Count == 0 && string.IsNullOrWhiteSpace(genreFilter))
        {
            return await GetCatalogLoadTask().WaitAsync(cancellationToken);
        }

        discs = await discRepository.GetDiscsWithTracksAsync(null, genreFilter, cancellationToken);
        return ApplyFilters(discs, searchTerms, genreFilter);
    }

    private Task<IReadOnlyCollection<Disc>>? GetExistingCatalogLoadTask()
    {
        lock (catalogLock)
        {
            return catalogLoadTask;
        }
    }

    private Task<IReadOnlyCollection<Disc>> GetCatalogLoadTask()
    {
        lock (catalogLock)
        {
            catalogLoadTask ??= discRepository.GetDiscsWithTracksAsync(null, null);
            return catalogLoadTask;
        }
    }

    private static IReadOnlyCollection<Disc> ApplyFilters(
        IReadOnlyCollection<Disc> discs,
        IReadOnlyCollection<string> searchTerms,
        string? genreFilter)
    {
        var query = discs.AsEnumerable();

        if (Enum.TryParse<TrackGenre>(genreFilter, ignoreCase: true, out var parsedGenreFilter))
        {
            query = query.Where(disc => disc.Tracks.Any(track => track.Genre == parsedGenreFilter));
        }

        if (searchTerms.Count > 0)
        {
            query = query
                .Select(disc => FilterDiscTracks(disc, searchTerms))
                .Where(disc => disc.Tracks.Count > 0);
        }

        return query
            .OrderBy(disc => disc.DiscIndex)
            .ThenBy(disc => disc.Id)
            .ToArray();
    }

    private static Disc FilterDiscTracks(Disc disc, IReadOnlyCollection<string> searchTerms)
    {
        var filteredDisc = new Disc
        {
            Id = disc.Id,
            DiscIndex = disc.DiscIndex,
            Title = disc.Title,
            Label = disc.Label,
            Quality = disc.Quality,
            NotesMarkdown = disc.NotesMarkdown
        };

        foreach (var track in disc.Tracks.Where(track => MatchesSearch(disc, track, searchTerms)))
        {
            filteredDisc.Tracks.Add(new Track
            {
                Id = track.Id,
                DiscId = track.DiscId,
                Genre = track.Genre,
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

        return filteredDisc;
    }

    private static bool MatchesSearch(Disc disc, Track track, IReadOnlyCollection<string> searchTerms)
    {
        return SearchTerms.MatchesAllTerms(
            new[]
            {
                disc.DiscIndex.ToString(),
                disc.Title,
                disc.Label,
                track.Title,
                track.Composer,
                track.Artist,
                track.FiledUnder,
                track.PerformedBy
            },
            searchTerms);
    }
}
