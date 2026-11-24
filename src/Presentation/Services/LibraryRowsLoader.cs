using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Presentation.ViewModels;

namespace Cadenza.Presentation.Services;

public sealed class LibraryRowsLoader
{
    private readonly ICadenzaQueryService queryService;
    private readonly IUiRenderScheduler uiRenderScheduler;
    private readonly Func<AudioLocationSnapshotState> getAudioLocationSnapshot;
    private readonly object rowsCacheLock = new();
    private readonly object scopeMembershipLock = new();
    private readonly object scopeProjectionCacheLock = new();
    private readonly object activeScopeLoadsLock = new();
    private readonly object preloadLock = new();
    private readonly Dictionary<LibraryRowsCacheKey, LibraryRowsCacheEntry> rowsCache = new();
    private readonly Dictionary<LibraryDataScope, ScopeProjectionMembership> requestedScopeMemberships = new();
    private readonly Dictionary<LibraryDataScope, ResolvedScopeProjection> scopeProjectionCache = new();
    private readonly List<ActiveScopeLoad> activeScopeLoads = [];
    private AudioLocationSnapshotState? cachedProjectionSnapshot;
    private CatalogTrackTierConfidenceIndex? cachedConfidenceIndex;
    private CancellationTokenSource preloadCancellationTokenSource = new();
    private int cacheGeneration;

    public LibraryRowsLoader(
        ICadenzaQueryService queryService,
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
        var snapshot = request.DataScope == LibraryDataScope.All
            ? null
            : getAudioLocationSnapshot();
        var activeScopeLoad = RegisterActiveScopeLoad(request.DataScope, snapshot);
        try
        {
            return await LoadRowsCoreAsync(request, applyUpdate, snapshot);
        }
        finally
        {
            UnregisterActiveScopeLoad(activeScopeLoad);
        }
    }

    private async Task<LibraryRowsLoadResult> LoadRowsCoreAsync(
        LibraryRowsLoadRequest request,
        Action<LibraryRowsLoadUpdate> applyUpdate,
        AudioLocationSnapshotState? snapshot)
    {
        request.CancellationToken.ThrowIfCancellationRequested();
        var generation = Volatile.Read(ref cacheGeneration);
        var cacheKey = LibraryRowsCacheKey.From(
            request.View,
            request.SearchText,
            request.DataScope);
        var projectionResolution = await ResolveProjectionAsync(
            request.DataScope,
            request.CancellationToken,
            snapshot);
        if (!projectionResolution.IsAvailable)
        {
            if (!request.PreserveExistingRows)
            {
                applyUpdate(LibraryRowsLoadUpdate.ClearRows());
            }

            applyUpdate(LibraryRowsLoadUpdate.Status(
                "Loading filepath data in the background…"));
            return LibraryRowsLoadResult.Completed;
        }

        var projection = projectionResolution.Projection;
        if (!request.IsCurrentRequest())
        {
            return LibraryRowsLoadResult.Superseded;
        }

        if (TryGetCachedRows(cacheKey, out var cachedEntry)
            && await MatchesCachedScopeAsync(cachedEntry, projection, request.CancellationToken)
            && generation == Volatile.Read(ref cacheGeneration))
        {
            request.CancellationToken.ThrowIfCancellationRequested();

            if (!request.IsCurrentRequest())
            {
                return LibraryRowsLoadResult.Superseded;
            }

            RememberRequestedScopeMembership(request.DataScope, cachedEntry.Membership);
            applyUpdate(LibraryRowsLoadUpdate.ReplaceRows(cachedEntry.Rows));
            applyUpdate(LibraryRowsLoadUpdate.Status($"{cachedEntry.Rows.Count} rows loaded"));
            return LibraryRowsLoadResult.Completed;
        }

        if (!request.PreserveExistingRows)
        {
            applyUpdate(LibraryRowsLoadUpdate.ClearRows());
        }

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

    private static Task<bool> MatchesCachedScopeAsync(
        LibraryRowsCacheEntry entry, ResolvedScopeProjection? projection, CancellationToken cancellationToken)
    {
        if (projection is null)
        {
            return Task.FromResult(true);
        }

        return entry.Membership is { } membership
            ? Task.Run(() => membership.Visible.SetEquals(membership.Candidates.Where(projection.Includes)), cancellationToken)
            : Task.FromResult(false);
    }

    public void InvalidateScopeMembership()
    {
        CancelCurrentPreload();
        Interlocked.Increment(ref cacheGeneration);
        ClearCache();
    }

    internal void InvalidateGenreProjections(CatalogGenreProjectionChangedEventArgs change)
    {
        CancelCurrentPreload();
        Interlocked.Increment(ref cacheGeneration);
        lock (rowsCacheLock)
        {
            foreach (var key in rowsCache.Keys.Where(key => change.Includes(key.GenreFilter)).ToArray())
            {
                rowsCache.Remove(key);
            }
        }
        if (change.SavedGenresChanged)
        {
            queryService.InvalidateCatalog();
        }
    }

    public async Task<bool> HasScopeMembershipChangedAsync(
        LibraryDataScope dataScope,
        CancellationToken cancellationToken = default)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var resolution = await ResolveProjectionAsync(dataScope, cancellationToken);
            if (!resolution.IsAvailable || resolution.Projection is null)
            {
                return false;
            }

            var projection = resolution.Projection;
            var activeLoads = GetActiveScopeLoadState(dataScope, projection.Snapshot);
            if (activeLoads.HasCurrentSnapshot)
            {
                return false;
            }

            if (activeLoads.OlderSnapshotCompletions.Count > 0)
            {
                await Task.WhenAll(activeLoads.OlderSnapshotCompletions)
                    .WaitAsync(cancellationToken);
                continue;
            }

            ScopeProjectionMembership requested;
            lock (scopeMembershipLock)
            {
                if (!requestedScopeMemberships.TryGetValue(dataScope, out requested!))
                {
                    return true;
                }
            }

            var current = projection.CreateMembership(requested.Candidates);
            return !requested.Matches(current);
        }
    }

    public Task StartPreload(
        IEnumerable<LibraryViewOption> views,
        Action<string> setErrorMessage,
        LibraryDataScope dataScope = LibraryDataScope.All)
    {
        var viewList = views.ToArray();
        var cancellationToken = StartNewPreload();
        var generation = Volatile.Read(ref cacheGeneration);

        return Task.Run(async () =>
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
        HashSet<ScopeRowIdentity>? candidates = projection is null ? null : [];
        HashSet<ScopeRowIdentity>? visible = projection is null ? null : [];

        await foreach (var row in rows.WithCancellation(request.CancellationToken))
        {
            request.CancellationToken.ThrowIfCancellationRequested();

            if (!request.IsCurrentRequest())
            {
                return LibraryRowsLoadResult.Superseded;
            }

            if (projection is not null)
            {
                var identity = ScopeRowIdentity.From(row);
                candidates!.Add(identity);
                if (!projection.Includes(identity))
                {
                    continue;
                }

                visible!.Add(identity);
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

        var membership = projection is null
            ? null
            : new ScopeProjectionMembership(candidates!, visible!);
        RememberRequestedScopeMembership(request.DataScope, membership);
        applyUpdate(LibraryRowsLoadUpdate.ReplaceRows(loadedRows));
        applyUpdate(LibraryRowsLoadUpdate.Status($"{loadedRows.Count} rows loaded"));
        CacheRows(
            LibraryRowsCacheKey.From(request.View, request.SearchText, request.DataScope),
            new LibraryRowsCacheEntry(loadedRows, membership),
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
        var entry = CreateCacheEntry(rows, projection);
        CacheRows(cacheKey, entry, generation);
    }

    private Task<ScopeProjectionResolution> ResolveProjectionAsync(
        LibraryDataScope dataScope,
        CancellationToken cancellationToken,
        AudioLocationSnapshotState? snapshot = null) =>
        dataScope == LibraryDataScope.All
            ? Task.FromResult(ScopeProjectionResolution.Available(projection: null))
            : Task.Run(() => ResolveProjection(dataScope, cancellationToken, snapshot), cancellationToken);

    private ScopeProjectionResolution ResolveProjection(
        LibraryDataScope dataScope,
        CancellationToken cancellationToken,
        AudioLocationSnapshotState? snapshot = null)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (dataScope == LibraryDataScope.All)
        {
            return ScopeProjectionResolution.Available(projection: null);
        }

        snapshot ??= getAudioLocationSnapshot();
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
        cancellationToken.ThrowIfCancellationRequested();
        var projection = new ResolvedScopeProjection(snapshot, discMembership, confidenceIndex);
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
        ScopeProjectionMembership? membership)
    {
        if (membership is null)
        {
            return;
        }

        lock (scopeMembershipLock)
        {
            if (!requestedScopeMemberships.TryGetValue(dataScope, out var requested)
                || !requested.Matches(membership))
            {
                requestedScopeMemberships[dataScope] = membership;
            }
        }
    }

    private ActiveScopeLoad? RegisterActiveScopeLoad(
        LibraryDataScope dataScope,
        AudioLocationSnapshotState? snapshot)
    {
        if (snapshot is null)
        {
            return null;
        }

        var activeLoad = new ActiveScopeLoad(dataScope, snapshot);
        lock (activeScopeLoadsLock)
        {
            activeScopeLoads.Add(activeLoad);
        }

        return activeLoad;
    }

    private void UnregisterActiveScopeLoad(ActiveScopeLoad? activeLoad)
    {
        if (activeLoad is null)
        {
            return;
        }

        lock (activeScopeLoadsLock)
        {
            activeScopeLoads.Remove(activeLoad);
        }

        activeLoad.Complete();
    }

    private ActiveScopeLoadState GetActiveScopeLoadState(
        LibraryDataScope dataScope,
        AudioLocationSnapshotState snapshot)
    {
        lock (activeScopeLoadsLock)
        {
            var olderSnapshotCompletions = new List<Task>();
            foreach (var load in activeScopeLoads)
            {
                if (load.DataScope != dataScope)
                {
                    continue;
                }

                if (ReferenceEquals(load.Snapshot, snapshot))
                {
                    return new ActiveScopeLoadState(
                        HasCurrentSnapshot: true,
                        OlderSnapshotCompletions: Array.Empty<Task>());
                }

                olderSnapshotCompletions.Add(load.Completion);
            }

            return new ActiveScopeLoadState(
                HasCurrentSnapshot: false,
                OlderSnapshotCompletions: olderSnapshotCompletions);
        }
    }

    private static LibraryRowsCacheEntry CreateCacheEntry(
        IReadOnlyCollection<LibraryViewRow> rows,
        ResolvedScopeProjection? projection)
    {
        if (projection is null)
        {
            return new LibraryRowsCacheEntry(rows.ToArray(), Membership: null);
        }

        var scopedRows = new List<LibraryViewRow>(rows.Count);
        var candidates = new HashSet<ScopeRowIdentity>();
        var visible = new HashSet<ScopeRowIdentity>();
        foreach (var row in rows)
        {
            var identity = ScopeRowIdentity.From(row);
            candidates.Add(identity);
            if (!projection.Includes(identity))
            {
                continue;
            }

            visible.Add(identity);
            scopedRows.Add(row);
        }

        return new LibraryRowsCacheEntry(
            scopedRows,
            new ScopeProjectionMembership(candidates, visible));
    }

    private bool TryGetCachedRows(LibraryRowsCacheKey cacheKey, out LibraryRowsCacheEntry entry)
    {
        lock (rowsCacheLock)
        {
            return rowsCache.TryGetValue(cacheKey, out entry!);
        }
    }

    private void CacheRows(LibraryRowsCacheKey cacheKey, LibraryRowsCacheEntry entry, int generation)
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

            rowsCache[cacheKey] = entry;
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
        AudioLocationSnapshotState Snapshot,
        LibraryDataScopeMembership DiscMembership,
        CatalogTrackTierConfidenceIndex ConfidenceIndex)
    {
        public bool Includes(ScopeRowIdentity identity) =>
            DiscMembership.IncludesCatalogDisc(identity.DiscId)
            && ConfidenceIndex.IncludesTrack(identity.TrackId, DiscMembership.Scope);

        public ScopeProjectionMembership CreateMembership(
            IEnumerable<ScopeRowIdentity> candidates)
        {
            var candidateSet = candidates.ToHashSet();
            var visible = candidateSet.Where(Includes).ToHashSet();
            return new ScopeProjectionMembership(candidateSet, visible);
        }
    }

    private readonly record struct ScopeProjectionResolution(
        bool IsAvailable,
        ResolvedScopeProjection? Projection)
    {
        public static ScopeProjectionResolution Unavailable { get; } = new(false, null);

        public static ScopeProjectionResolution Available(ResolvedScopeProjection? projection) =>
            new(true, projection);
    }

    private sealed record LibraryRowsCacheEntry(
        IReadOnlyList<LibraryViewRow> Rows,
        ScopeProjectionMembership? Membership);

    private sealed class ActiveScopeLoad
    {
        private readonly TaskCompletionSource completion = new(
            TaskCreationOptions.RunContinuationsAsynchronously);

        public ActiveScopeLoad(
            LibraryDataScope dataScope,
            AudioLocationSnapshotState snapshot)
        {
            DataScope = dataScope;
            Snapshot = snapshot;
        }

        public LibraryDataScope DataScope { get; }

        public AudioLocationSnapshotState Snapshot { get; }

        public Task Completion => completion.Task;

        public void Complete() => completion.TrySetResult();
    }

    private readonly record struct ActiveScopeLoadState(
        bool HasCurrentSnapshot,
        IReadOnlyList<Task> OlderSnapshotCompletions);

    private readonly record struct ScopeRowIdentity(int DiscId, int? TrackId)
    {
        public static ScopeRowIdentity From(LibraryViewRow row) =>
            new(row.DiscId, row.TrackId);
    }

    private sealed class ScopeProjectionMembership
    {
        public ScopeProjectionMembership(
            HashSet<ScopeRowIdentity> candidates,
            HashSet<ScopeRowIdentity> visible)
        {
            Candidates = candidates;
            Visible = visible;
        }

        public HashSet<ScopeRowIdentity> Candidates { get; }

        public HashSet<ScopeRowIdentity> Visible { get; }

        public bool Matches(ScopeProjectionMembership other) =>
            Candidates.SetEquals(other.Candidates)
            && Visible.SetEquals(other.Visible);
    }
}
