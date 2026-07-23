using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Application.Models;
using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary.Presentation.Services;

public sealed class LibraryRowsLoader
{
    private const int InitialRowBatchSize = 150;
    private const int SearchRowBatchSize = 25;
    private const int PreviewDiscCount = 150;

    private readonly IMusicLibraryQueryService queryService;
    private readonly IUiRenderScheduler uiRenderScheduler;
    private readonly Func<AudioLocationSnapshotState> getAudioLocationSnapshot;
    private readonly object rowsCacheLock = new();
    private readonly object preloadLock = new();
    private readonly Dictionary<LibraryRowsCacheKey, IReadOnlyList<LibraryViewRow>> rowsCache = new();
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
        var previewWasShown = await TryLoadPreviewRowsAsync(request, membership, applyUpdate);

        if (!request.IsCurrentRequest())
        {
            return LibraryRowsLoadResult.Superseded;
        }

        var rows = queryService.StreamRowsAsync(
            request.SearchText,
            request.View.Mode,
            request.View.Name,
            request.View.GenreFilter,
            request.CancellationToken);

        return await AddRowsInBatchesAsync(
            rows,
            request,
            membership,
            applyUpdate,
            generation,
            previewWasShown);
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

    private async Task<LibraryRowsLoadResult> AddRowsInBatchesAsync(
        IAsyncEnumerable<LibraryViewRow> rows,
        LibraryRowsLoadRequest request,
        LibraryDataScopeMembership? membership,
        Action<LibraryRowsLoadUpdate> applyUpdate,
        int generation,
        bool previewWasShown)
    {
        var loadedRows = new List<LibraryViewRow>();
        var isSearchActive = !string.IsNullOrWhiteSpace(request.SearchText);
        var batchSize = isSearchActive ? SearchRowBatchSize : InitialRowBatchSize;
        var showFirstFullBatch = !previewWasShown;
        var partialRowsShown = false;
        var rowBatch = new List<LibraryViewRow>(batchSize);
        var rowCount = 0;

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

            if (!showFirstFullBatch)
            {
                continue;
            }

            rowBatch.Add(row);

            if (rowBatch.Count < batchSize)
            {
                continue;
            }

            applyUpdate(LibraryRowsLoadUpdate.AddRows(rowBatch));
            rowCount += rowBatch.Count;
            rowBatch.Clear();
            partialRowsShown = true;

            applyUpdate(LibraryRowsLoadUpdate.Status($"{rowCount} rows loaded, still loading..."));
            await uiRenderScheduler.YieldForBackgroundAsync();
            request.CancellationToken.ThrowIfCancellationRequested();
            batchSize = int.MaxValue;
        }

        if (!request.IsCurrentRequest())
        {
            return LibraryRowsLoadResult.Superseded;
        }

        if (previewWasShown || partialRowsShown)
        {
            applyUpdate(LibraryRowsLoadUpdate.ReplaceRows(loadedRows));
            rowCount = loadedRows.Count;
        }
        else if (rowBatch.Count > 0)
        {
            applyUpdate(LibraryRowsLoadUpdate.AddRows(rowBatch));
            rowCount += rowBatch.Count;
        }

        applyUpdate(LibraryRowsLoadUpdate.Status($"{rowCount} rows loaded"));
        CacheRows(
            LibraryRowsCacheKey.From(request.View, request.SearchText, request.DataScope),
            loadedRows,
            generation);
        return LibraryRowsLoadResult.Completed;
    }

    private async Task<bool> TryLoadPreviewRowsAsync(
        LibraryRowsLoadRequest request,
        LibraryDataScopeMembership? membership,
        Action<LibraryRowsLoadUpdate> applyUpdate)
    {
        if (!string.IsNullOrWhiteSpace(request.SearchText))
        {
            return false;
        }

        var previewRows = await queryService.SearchPreviewRowsAsync(
            request.View.Mode,
            request.View.Name,
            request.View.GenreFilter,
            PreviewDiscCount,
            request.CancellationToken);

        request.CancellationToken.ThrowIfCancellationRequested();

        if (!request.IsCurrentRequest())
        {
            return false;
        }

        var scopedPreviewRows = membership is null
            ? previewRows
            : previewRows
                .Where(row => membership.IncludesCatalogDisc(row.DiscId))
                .ToArray();

        if (scopedPreviewRows.Count == 0)
        {
            return false;
        }

        applyUpdate(LibraryRowsLoadUpdate.ReplaceRows(scopedPreviewRows));
        applyUpdate(LibraryRowsLoadUpdate.Status($"{scopedPreviewRows.Count} rows loaded, still loading..."));
        await uiRenderScheduler.YieldForRenderAsync();
        request.CancellationToken.ThrowIfCancellationRequested();
        return true;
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
