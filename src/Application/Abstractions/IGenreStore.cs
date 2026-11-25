using Cadenza.Application.Models;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;

namespace Cadenza.Application.Abstractions;

// Reads committed genre definitions and applies one reviewed change atomically.
public interface IGenreStore
{
    Task<IReadOnlyList<GenreDefinition>> ReadDefinitionsAsync(CancellationToken cancellationToken);
    Task<GenreChangeState> ReadChangeStateAsync(TrackGenre? key, CancellationToken cancellationToken);
    Task<IReadOnlyList<GenreDefinition>> ApplyAsync(GenreChangePreview approved, CancellationToken cancellationToken);
}
