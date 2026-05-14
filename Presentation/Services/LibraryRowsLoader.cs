using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Models;
using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary.Presentation.Services;

public sealed class LibraryRowsLoader
{
    private const int InitialRowBatchSize = 150;
    private const int SearchRowBatchSize = 25;

    private readonly IMusicLibraryQueryService queryService;
    private readonly IUiRenderScheduler uiRenderScheduler;
    private readonly object rowsCacheLock = new();
    private readonly object preloadLock = new();
    private readonly Dictionary<LibraryRowsCacheKey, IReadOnlyList<LibraryViewRow>> rowsCache = new();
    private CancellationTokenSource preloadCancellationTokenSource = new();
    private int cacheGeneration;

    public LibraryRowsLoader(
        IMusicLibraryQueryService queryService,
        IUiRenderScheduler uiRenderScheduler)
    {
        this.queryService = queryService;
        this.uiRenderScheduler = uiRenderScheduler;
    }

    public async Task<LibraryRowsLoadResult> LoadRowsAsync(
        LibraryRowsLoadRequest request,
        Action<LibraryRowsLoadUpdate> applyUpdate)
    {
        var generation = Volatile.Read(ref cacheGeneration);
        var cacheKey = LibraryRowsCacheKey.From(request.View, request.SearchText);

        if (TryGetCachedRows(cacheKey, out var cachedRows))
        {
            applyUpdate(LibraryRowsLoadUpdate.ReplaceRows(cachedRows));
            applyUpdate(LibraryRowsLoadUpdate.Status($"{cachedRows.Count} rows loaded"));
            return LibraryRowsLoadResult.Completed;
        }

        applyUpdate(LibraryRowsLoadUpdate.ClearRows());
        var rows = queryService.StreamRowsAsync(
            request.SearchText,
            request.View.Mode,
            request.View.Name,
            request.View.GenreFilter);

        return await AddRowsInBatchesAsync(rows, request, applyUpdate, generation);
    }

    public void Invalidate()
    {
        CancelCurrentPreload();
        Interlocked.Increment(ref cacheGeneration);
        queryService.InvalidateCatalog();
        ClearCache();
    }

    public void StartPreload(IEnumerable<LibraryViewOption> views, Action<string> setErrorMessage)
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
                    await PreloadRowsCacheAsync(view, string.Empty, generation, cancellationToken);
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
        Action<LibraryRowsLoadUpdate> applyUpdate,
        int generation)
    {
        var loadedRows = new List<LibraryViewRow>();
        var isSearchActive = !string.IsNullOrWhiteSpace(request.SearchText);
        var batchSize = isSearchActive ? SearchRowBatchSize : InitialRowBatchSize;
        var rowBatch = new List<LibraryViewRow>(batchSize);
        var rowCount = 0;

        await foreach (var row in rows)
        {
            if (!request.IsCurrentRequest())
            {
                return LibraryRowsLoadResult.Superseded;
            }

            rowBatch.Add(row);
            loadedRows.Add(row);

            if (rowBatch.Count < batchSize)
            {
                continue;
            }

            applyUpdate(LibraryRowsLoadUpdate.AddRows(rowBatch));
            rowCount += rowBatch.Count;
            rowBatch.Clear();

            applyUpdate(LibraryRowsLoadUpdate.Status($"{rowCount} rows loaded, still loading..."));
            await uiRenderScheduler.YieldForBackgroundAsync();
            batchSize = int.MaxValue;
        }

        if (rowBatch.Count > 0)
        {
            applyUpdate(LibraryRowsLoadUpdate.AddRows(rowBatch));
            rowCount += rowBatch.Count;
        }

        applyUpdate(LibraryRowsLoadUpdate.Status($"{rowCount} rows loaded"));
        CacheRows(LibraryRowsCacheKey.From(request.View, request.SearchText), loadedRows, generation);
        return LibraryRowsLoadResult.Completed;
    }

    private async Task PreloadRowsCacheAsync(
        LibraryViewOption view,
        string search,
        int generation,
        CancellationToken cancellationToken)
    {
        var cacheKey = LibraryRowsCacheKey.From(view, search);

        if (TryGetCachedRows(cacheKey, out _))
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
        CacheRows(cacheKey, rows.ToArray(), generation);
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
        string CategoryName,
        string ViewName,
        string? GenreFilter,
        string SearchText)
    {
        public static LibraryRowsCacheKey From(LibraryViewOption view, string? searchText)
        {
            return new LibraryRowsCacheKey(
                view.CategoryName,
                view.Name,
                view.GenreFilter,
                searchText?.Trim() ?? string.Empty);
        }
    }
}
