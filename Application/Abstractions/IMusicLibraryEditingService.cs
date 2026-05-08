using MusicLibrary.Application.Models;

namespace MusicLibrary.Application.Abstractions;

public interface IMusicLibraryEditingService
{
    Task SaveDiscAsync(DiscEditorModel disc, CancellationToken cancellationToken = default);
}
