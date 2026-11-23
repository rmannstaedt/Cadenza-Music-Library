using Microsoft.EntityFrameworkCore;
using Cadenza.Application.Models;
using Cadenza.Domain.Entities;
using Cadenza.Infrastructure.Persistence;

namespace Cadenza.Infrastructure.Backup;

internal static class IncrementalImportCatalogReader
{
    public static Task<Disc[]> ReadAsync(
        CadenzaDbContext dbContext,
        CadenzaBackupDocument document,
        CancellationToken cancellationToken)
    {
        var candidateDiscNumbers = document.Discs.Select(disc => disc.DiscIndex).Distinct().ToArray();
        var catalogDiscs = dbContext.Discs.Include(disc => disc.Tracks);
        if (document.FormatVersion < 7)
        {
            return catalogDiscs.Where(disc => EF.Parameter(candidateDiscNumbers).Contains(disc.DiscIndex))
                .ToArrayAsync(cancellationToken);
        }

        var sourceDiscIds = document.Discs.Select(disc => disc.PortableId!.Value).ToArray();
        var sourceTrackIds = document.Discs.SelectMany(disc => disc.Tracks)
            .Select(track => track.PortableId!.Value).ToArray();
        return catalogDiscs.Where(disc => EF.Parameter(candidateDiscNumbers).Contains(disc.DiscIndex)
                || EF.Parameter(sourceDiscIds).Contains(disc.PortableId)
                || disc.Tracks.Any(track => EF.Parameter(sourceTrackIds).Contains(track.PortableId)))
            .ToArrayAsync(cancellationToken);
    }
}
