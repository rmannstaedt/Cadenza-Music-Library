using Cadenza.Domain.Entities;

namespace Cadenza.Application.Abstractions;

// Lets startup read seed music into domain aggregates independently of the CSV parser.
public interface IMusicImportService
{
    // Parses the supplied import file into disc and track graphs for catalog persistence.
    Task<IReadOnlyCollection<Disc>> ImportAsync(string csvPath, CancellationToken cancellationToken = default);
}
