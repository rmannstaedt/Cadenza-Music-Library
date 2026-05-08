using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Models;

namespace MusicLibrary.Application.Services;

public sealed class MusicLibraryQueryService : IMusicLibraryQueryService
{
    private readonly IDiscRepository discRepository;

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
        var discs = await discRepository.GetDiscsWithTracksAsync(searchText, genreFilter, cancellationToken);
        return LibraryViewProjector.BuildSummaries(discs, viewMode);
    }

    public async Task<IReadOnlyCollection<LibraryViewRow>> SearchRowsAsync(
        string? searchText,
        LibraryViewMode viewMode,
        string viewName,
        string? genreFilter,
        CancellationToken cancellationToken = default)
    {
        var discs = await discRepository.GetDiscsWithTracksAsync(searchText, genreFilter, cancellationToken);
        return LibraryViewProjector.BuildRows(discs, viewMode, viewName, genreFilter);
    }

    public Task<DiscEditorModel?> GetDiscForEditingAsync(
        int discId,
        CancellationToken cancellationToken = default)
    {
        return discRepository.GetForEditingAsync(discId, cancellationToken);
    }
}
