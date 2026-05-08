using MusicLibrary.Domain.Entities;

namespace MusicLibrary.Application.Abstractions;

public interface IMusicImportService
{
    Task<IReadOnlyCollection<Disc>> ImportAsync(string csvPath, CancellationToken cancellationToken = default);
}
