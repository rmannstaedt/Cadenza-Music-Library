using Microsoft.EntityFrameworkCore;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Models;
using System.Runtime.CompilerServices;

namespace Cadenza.Infrastructure.Persistence;

public sealed class EfCoreLibraryViewRowSource : ILibraryViewRowSource
{
    private readonly IDbContextFactory<CadenzaDbContext> dbContextFactory;

    public EfCoreLibraryViewRowSource(IDbContextFactory<CadenzaDbContext> dbContextFactory)
    {
        this.dbContextFactory = dbContextFactory;
    }

    public async IAsyncEnumerable<CatalogTrackRow> StreamIndexTrackRowsAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query =
            from track in dbContext.Tracks.AsNoTracking()
            join disc in dbContext.Discs.AsNoTracking() on track.DiscId equals disc.Id
            orderby disc.DiscIndex, track.TrackIndex, track.Id
            select new CatalogTrackRow(
                disc.Id,
                track.Id,
                track.TrackIndex,
                disc.DiscIndex,
                disc.Title,
                track.Composer,
                track.Opus,
                track.Title,
                track.Conductor,
                track.Orchestra,
                track.PerformedBy,
                track.Genre);

        await foreach (var row in query
            .AsAsyncEnumerable()
            .WithCancellation(cancellationToken)
            .ConfigureAwait(false))
        {
            yield return row;
        }
    }
}
