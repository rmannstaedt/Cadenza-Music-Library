using MusicLibrary.Application.Models;

namespace MusicLibrary.Application.Abstractions;

public interface IMusicLibraryEditingService
{
    Task<DiscEditorModel?> GetDiscForEditingAsync(
        int discId,
        CancellationToken cancellationToken = default);

    Task SaveDiscAsync(DiscEditorModel disc, CancellationToken cancellationToken = default);
}
