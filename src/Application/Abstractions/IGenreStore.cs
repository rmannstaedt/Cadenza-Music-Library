using Cadenza.Application.Models;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;

namespace Cadenza.Application.Abstractions;

// Reads committed genre definitions and applies one reviewed change atomically.
public interface IGenreStore
{
    Task<IReadOnlyList<GenreDefinition>> ReadDefinitionsAsync(CancellationToken cancellationToken);
    Task<GenreCatalogSnapshot> ReadCatalogAsync(CancellationToken cancellationToken);
    Task<GenreCatalogSnapshot> SetTierLabelsAsync(
        AudioTierLabels expected, AudioTierLabels desired, CancellationToken cancellationToken);
    Task<GenreCatalogSnapshot> SetNavigationAsync(IReadOnlyList<GenreNavigationEntry> expected,
        IReadOnlyList<GenreNavigationEntry> desired, CancellationToken cancellationToken);
    Task<GenreChangeState> ReadChangeStateAsync(TrackGenre? key, CancellationToken cancellationToken);
    Task<IReadOnlyList<GenreDefinition>> ApplyAsync(GenreChangePreview approved, CancellationToken cancellationToken);
}
