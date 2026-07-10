using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Models;
using MusicLibrary.Domain.Entities;
using MusicLibrary.Domain.Enums;

namespace MusicLibrary.Application.Services;

public sealed class MusicLibraryQueryService : IMusicLibraryQueryService
{
    private readonly IDiscRepository discRepository;
    private readonly ILibraryViewRowSource? libraryViewRowSource;
    private readonly object catalogLock = new();
    private Task<IReadOnlyCollection<Disc>>? catalogLoadTask;

    public MusicLibraryQueryService(
        IDiscRepository discRepository,
        ILibraryViewRowSource? libraryViewRowSource = null)
    {
        this.discRepository = discRepository;
        this.libraryViewRowSource = libraryViewRowSource;
    }

    public async Task<IReadOnlyCollection<DiscSummary>> SearchDiscsAsync(
        string? searchText,
        LibraryViewMode viewMode,
        string? genreFilter,
        CancellationToken cancellationToken = default)
    {
        var discs = await GetDiscsForQueryAsync(searchText, genreFilter, cancellationToken).ConfigureAwait(false);
        return await Task.Run(
                () => LibraryViewProjector.BuildSummaries(discs, viewMode),
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyCollection<LibraryViewRow>> SearchRowsAsync(
        string? searchText,
        LibraryViewMode viewMode,
        string viewName,
        string? genreFilter,
        CancellationToken cancellationToken = default)
    {
        var discs = await GetDiscsForQueryAsync(searchText, genreFilter, cancellationToken).ConfigureAwait(false);
        return await Task.Run(
                () => LibraryViewProjector.BuildRows(discs, viewMode, viewName, genreFilter),
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyCollection<LibraryViewRow>> SearchPreviewRowsAsync(
        LibraryViewMode viewMode,
        string viewName,
        string? genreFilter,
        int discCount,
        CancellationToken cancellationToken = default)
    {
        if (libraryViewRowSource is not null)
        {
            var sourceRows = await libraryViewRowSource
                .GetPreviewTrackRowsAsync(
                    GetPreviewRowShape(viewMode, viewName, genreFilter),
                    viewMode,
                    viewName,
                    genreFilter,
                    discCount,
                    cancellationToken)
                .ConfigureAwait(false);
            return sourceRows
                .Select(row => LibraryViewProjector.BuildRow(row, viewMode, viewName, genreFilter))
                .Where(row => row is not null)
                .Select(row => row!)
                .ToArray();
        }

        var discs = await discRepository.GetPreviewDiscsWithTracksAsync(genreFilter, discCount, cancellationToken)
            .ConfigureAwait(false);
        return await Task.Run(
                () => LibraryViewProjector.BuildRows(discs, viewMode, viewName, genreFilter),
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async IAsyncEnumerable<LibraryViewRow> StreamRowsAsync(
        string? searchText,
        LibraryViewMode viewMode,
        string viewName,
        string? genreFilter,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (CanUseMusicIndexFastPath(searchText, viewMode, viewName, genreFilter)
            && libraryViewRowSource is not null)
        {
            await foreach (var sourceRow in libraryViewRowSource
                .StreamIndexTrackRowsAsync(cancellationToken)
                .WithCancellation(cancellationToken)
                .ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return LibraryViewProjector.BuildMusicIndexRow(sourceRow);
            }

            yield break;
        }

        var discs = await GetDiscsForQueryAsync(searchText, genreFilter, cancellationToken).ConfigureAwait(false);
        var projectedRows = await Task.Run(
                () => LibraryViewProjector.EnumerateRows(discs, viewMode, viewName, genreFilter).ToArray(),
                cancellationToken)
            .ConfigureAwait(false);

        foreach (var row in projectedRows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return row;
        }
    }

    private static bool CanUseMusicIndexFastPath(
        string? searchText,
        LibraryViewMode viewMode,
        string viewName,
        string? genreFilter)
    {
        return string.IsNullOrWhiteSpace(searchText)
            && viewMode == LibraryViewMode.AllDiscs
            && viewName == "index"
            && string.IsNullOrWhiteSpace(genreFilter);
    }

    private static LibraryPreviewRowShape GetPreviewRowShape(
        LibraryViewMode viewMode,
        string viewName,
        string? genreFilter)
    {
        if (LibraryViewProjector.IsModernGenreFilter(genreFilter))
        {
            return LibraryPreviewRowShape.ModernDiscRows;
        }

        return viewMode == LibraryViewMode.AllDiscs && viewName == "index"
            ? LibraryPreviewRowShape.IndexDiscTrackRows
            : LibraryPreviewRowShape.TrackRows;
    }

    public async Task PreloadCatalogAsync(CancellationToken cancellationToken = default)
    {
        await GetCatalogLoadTask().WaitAsync(cancellationToken).ConfigureAwait(false);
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
            discs = await catalogTask.WaitAsync(cancellationToken).ConfigureAwait(false);
            return await ApplyFiltersAsync(discs, searchTerms, genreFilter, cancellationToken).ConfigureAwait(false);
        }

        if (searchTerms.Count == 0 && string.IsNullOrWhiteSpace(genreFilter))
        {
            return await GetCatalogLoadTask().WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        discs = await discRepository.GetDiscsWithTracksAsync(genreFilter, cancellationToken)
            .ConfigureAwait(false);
        return await ApplyFiltersAsync(discs, searchTerms, genreFilter, cancellationToken).ConfigureAwait(false);
    }

    private static Task<IReadOnlyCollection<Disc>> ApplyFiltersAsync(
        IReadOnlyCollection<Disc> discs,
        IReadOnlyCollection<string> searchTerms,
        string? genreFilter,
        CancellationToken cancellationToken)
    {
        return Task.Run(() => ApplyFilters(discs, searchTerms, genreFilter), cancellationToken);
    }

    private Task<IReadOnlyCollection<Disc>>? GetExistingCatalogLoadTask()
    {
        lock (catalogLock)
        {
            DiscardUnusableCatalogLoadTask();
            return catalogLoadTask;
        }
    }

    private Task<IReadOnlyCollection<Disc>> GetCatalogLoadTask()
    {
        lock (catalogLock)
        {
            DiscardUnusableCatalogLoadTask();
            catalogLoadTask ??= discRepository.GetDiscsWithTracksAsync(null);
            return catalogLoadTask;
        }
    }

    private void DiscardUnusableCatalogLoadTask()
    {
        if (catalogLoadTask is { IsFaulted: true } or { IsCanceled: true })
        {
            catalogLoadTask = null;
        }
    }

    private static IReadOnlyCollection<Disc> ApplyFilters(
        IReadOnlyCollection<Disc> discs,
        IReadOnlyCollection<string> searchTerms,
        string? genreFilter)
    {
        var query = discs.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(genreFilter)
            && EnumDisplay.TryParseTrackGenre(genreFilter, out var parsedGenreFilter))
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
            Media = disc.Media,
            Title = disc.Title,
            Label = disc.Label,
            Quality = disc.Quality,
            FiledUnder = disc.FiledUnder,
            FileFormat = disc.FileFormat,
            FileSampleRate = disc.FileSampleRate,
            FileBitDepth = disc.FileBitDepth,
            FileCodec = disc.FileCodec,
            FileBitRate = disc.FileBitRate,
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
                disc.FiledUnder,
                EnumDisplay.FromDiscMedia(disc.Media),
                EnumDisplay.FromDiscFileFormat(disc.FileFormat),
                disc.FileSampleRate,
                disc.FileBitDepth,
                disc.FileCodec,
                disc.FileBitRate,
                EnumDisplay.FromDiscQuality(disc.Quality),
                disc.NotesMarkdown,
                EnumDisplay.FromTrackGenre(track.Genre),
                track.Title,
                track.Composer,
                track.Opus,
                track.Conductor,
                track.Orchestra,
                track.PerformedBy,
                track.NotesMarkdown
            },
            searchTerms);
    }
}
