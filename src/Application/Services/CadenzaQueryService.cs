using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;

namespace Cadenza.Application.Services;

public sealed class CadenzaQueryService : ICadenzaQueryService
{
    private readonly IDiscRepository discRepository;
    private readonly ILibraryViewRowSource? libraryViewRowSource;
    private readonly Func<AudioLocationSnapshotState>? getAudioLocations;
    private readonly object catalogLock = new();
    private Task<IReadOnlyCollection<Disc>>? catalogLoadTask;

    public CadenzaQueryService(
        IDiscRepository discRepository,
        ILibraryViewRowSource? libraryViewRowSource = null,
        Func<AudioLocationSnapshotState>? getAudioLocations = null)
    {
        this.discRepository = discRepository;
        this.libraryViewRowSource = libraryViewRowSource;
        this.getAudioLocations = getAudioLocations;
    }

    public async Task<IReadOnlyCollection<DiscSummary>> SearchDiscsAsync(
        string? searchText,
        LibraryViewMode viewMode,
        string? genreFilter,
        CancellationToken cancellationToken = default)
    {
        var destinations = GetDestinationDiscs(genreFilter);
        var discs = await GetDiscsForQueryAsync(searchText, genreFilter, destinations, cancellationToken).ConfigureAwait(false);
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
        var destinations = GetDestinationDiscs(genreFilter);
        var discs = await GetDiscsForQueryAsync(searchText, genreFilter, destinations, cancellationToken).ConfigureAwait(false);
        return await Task.Run(
                () => LibraryViewProjector.BuildRows(discs, viewMode, viewName, genreFilter, destinations),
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

        var destinations = GetDestinationDiscs(genreFilter);
        var discs = await GetDiscsForQueryAsync(searchText, genreFilter, destinations, cancellationToken).ConfigureAwait(false);
        var projectedRows = await Task.Run(
                () => LibraryViewProjector.EnumerateRows(discs, viewMode, viewName, genreFilter, destinations).ToArray(),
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
        IReadOnlySet<int>? destinations,
        CancellationToken cancellationToken)
    {
        var searchTerms = SearchTerms.Parse(searchText);
        var catalogTask = destinations is null ? GetExistingCatalogLoadTask() : GetCatalogLoadTask();
        IReadOnlyCollection<Disc> discs;

        if (catalogTask is not null)
        {
            discs = await catalogTask.WaitAsync(cancellationToken).ConfigureAwait(false);
            return await ApplyFiltersAsync(discs, searchTerms, genreFilter, destinations, cancellationToken).ConfigureAwait(false);
        }

        if (searchTerms.Count == 0 && string.IsNullOrWhiteSpace(genreFilter))
        {
            return await GetCatalogLoadTask().WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        discs = await discRepository.GetDiscsWithTracksAsync(genreFilter, cancellationToken)
            .ConfigureAwait(false);
        return await ApplyFiltersAsync(discs, searchTerms, genreFilter, destinations, cancellationToken).ConfigureAwait(false);
    }

    private IReadOnlySet<int>? GetDestinationDiscs(string? genreFilter)
    {
        if (string.IsNullOrWhiteSpace(genreFilter) || !EnumDisplay.TryParseTrackGenre(genreFilter, out var genre)
            || getAudioLocations?.Invoke() is not { GenreMoves.Count: > 0 } state)
        {
            return null;
        }

        var pending = state.GenreMoves.Where(move => move.DestinationStillBound && move.DestinationGenre == genre)
            .Select(move => move.DiscId).ToHashSet();
        if (pending.Count == 0)
        {
            return null;
        }

        var destinations = state.CatalogTracks.Where(track => pending.Contains(track.DiscId))
            .GroupBy(track => track.DiscId)
            .Where(group => group.All(track => track.Genre == group.First().Genre))
            .Select(group => group.Key).ToHashSet();
        return destinations.Count == 0 ? null : destinations;
    }

    private static Task<IReadOnlyCollection<Disc>> ApplyFiltersAsync(
        IReadOnlyCollection<Disc> discs,
        IReadOnlyCollection<string> searchTerms,
        string? genreFilter,
        IReadOnlySet<int>? destinations,
        CancellationToken cancellationToken)
    {
        return Task.Run(() => ApplyFilters(discs, searchTerms, genreFilter, destinations), cancellationToken);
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
        string? genreFilter,
        IReadOnlySet<int>? destinations)
    {
        var query = discs.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(genreFilter)
            && EnumDisplay.TryParseTrackGenre(genreFilter, out var parsedGenreFilter))
        {
            query = query.Where(disc => destinations?.Contains(disc.Id) == true
                || disc.Tracks.Any(track => track.Genre == parsedGenreFilter));
        }

        if (searchTerms.Count > 0)
        {
            query = query
                .Select(disc => FilterDiscTracks(disc, searchTerms,
                    destinations?.Contains(disc.Id) == true ? genreFilter : null))
                .Where(disc => disc.Tracks.Count > 0);
        }

        return query
            .OrderBy(disc => disc.DiscIndex)
            .ThenBy(disc => disc.Id)
            .ToArray();
    }

    private static Disc FilterDiscTracks(Disc disc, IReadOnlyCollection<string> searchTerms, string? destinationGenre)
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

        foreach (var track in disc.Tracks.Where(track => MatchesSearch(disc, track, searchTerms, destinationGenre)))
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

    private static bool MatchesSearch(Disc disc, Track track, IReadOnlyCollection<string> searchTerms, string? destinationGenre)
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
                destinationGenre,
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
