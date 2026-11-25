using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;
using System.Globalization;

namespace Cadenza.Application.Services;

// Caches persisted catalog reads and delegates view shaping to Application projection rules.
public sealed class CadenzaQueryService : ICadenzaQueryService
{
    private readonly IDiscReader discReader;
    private readonly ILibraryViewRowSource? libraryViewRowSource;
    private readonly Func<AudioLocationSnapshotState>? getAudioLocations;
    private readonly bool scopedIndexReadEnabled;
    private readonly Func<GenreCatalogSnapshot>? getGenres;
    private readonly object catalogLock = new();
    private Task<IReadOnlyCollection<Disc>>? catalogLoadTask;

    // Accepts the catalog reader and optional lean Music index source used during startup.
    public CadenzaQueryService(
        IDiscReader discReader,
        ILibraryViewRowSource? libraryViewRowSource = null,
        Func<AudioLocationSnapshotState>? getAudioLocations = null,
        bool scopedIndexReadEnabled = true,
        Func<GenreCatalogSnapshot>? getGenres = null)
    {
        this.discReader = discReader;
        this.libraryViewRowSource = libraryViewRowSource;
        this.getAudioLocations = getAudioLocations;
        this.scopedIndexReadEnabled = scopedIndexReadEnabled;
        this.getGenres = getGenres;
    }

    // Filters the catalog and projects the disc-level summaries used by browsing.
    public async Task<IReadOnlyCollection<DiscSummary>> SearchDiscsAsync(
        string? searchText,
        LibraryViewMode viewMode,
        string? genreFilter,
        CancellationToken cancellationToken = default)
    {
        var catalog = getGenres?.Invoke() ?? GenreCatalogSnapshot.Default;
        var projector = new LibraryViewProjector(catalog);
        genreFilter = ResolveViewGenre(genreFilter, catalog);
        var destinations = GetDestinationDiscs(genreFilter);
        var discs = await GetDiscsForQueryAsync(searchText, genreFilter, destinations, catalog, cancellationToken).ConfigureAwait(false);
        return await Task.Run(
                () => projector.BuildSummaries(discs, viewMode),
                cancellationToken)
            .ConfigureAwait(false);
    }

    // Builds the view's complete row result after search filtering and genre-move evidence are applied.
    public async Task<IReadOnlyCollection<LibraryViewRow>> SearchRowsAsync(
        string? searchText,
        LibraryViewMode viewMode,
        string viewName,
        string? genreFilter,
        CancellationToken cancellationToken = default)
    {
        var catalog = getGenres?.Invoke() ?? GenreCatalogSnapshot.Default;
        var projector = new LibraryViewProjector(catalog);
        genreFilter = ResolveViewGenre(genreFilter, catalog);
        var destinations = GetDestinationDiscs(genreFilter);
        var discs = await GetDiscsForQueryAsync(searchText, genreFilter, destinations, catalog, cancellationToken).ConfigureAwait(false);
        return await Task.Run(
                () => projector.BuildRows(discs, viewMode, viewName, genreFilter, destinations),
                cancellationToken)
            .ConfigureAwait(false);
    }

    // Yields the baseline Music index directly from its lean row source when eligible, otherwise projects disc aggregates.
    public async IAsyncEnumerable<LibraryViewRow> StreamRowsAsync(
        string? searchText,
        LibraryViewMode viewMode,
        string viewName,
        string? genreFilter,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var catalog = getGenres?.Invoke() ?? GenreCatalogSnapshot.Default;
        var projector = new LibraryViewProjector(catalog);
        if (CanUseMusicIndexFastPath(searchText, viewMode, viewName, genreFilter)
            && libraryViewRowSource is not null)
        {
            await foreach (var sourceRow in libraryViewRowSource
                .StreamIndexTrackRowsAsync(cancellationToken)
                .WithCancellation(cancellationToken)
                .ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return projector.BuildMusicIndexRow(sourceRow);
            }

            yield break;
        }

        genreFilter = ResolveViewGenre(genreFilter, catalog);
        var destinations = GetDestinationDiscs(genreFilter);
        var discs = await GetDiscsForQueryAsync(searchText, genreFilter, destinations, catalog, cancellationToken).ConfigureAwait(false);
        var projectedRows = await Task.Run(
                () => projector.EnumerateRows(discs, viewMode, viewName, genreFilter, destinations).ToArray(),
                cancellationToken)
            .ConfigureAwait(false);

        foreach (var row in projectedRows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return row;
        }
    }

    // Limits the lean source to the unsearched complete-genre Music index shape it can faithfully supply.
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

    // Requests the scoped index inputs and publishes saved-order evidence only after Application verifies it.
    public async Task<MusicIndexRows?> TryLoadMusicIndexAsync(
        string? searchText,
        LibraryViewMode viewMode,
        string viewName,
        string? genreFilter,
        LibraryDataScope scope,
        CultureInfo? orderCulture,
        CancellationToken cancellationToken = default)
    {
        if (libraryViewRowSource is null
            || (scope == LibraryDataScope.All ? orderCulture is null : !scopedIndexReadEnabled)
            || !CanUseMusicIndexFastPath(searchText, viewMode, viewName, genreFilter))
        {
            return null;
        }

        var orderVersion = orderCulture is null ? null : MusicIndexDisplayOrder.CreateVersion(orderCulture);
        var projector = new LibraryViewProjector(getGenres?.Invoke() ?? GenreCatalogSnapshot.Default);
        var inputs = await libraryViewRowSource.LoadScopedIndexInputsAsync(scope, orderVersion, cancellationToken)
            .ConfigureAwait(false);
        return inputs is null
            ? null
            : await Task.Run(() => BuildMusicIndexRows(inputs, scope, orderCulture, orderVersion, projector, cancellationToken), cancellationToken)
                .ConfigureAwait(false);
    }

    // Matches competing filepath evidence only for affected discs and projects rows without disturbing their verified order.
    private static MusicIndexRows BuildMusicIndexRows(
        ScopedIndexInputs inputs,
        LibraryDataScope scope,
        CultureInfo? orderCulture,
        byte[]? orderVersion,
        LibraryViewProjector projector,
        CancellationToken cancellationToken)
    {
        var orderVerified = orderCulture is not null && CanUseSavedOrder(inputs.Tracks, orderCulture);
        var tracks = orderVersion is not null && !orderVerified
            ? inputs.Tracks.OrderBy(track => track.DiscIndex).ThenBy(track => track.TrackIndex).ThenBy(track => track.TrackId)
            : (IEnumerable<CatalogTrackRow>)inputs.Tracks;
        CatalogTrackTierConfidenceIndex? confidenceIndex = null;
        if (inputs.Files.Count > 0)
        {
            var competingDiscIds = inputs.Files.Select(file => file.DiscId).ToHashSet();
            var tracksToMatch = inputs.Tracks.Where(track => competingDiscIds.Contains(track.DiscId))
                .Select(track => new AudioCatalogTrack(
                    track.DiscId, track.DiscIndex, track.DiscTitle, track.TrackId, track.TrackIndex, track.TrackTitle,
                    EnumDisplay.FromTrackGenre(track.Genre), track.Composer, track.PerformedBy, track.Opus));
            confidenceIndex = new CatalogTrackTierConfidenceIndex(tracksToMatch, inputs.Files);
        }

        var rows = new List<LibraryViewRow>(inputs.Tracks.Count);
        foreach (var track in tracks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (confidenceIndex?.IncludesTrack(track.TrackId, scope) != false)
            {
                rows.Add(projector.BuildMusicIndexRow(track));
            }
        }

        return new MusicIndexRows(rows, orderVerified ? orderVersion : null);
    }

    // Requires current saved positions and group headings whose culture comparison is stable under tier filtering.
    private static bool CanUseSavedOrder(IEnumerable<CatalogTrackRow> tracks, CultureInfo culture)
    {
        var comparer = StringComparer.Create(culture, ignoreCase: false);
        int? previousDisc = null;
        string? previousGroup = null;
        foreach (var track in tracks)
        {
            var group = MusicIndexDisplayOrder.GetSubcategory(track.Composer, track.PerformedBy);
            // Distinct headings that compare equal can change order when the tier filters out their first rows.
            if (track.DisplayPosition is null || (previousDisc == track.DiscId && group != previousGroup
                && comparer.Equals(group, previousGroup)))
            {
                return false;
            }

            previousDisc = track.DiscId;
            previousGroup = group;
        }

        return true;
    }

    // Starts or joins the shared full-catalog read so subsequent view requests can reuse it.
    public async Task PreloadCatalogAsync(CancellationToken cancellationToken = default)
    {
        await GetCatalogLoadTask().WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    // Clears the shared catalog task after writes so the next view observes committed data.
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
        GenreCatalogSnapshot catalog,
        CancellationToken cancellationToken)
    {
        var searchTerms = SearchTerms.Parse(searchText);
        var catalogTask = destinations is null ? GetExistingCatalogLoadTask() : GetCatalogLoadTask();
        IReadOnlyCollection<Disc> discs;

        if (catalogTask is not null)
        {
            discs = await catalogTask.WaitAsync(cancellationToken).ConfigureAwait(false);
            return await ApplyFiltersAsync(discs, searchTerms, genreFilter, destinations, catalog, cancellationToken).ConfigureAwait(false);
        }

        if (searchTerms.Count == 0 && string.IsNullOrWhiteSpace(genreFilter))
        {
            return await GetCatalogLoadTask().WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        discs = await discReader.GetDiscsWithTracksAsync(genreFilter, cancellationToken)
            .ConfigureAwait(false);
        return await ApplyFiltersAsync(discs, searchTerms, genreFilter, destinations, catalog, cancellationToken).ConfigureAwait(false);
    }

    // Uses verified move evidence to retain destination-genre entries with enough metadata for the requested projection.
    private IReadOnlySet<int>? GetDestinationDiscs(string? genreFilter)
    {
        if (string.IsNullOrWhiteSpace(genreFilter)
            || getAudioLocations?.Invoke() is not { GenreMoves.Count: > 0 } state)
        {
            return null;
        }

        var genre = EnumDisplay.ToTrackGenre(genreFilter);
        var pending = state.GenreMoves.Where(move => move.DestinationStillBound && move.DestinationGenre == genre)
            .Select(move => move.DiscId).ToHashSet();
        if (pending.Count == 0)
        {
            return null;
        }

        var destinations = state.CatalogTracks.Where(track => pending.Contains(track.DiscId))
            .GroupBy(track => track.DiscId)
            .Where(group => group.All(track => (track.GenreKey ?? EnumDisplay.ToTrackGenre(track.Genre))
                == (group.First().GenreKey ?? EnumDisplay.ToTrackGenre(group.First().Genre))))
            .Select(group => group.Key).ToHashSet();
        return destinations.Count == 0 ? null : destinations;
    }

    private static Task<IReadOnlyCollection<Disc>> ApplyFiltersAsync(
        IReadOnlyCollection<Disc> discs,
        IReadOnlyCollection<string> searchTerms,
        string? genreFilter,
        IReadOnlySet<int>? destinations,
        GenreCatalogSnapshot catalog,
        CancellationToken cancellationToken)
    {
        return Task.Run(() => ApplyFilters(discs, searchTerms, genreFilter, destinations, catalog), cancellationToken);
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
            catalogLoadTask ??= discReader.GetDiscsWithTracksAsync(null);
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
        IReadOnlySet<int>? destinations,
        GenreCatalogSnapshot catalog)
    {
        var query = discs.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(genreFilter))
        {
            var parsedGenreFilter = EnumDisplay.ToTrackGenre(genreFilter);
            query = query.Where(disc => destinations?.Contains(disc.Id) == true
                || disc.Tracks.Any(track => track.Genre == parsedGenreFilter));
        }

        if (searchTerms.Count > 0)
        {
            query = query
                .Select(disc => FilterDiscTracks(disc, searchTerms,
                    destinations?.Contains(disc.Id) == true ? catalog.Display(EnumDisplay.ToTrackGenre(genreFilter)) : null,
                    catalog))
                .Where(disc => disc.Tracks.Count > 0);
        }

        return query
            .OrderBy(disc => disc.DiscIndex)
            .ThenBy(disc => disc.Id)
            .ToArray();
    }

    private static Disc FilterDiscTracks(
        Disc disc, IReadOnlyCollection<string> searchTerms, string? destinationGenre, GenreCatalogSnapshot catalog)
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

        foreach (var track in disc.Tracks.Where(track => MatchesSearch(disc, track, searchTerms, destinationGenre, catalog)))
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

    private static bool MatchesSearch(
        Disc disc, Track track, IReadOnlyCollection<string> searchTerms, string? destinationGenre, GenreCatalogSnapshot catalog)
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
                catalog.Display(track.Genre),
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

    private static string? ResolveViewGenre(string? filter, GenreCatalogSnapshot catalog)
    {
        if (string.IsNullOrWhiteSpace(filter))
        {
            return null;
        }

        var stored = EnumDisplay.ToTrackGenre(filter);
        return catalog.FindActive(stored)?.Key.Key
            ?? catalog.FindActive(catalog.Resolve(filter))?.Key.Key
            ?? (EnumDisplay.TryParseTrackGenre(filter, out var legacy) ? legacy.Key : null);
    }
}
