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

    public Task<DiscEditorModel?> GetDiscForEditingAsync(
        int discId,
        CancellationToken cancellationToken = default)
    {
        return discRepository.GetForEditingAsync(discId, cancellationToken);
    }

    private async Task<IReadOnlyCollection<Disc>> GetDiscsForQueryAsync(
        string? searchText,
        string? genreFilter,
        CancellationToken cancellationToken)
    {
        var catalogTask = GetExistingCatalogLoadTask();

        if (catalogTask is not null)
        {
            return ApplyFilters(await catalogTask.WaitAsync(cancellationToken), searchText, genreFilter);
        }

        if (string.IsNullOrWhiteSpace(searchText) && string.IsNullOrWhiteSpace(genreFilter))
        {
            return await GetCatalogLoadTask().WaitAsync(cancellationToken);
        }

        return await discRepository.GetDiscsWithTracksAsync(searchText, genreFilter, cancellationToken);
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
        string? searchText,
        string? genreFilter)
    {
        var query = discs.AsEnumerable();
        var trimmedSearchText = searchText?.Trim();

        if (Enum.TryParse<TrackGenre>(genreFilter, ignoreCase: true, out var parsedGenreFilter))
        {
            query = query.Where(disc => disc.Tracks.Any(track => track.Genre == parsedGenreFilter));
        }

        if (!string.IsNullOrWhiteSpace(trimmedSearchText))
        {
            query = query.Where(disc =>
                disc.DiscIndex.ToString().Contains(trimmedSearchText, StringComparison.CurrentCultureIgnoreCase)
                || disc.Title.Contains(trimmedSearchText, StringComparison.CurrentCultureIgnoreCase)
                || disc.Label.Contains(trimmedSearchText, StringComparison.CurrentCultureIgnoreCase)
                || disc.Tracks.Any(track =>
                    track.Title.Contains(trimmedSearchText, StringComparison.CurrentCultureIgnoreCase)
                    || track.Composer.Contains(trimmedSearchText, StringComparison.CurrentCultureIgnoreCase)
                    || (track.Artist?.Contains(trimmedSearchText, StringComparison.CurrentCultureIgnoreCase) ?? false)
                    || (track.FiledUnder?.Contains(trimmedSearchText, StringComparison.CurrentCultureIgnoreCase) ?? false)
                    || (track.PerformedBy?.Contains(trimmedSearchText, StringComparison.CurrentCultureIgnoreCase) ?? false)));
        }

        return query
            .OrderBy(disc => disc.DiscIndex)
            .ThenBy(disc => disc.Id)
            .ToArray();
    }
}
