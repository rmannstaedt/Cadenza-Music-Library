using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Application.Models;
using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary.Presentation.Services;

public sealed class LibraryRowsLoader
{
    private readonly IMusicLibraryQueryService queryService;
    private readonly IUiRenderScheduler uiRenderScheduler;
    private readonly Func<AudioLocationSnapshotState> getAudioLocationSnapshot;
    private readonly object rowsCacheLock = new();
    private readonly object scopeMembershipLock = new();
    private readonly object preloadLock = new();
    private readonly Dictionary<LibraryRowsCacheKey, IReadOnlyList<LibraryViewRow>> rowsCache = new();
    private readonly Dictionary<LibraryDataScope, HashSet<int>> requestedScopeMemberships = new();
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
        if (!TryResolveMembership(request.DataScope, out var membership))
        {
            applyUpdate(LibraryRowsLoadUpdate.ClearRows());
            applyUpdate(LibraryRowsLoadUpdate.Status(
                "Loading filepath data in the background…"));
            return LibraryRowsLoadResult.Completed;
        }

        RememberRequestedScopeMembership(request.DataScope, membership);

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
            membership,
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

    public bool HasScopeMembershipChanged(LibraryDataScope dataScope)
    {
        if (!TryClassifyMembership(dataScope, out var membership)
            || membership is null)
        {
            return false;
        }

        lock (scopeMembershipLock)
        {
            return !requestedScopeMemberships.TryGetValue(dataScope, out var requested)
                || !requested.SetEquals(membership.CatalogDiscIds);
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
        LibraryDataScopeMembership? membership,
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

            if (membership is not null && !membership.IncludesCatalogDisc(row.DiscId))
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

        if (!TryResolveMembership(dataScope, out var membership))
        {
            return;
        }

        var rows = await queryService.SearchRowsAsync(
            search,
            view.Mode,
            view.Name,
            view.GenreFilter,
            cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var scopedRows = membership is null
            ? rows.ToArray()
            : rows.Where(row => membership.IncludesCatalogDisc(row.DiscId)).ToArray();
        CacheRows(cacheKey, scopedRows, generation);
    }

    private bool TryResolveMembership(
        LibraryDataScope dataScope,
        out LibraryDataScopeMembership? membership)
    {
        return TryClassifyMembership(dataScope, out membership);
    }

    private bool TryClassifyMembership(
        LibraryDataScope dataScope,
        out LibraryDataScopeMembership? membership)
    {
        if (dataScope == LibraryDataScope.All)
        {
            membership = null;
            return true;
        }

        var snapshot = getAudioLocationSnapshot();
        if (snapshot.LoadedAtUtc == DateTime.MinValue)
        {
            membership = null;
            return false;
        }

        membership = LibraryDataScopeClassifier.Classify(snapshot, dataScope);
        return true;
    }

    private void RememberRequestedScopeMembership(
        LibraryDataScope dataScope,
        LibraryDataScopeMembership? membership)
    {
        if (membership is null)
        {
            return;
        }

        lock (scopeMembershipLock)
        {
            if (!requestedScopeMemberships.TryGetValue(dataScope, out var requested)
                || !requested.SetEquals(membership.CatalogDiscIds))
            {
                requestedScopeMemberships[dataScope] = membership.CatalogDiscIds.ToHashSet();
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
}
