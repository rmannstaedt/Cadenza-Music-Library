using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Application.Models;
using MusicLibrary.Application.Services;
using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary.Presentation.Services;

public sealed class LibraryRowsLoader
{
    private readonly IMusicLibraryQueryService queryService;
    private readonly IUiRenderScheduler uiRenderScheduler;
    private readonly Func<AudioLocationSnapshotState> getAudioLocationSnapshot;
    private readonly object rowsCacheLock = new();
    private readonly object scopeMembershipLock = new();
    private readonly object scopeProjectionCacheLock = new();
    private readonly object preloadLock = new();
    private readonly Dictionary<LibraryRowsCacheKey, IReadOnlyList<LibraryViewRow>> rowsCache = new();
    private readonly Dictionary<LibraryDataScope, ScopeProjectionMembership> requestedScopeMemberships = new();
    private readonly Dictionary<LibraryDataScope, ResolvedScopeProjection> scopeProjectionCache = new();
    private AudioLocationSnapshotState? cachedProjectionSnapshot;
    private CatalogTrackTierConfidenceIndex? cachedConfidenceIndex;
    private CancellationTokenSource preloadCancellationTokenSource = new();
    private int cacheGeneration;

    public LibraryRowsLoader(
        IMusicLibraryQueryService queryService,
        IUiRenderScheduler uiRenderScheduler,
        Func<AudioLocationSnapshotState>? getAudioLocationSnapshot = null)
    {
        this.queryService = queryService;
        this.uiRenderScheduler = uiRenderScheduler;
        this.getAudioLocationSnapshot = getAudioLocationSnapshot
            ?? (() => AudioLocationSnapshotState.Empty);
    }

    public async Task<LibraryRowsLoadResult> LoadRowsAsync(
        LibraryRowsLoadRequest request,
        Action<LibraryRowsLoadUpdate> applyUpdate)
    {
        request.CancellationToken.ThrowIfCancellationRequested();
        var generation = Volatile.Read(ref cacheGeneration);
        var cacheKey = LibraryRowsCacheKey.From(
            request.View,
            request.SearchText,
            request.DataScope);
        var projectionResolution = await ResolveProjectionAsync(
            request.DataScope,
            request.CancellationToken);
        if (!projectionResolution.IsAvailable)
        {
            applyUpdate(LibraryRowsLoadUpdate.ClearRows());
            applyUpdate(LibraryRowsLoadUpdate.Status(
                "Loading filepath data in the background…"));
            return LibraryRowsLoadResult.Completed;
        }

        var projection = projectionResolution.Projection;
        if (!request.IsCurrentRequest())
        {
            return LibraryRowsLoadResult.Superseded;
        }

        RememberRequestedScopeMembership(request.DataScope, projection);

        if (TryGetCachedRows(cacheKey, out var cachedRows))
        {
            request.CancellationToken.ThrowIfCancellationRequested();

            if (!request.IsCurrentRequest())
            {
                return LibraryRowsLoadResult.Superseded;
            }

            applyUpdate(LibraryRowsLoadUpdate.ReplaceRows(cachedRows));
            applyUpdate(LibraryRowsLoadUpdate.Status($"{cachedRows.Count} rows loaded"));
            return LibraryRowsLoadResult.Completed;
        }

        applyUpdate(LibraryRowsLoadUpdate.ClearRows());
        var rows = queryService.StreamRowsAsync(
            request.SearchText,
            request.View.Mode,
            request.View.Name,
            request.View.GenreFilter,
            request.CancellationToken);

        return await LoadCompleteRowsAsync(
            rows,
            request,
            projection,
            applyUpdate,
            generation);
    }

    public void Invalidate()
    {
        InvalidateScopeMembership();
        queryService.InvalidateCatalog();
    }

    public void InvalidateScopeMembership()
    {
        CancelCurrentPreload();
        Interlocked.Increment(ref cacheGeneration);
        ClearCache();
    }

    public async Task<bool> HasScopeMembershipChangedAsync(
        LibraryDataScope dataScope,
        CancellationToken cancellationToken = default)
    {
        var resolution = await ResolveProjectionAsync(dataScope, cancellationToken);
        if (!resolution.IsAvailable || resolution.Projection is null)
        {
            return false;
        }

        var projection = resolution.Projection;
        lock (scopeMembershipLock)
        {
            return !requestedScopeMemberships.TryGetValue(dataScope, out var requested)
                || !requested.Matches(projection.Membership);
        }
    }

    public void StartPreload(
        IEnumerable<LibraryViewOption> views,
        Action<string> setErrorMessage,
        LibraryDataScope dataScope = LibraryDataScope.All)
    {
        var viewList = views.ToArray();
        var cancellationToken = StartNewPreload();
        var generation = Volatile.Read(ref cacheGeneration);

        _ = Task.Run(async () =>
        {
            try
            {
                await queryService.PreloadCatalogAsync(cancellationToken);

                foreach (var view in viewList)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await PreloadRowsCacheAsync(
                        view,
                        string.Empty,
                        dataScope,
                        generation,
                        cancellationToken);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
            catch (Exception exception)
            {
                setErrorMessage($"Could not preload catalog: {exception.Message}");
            }
        });
    }

    private async Task<LibraryRowsLoadResult> LoadCompleteRowsAsync(
        IAsyncEnumerable<LibraryViewRow> rows,
        LibraryRowsLoadRequest request,
        ResolvedScopeProjection? projection,
        Action<LibraryRowsLoadUpdate> applyUpdate,
        int generation)
    {
        var loadedRows = new List<LibraryViewRow>();

        await foreach (var row in rows.WithCancellation(request.CancellationToken))
        {
            request.CancellationToken.ThrowIfCancellationRequested();

            if (!request.IsCurrentRequest())
            {
                return LibraryRowsLoadResult.Superseded;
            }

            if (projection is not null && !projection.Includes(row))
            {
                continue;
            }

            loadedRows.Add(row);
        }

        if (!request.IsCurrentRequest())
        {
            return LibraryRowsLoadResult.Superseded;
        }

        await uiRenderScheduler.YieldForBackgroundAsync();
        request.CancellationToken.ThrowIfCancellationRequested();

        if (!request.IsCurrentRequest())
        {
            return LibraryRowsLoadResult.Superseded;
        }

        applyUpdate(LibraryRowsLoadUpdate.ReplaceRows(loadedRows));
        applyUpdate(LibraryRowsLoadUpdate.Status($"{loadedRows.Count} rows loaded"));
        CacheRows(
            LibraryRowsCacheKey.From(request.View, request.SearchText, request.DataScope),
            loadedRows,
            generation);
        return LibraryRowsLoadResult.Completed;
    }

    private async Task PreloadRowsCacheAsync(
        LibraryViewOption view,
        string search,
        LibraryDataScope dataScope,
        int generation,
        CancellationToken cancellationToken)
    {
        var cacheKey = LibraryRowsCacheKey.From(view, search, dataScope);

        if (TryGetCachedRows(cacheKey, out _))
        {
            return;
        }

        var projectionResolution = ResolveProjection(dataScope, cancellationToken);
        if (!projectionResolution.IsAvailable)
        {
            return;
        }

        var projection = projectionResolution.Projection;
        var rows = await queryService.SearchRowsAsync(
            search,
            view.Mode,
            view.Name,
            view.GenreFilter,
            cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var scopedRows = projection is null
            ? rows.ToArray()
            : rows.Where(projection.Includes).ToArray();
        CacheRows(cacheKey, scopedRows, generation);
    }

    private Task<ScopeProjectionResolution> ResolveProjectionAsync(
        LibraryDataScope dataScope,
        CancellationToken cancellationToken) =>
        dataScope == LibraryDataScope.All
            ? Task.FromResult(ScopeProjectionResolution.Available(projection: null))
            : Task.Run(() => ResolveProjection(dataScope, cancellationToken), cancellationToken);

    private ScopeProjectionResolution ResolveProjection(
        LibraryDataScope dataScope,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (dataScope == LibraryDataScope.All)
        {
            return ScopeProjectionResolution.Available(projection: null);
        }

        var snapshot = getAudioLocationSnapshot();
        if (snapshot.LoadedAtUtc == DateTime.MinValue)
        {
            return ScopeProjectionResolution.Unavailable;
        }

        CatalogTrackTierConfidenceIndex confidenceIndex;
        lock (scopeProjectionCacheLock)
        {
            if (!ReferenceEquals(snapshot, cachedProjectionSnapshot))
            {
                cachedProjectionSnapshot = snapshot;
                cachedConfidenceIndex = new CatalogTrackTierConfidenceIndex(snapshot);
                scopeProjectionCache.Clear();
            }

            if (scopeProjectionCache.TryGetValue(dataScope, out var cachedProjection))
            {
                return ScopeProjectionResolution.Available(cachedProjection);
            }

            confidenceIndex = cachedConfidenceIndex!;
        }

        var discMembership = LibraryDataScopeClassifier.Classify(snapshot, dataScope);
        var visibleTrackIds = new HashSet<int>();
        foreach (var track in snapshot.CatalogTracks)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (discMembership.IncludesCatalogDisc(track.DiscId)
                && confidenceIndex.IncludesTrack(track.TrackId, dataScope))
            {
                visibleTrackIds.Add(track.TrackId);
            }
        }
        var projection = new ResolvedScopeProjection(
            discMembership,
            confidenceIndex,
            new ScopeProjectionMembership(
                discMembership.CatalogDiscIds.ToHashSet(),
                visibleTrackIds));
        lock (scopeProjectionCacheLock)
        {
            if (ReferenceEquals(snapshot, cachedProjectionSnapshot))
            {
                scopeProjectionCache[dataScope] = projection;
            }
        }

        return ScopeProjectionResolution.Available(projection);
    }

    private void RememberRequestedScopeMembership(
        LibraryDataScope dataScope,
        ResolvedScopeProjection? projection)
    {
        if (projection is null)
        {
            return;
        }

        lock (scopeMembershipLock)
        {
            if (!requestedScopeMemberships.TryGetValue(dataScope, out var requested)
                || !requested.Matches(projection.Membership))
            {
                requestedScopeMemberships[dataScope] = projection.Membership;
            }
        }
    }

    private bool TryGetCachedRows(LibraryRowsCacheKey cacheKey, out IReadOnlyList<LibraryViewRow> rows)
    {
        lock (rowsCacheLock)
        {
            return rowsCache.TryGetValue(cacheKey, out rows!);
        }
    }

    private void CacheRows(LibraryRowsCacheKey cacheKey, IReadOnlyList<LibraryViewRow> rows, int generation)
    {
        if (generation != Volatile.Read(ref cacheGeneration))
        {
            return;
        }

        lock (rowsCacheLock)
        {
            if (generation != cacheGeneration)
            {
                return;
            }

            rowsCache[cacheKey] = rows;
        }
    }

    private void ClearCache()
    {
        lock (rowsCacheLock)
        {
            rowsCache.Clear();
        }
    }

    private CancellationToken StartNewPreload()
    {
        lock (preloadLock)
        {
            preloadCancellationTokenSource.Cancel();
            preloadCancellationTokenSource = new CancellationTokenSource();
            return preloadCancellationTokenSource.Token;
        }
    }

    private void CancelCurrentPreload()
    {
        lock (preloadLock)
        {
            preloadCancellationTokenSource.Cancel();
            preloadCancellationTokenSource = new CancellationTokenSource();
        }
    }

    private sealed record LibraryRowsCacheKey(
        LibraryDataScope DataScope,
        string CategoryName,
        string ViewName,
        string? GenreFilter,
        string SearchText)
    {
        public static LibraryRowsCacheKey From(
            LibraryViewOption view,
            string? searchText,
            LibraryDataScope dataScope)
        {
            return new LibraryRowsCacheKey(
                dataScope,
                view.CategoryName,
                view.Name,
                view.GenreFilter,
                searchText?.Trim() ?? string.Empty);
        }
    }

    private sealed record ResolvedScopeProjection(
        LibraryDataScopeMembership DiscMembership,
        CatalogTrackTierConfidenceIndex ConfidenceIndex,
        ScopeProjectionMembership Membership)
    {
        public bool Includes(LibraryViewRow row) =>
            DiscMembership.IncludesCatalogDisc(row.DiscId)
            && ConfidenceIndex.IncludesTrack(row.TrackId, DiscMembership.Scope);
    }

    private readonly record struct ScopeProjectionResolution(
        bool IsAvailable,
        ResolvedScopeProjection? Projection)
    {
        public static ScopeProjectionResolution Unavailable { get; } = new(false, null);

        public static ScopeProjectionResolution Available(ResolvedScopeProjection? projection) =>
            new(true, projection);
    }

    private sealed class ScopeProjectionMembership
    {
        public ScopeProjectionMembership(HashSet<int> discIds, HashSet<int> trackIds)
        {
            DiscIds = discIds;
            TrackIds = trackIds;
        }

        public HashSet<int> DiscIds { get; }

        public HashSet<int> TrackIds { get; }

        public bool Matches(ScopeProjectionMembership other) =>
            DiscIds.SetEquals(other.DiscIds)
            && TrackIds.SetEquals(other.TrackIds);
    }
}
