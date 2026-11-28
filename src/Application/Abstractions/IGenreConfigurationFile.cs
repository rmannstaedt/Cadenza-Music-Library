using Cadenza.Application.Models;

namespace Cadenza.Application.Abstractions;

// Exchanges source folders by tier and genre name while SQL owns the receiving catalog.
public interface IGenreConfigurationFile
{
    Task<GenreConfigurationImport> ReadAsync(string path, CancellationToken cancellationToken);
    Task<string> ReadFingerprintAsync(string path, CancellationToken cancellationToken);
    Task WriteAsync(string path, GenreConfigurationInventory inventory, CancellationToken cancellationToken);
}
