using Cadenza.Domain.Entities;

namespace Cadenza.Application.Abstractions;

public interface IMusicImportService
{
    Task<IReadOnlyCollection<Disc>> ImportAsync(string csvPath, CancellationToken cancellationToken = default);
}
