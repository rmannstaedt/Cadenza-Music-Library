using Cadenza.Application.Models;

namespace Cadenza.Application.Abstractions;

// Reads a coherent export or review and commits a complete approved replacement once.
public interface IGenreConfigurationStore
{
    Task<GenreConfigurationInventory> ReadInventoryAsync(CancellationToken cancellationToken);
    Task<GenreConfigurationReview> ReviewAsync(GenreConfiguration desired, CancellationToken cancellationToken);
    Task<GenreCatalogSnapshot> ApplyAsync(GenreConfigurationApproval approved, CancellationToken cancellationToken);
}
