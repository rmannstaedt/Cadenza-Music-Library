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

    public Task<IReadOnlyCollection<DiscSummary>> SearchDiscsAsync(
        string? searchText,
        LibraryViewMode viewMode,
        string? genreFilter,
        CancellationToken cancellationToken = default)
    {
        return discRepository.SearchAsync(searchText, viewMode, genreFilter, cancellationToken);
    }

    public Task<IReadOnlyCollection<LibraryViewRow>> SearchRowsAsync(
        string? searchText,
        LibraryViewMode viewMode,
        string viewName,
        string? genreFilter,
        CancellationToken cancellationToken = default)
    {
        return discRepository.SearchRowsAsync(searchText, viewMode, viewName, genreFilter, cancellationToken);
    }

    public Task<DiscEditorModel?> GetDiscForEditingAsync(
        int discId,
        CancellationToken cancellationToken = default)
    {
        return discRepository.GetForEditingAsync(discId, cancellationToken);
    }
}
