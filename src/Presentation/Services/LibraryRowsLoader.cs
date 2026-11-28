using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Presentation.ViewModels;

namespace Cadenza.Presentation.Services;

// Loads and caches complete catalog views, verifies scoped membership, and controls when results become visible.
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

    // Uses the catalog query and render scheduler, with optional retained filepath evidence for tiered views.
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

    // Tracks the snapshot used by a request and keeps newer scope checks aware of work still in flight.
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

    // Chooses a compatible cached result, scoped index read, or normal projection for the current request.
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
        if (!request.IsCurrentRequest())
        {
            return LibraryRowsLoadResult.Superseded;
        }

        if (!projectionResolution.IsAvailable)
        {
            return await LoadBeforeSnapshotAsync(request, applyUpdate, generation);
        }

        var projection = projectionResolution.Projection;
        if (TryGetCachedRows(cacheKey, out var cachedEntry)
            && (projection is null
                || await MatchesScopeAsync(cachedEntry.Membership, projection, request.CancellationToken))
            && generation == Volatile.Read(ref cacheGeneration))
        {
            request.CancellationToken.ThrowIfCancellationRequested();

            if (!request.IsCurrentRequest())
            {
                return LibraryRowsLoadResult.Superseded;
            }

            RememberRequestedScopeMembership(request.DataScope, cachedEntry.Membership);
            applyUpdate(LibraryRowsLoadUpdate.ReplaceRows(cachedEntry.Rows, cachedEntry.OrderVersion));
            applyUpdate(LibraryRowsLoadUpdate.Status($"{cachedEntry.Rows.Count} rows loaded"));
            return LibraryRowsLoadResult.Completed;
        }

        if (!request.PreserveExistingRows)
        {
            applyUpdate(LibraryRowsLoadUpdate.ClearRows());
        }

        if (request.MusicIndexOrderCulture is not null)
        {
            // The shared snapshot still supplies scope filtering when it is already available.
            var index = await ReadMusicIndexAsync(request, LibraryDataScope.All);
            if (index is not null)
            {
                var entry = projection is null
                    ? new LibraryRowsCacheEntry(index.Rows, Membership: null, index.OrderVersion)
                    : await Task.Run(() => CreateCacheEntry(index.Rows, projection, index.OrderVersion), request.CancellationToken);
                return await PublishCompleteRowsAsync(request, applyUpdate, entry, generation);
            }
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

    // Uses an early Music index read when possible and retains membership evidence for later comparison.
    private async Task<LibraryRowsLoadResult> LoadBeforeSnapshotAsync(
        LibraryRowsLoadRequest request,
        Action<LibraryRowsLoadUpdate> applyUpdate,
        int generation)
    {
        lock (scopeMembershipLock)
        {
            // A newly selected view may need the full snapshot even if the previous view was already available.
            requestedScopeMemberships.Remove(request.DataScope);
        }

        if (!request.PreserveExistingRows)
        {
            applyUpdate(LibraryRowsLoadUpdate.ClearRows());
        }

        applyUpdate(LibraryRowsLoadUpdate.Status("Loading filepath data in the background…"));
        var index = await ReadMusicIndexAsync(request, request.DataScope);
        request.CancellationToken.ThrowIfCancellationRequested();
        if (index is null)
        {
            return request.IsCurrentRequest() ? LibraryRowsLoadResult.Completed : LibraryRowsLoadResult.Superseded;
        }

        // Music/index covers the whole catalog, including discs that SQL excluded from this result.
        var membership = new ScopeProjectionMembership(Candidates: null, index.Rows.Select(ScopeRowIdentity.From).ToHashSet());
        return await PublishCompleteRowsAsync(request, applyUpdate,
            new LibraryRowsCacheEntry(index.Rows, membership, index.OrderVersion), generation);
    }

    private Task<MusicIndexRows?> ReadMusicIndexAsync(LibraryRowsLoadRequest request, LibraryDataScope scope) =>
        Task.Run(() => queryService.TryLoadMusicIndexAsync(
            request.SearchText, request.View.Mode, request.View.Name, request.View.GenreFilter,
            scope, request.MusicIndexOrderCulture, request.CancellationToken), request.CancellationToken);

    // Invalidates both the projected rows and the query service's shared catalog after a catalog mutation.
    public void Invalidate()
    {
        InvalidateScopeMembership();
        queryService.InvalidateCatalog();
    }

    private static Task<bool> MatchesScopeAsync(
        ScopeProjectionMembership? membership, ResolvedScopeProjection projection, CancellationToken cancellationToken) =>
        membership is not null
            ? Task.Run(() => membership.IncludesSameRows(projection, cancellationToken), cancellationToken)
            : Task.FromResult(false);

    // Clears projection caches and cancels preload when the underlying scope membership may have changed.
    public void InvalidateScopeMembership()
    {
        CancelCurrentPreload();
        Interlocked.Increment(ref cacheGeneration);
        ClearCache();
    }

    // Invalidates affected views when genre moves change their projections.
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

    // Waits for older scope work and tests whether the latest snapshot changes visible row membership.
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

            return !await MatchesScopeAsync(requested, projection, cancellationToken);
        }
    }

    // Warms the catalog and per-view caches without publishing rows into the current workspace.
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

    // Collects the complete filtered result and records membership before any visible publication.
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

        var membership = projection is null
            ? null
            : new ScopeProjectionMembership(candidates!, visible!);
        return await PublishCompleteRowsAsync(request, applyUpdate, new LibraryRowsCacheEntry(loadedRows, membership), generation);
    }

    // Yields to queued UI work and publishes the complete result only if the request is still current.
    private async Task<LibraryRowsLoadResult> PublishCompleteRowsAsync(
        LibraryRowsLoadRequest request,
        Action<LibraryRowsLoadUpdate> applyUpdate,
        LibraryRowsCacheEntry entry,
        int generation)
    {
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

        RememberRequestedScopeMembership(request.DataScope, entry.Membership);
        applyUpdate(LibraryRowsLoadUpdate.ReplaceRows(entry.Rows, entry.OrderVersion));
        applyUpdate(LibraryRowsLoadUpdate.Status($"{entry.Rows.Count} rows loaded"));
        CacheRows(
            LibraryRowsCacheKey.From(request.View, request.SearchText, request.DataScope),
            entry,
            generation);
        return LibraryRowsLoadResult.Completed;
    }

    // Populates a cache entry for later browsing without altering the active selection or grid.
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

    // Builds a reusable membership and confidence projection from the current immutable snapshot.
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
            requestedScopeMemberships[dataScope] = membership;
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

    // Keeps candidate evidence with visible rows so later snapshot checks can detect newly included tracks.
    private static LibraryRowsCacheEntry CreateCacheEntry(
        IReadOnlyCollection<LibraryViewRow> rows,
        ResolvedScopeProjection? projection,
        byte[]? orderVersion = null)
    {
        if (projection is null)
        {
            return new LibraryRowsCacheEntry(rows.ToArray(), Membership: null, orderVersion);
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
            new ScopeProjectionMembership(candidates, visible),
            orderVersion);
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

    // Identifies a cached projection by tier, view, genre, and search text.
    private sealed record LibraryRowsCacheKey(
        LibraryDataScope DataScope,
        string CategoryName,
        string ViewName,
        string? GenreFilter,
        string SearchText)
    {
        // Uses stable view keys and normalized search text for repeatable cache lookups.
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

    // Combines disc membership and track confidence derived from one snapshot version.
    private sealed record ResolvedScopeProjection(
        AudioLocationSnapshotState Snapshot,
        LibraryDataScopeMembership DiscMembership,
        CatalogTrackTierConfidenceIndex ConfidenceIndex)
    {
        // Requires both the disc and its track to belong in the selected tier.
        public bool Includes(ScopeRowIdentity identity) =>
            DiscMembership.IncludesCatalogDisc(identity.DiscId)
            && ConfidenceIndex.IncludesTrack(identity.TrackId, DiscMembership.Scope);
    }

    // Distinguishes a usable complete-catalog result from a limited scope still waiting for evidence.
    private readonly record struct ScopeProjectionResolution(
        bool IsAvailable,
        ResolvedScopeProjection? Projection)
    {
        public static ScopeProjectionResolution Unavailable { get; } = new(false, null);

        public static ScopeProjectionResolution Available(ResolvedScopeProjection? projection) =>
            new(true, projection);
    }

    // Keeps the complete rows with scope evidence and the saved-order version used to publish them.
    private sealed record LibraryRowsCacheEntry(
        IReadOnlyList<LibraryViewRow> Rows,
        ScopeProjectionMembership? Membership,
        byte[]? OrderVersion = null);

    // Represents a running scoped request so a newer snapshot can wait for its membership evidence.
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

        // Signals that a waiting membership comparison can reevaluate its snapshot and cache state.
        public void Complete() => completion.TrySetResult();
    }

    // Separates work using the current snapshot from older requests the comparison may need to await.
    private readonly record struct ActiveScopeLoadState(
        bool HasCurrentSnapshot,
        IReadOnlyList<Task> OlderSnapshotCompletions);

    // Keeps the saved row identity used to compare membership without comparing display values.
    private readonly record struct ScopeRowIdentity(int DiscId, int? TrackId)
    {
        public static ScopeRowIdentity From(LibraryViewRow row) =>
            new(row.DiscId, row.TrackId);
    }

    // SQL can omit candidates for Music/index because a later snapshot contains the whole index's track identities.
    private sealed record ScopeProjectionMembership(
        HashSet<ScopeRowIdentity>? Candidates,
        HashSet<ScopeRowIdentity> Visible)
    {
        // Compares visible identities against the new projection, including candidates that were previously filtered out.
        public bool IncludesSameRows(ResolvedScopeProjection projection, CancellationToken cancellationToken)
        {
            IEnumerable<ScopeRowIdentity> candidates = Candidates is not null
                ? Candidates
                : projection.Snapshot.CatalogTracks.Select(track => new ScopeRowIdentity(track.DiscId, track.TrackId));
            return Visible.SetEquals(candidates.Where(candidate =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return projection.Includes(candidate);
            }));
        }
    }
}
