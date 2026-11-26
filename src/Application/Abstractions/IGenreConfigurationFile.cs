using Cadenza.Application.Models;

namespace Cadenza.Application.Abstractions;

// Exchanges genre configuration without using the catalog's disc and track importer.
public interface IGenreConfigurationFile
{
    Task<GenreConfigurationImport> ReadAsync(string path, CancellationToken cancellationToken);
    Task<string> ReadFingerprintAsync(string path, CancellationToken cancellationToken);
    Task WriteAsync(string path, GenreConfigurationInventory inventory, CancellationToken cancellationToken);
}
