using Microsoft.EntityFrameworkCore;
using Cadenza.Infrastructure.Persistence;

namespace Cadenza.Infrastructure.Import;

public sealed record MusicImportEncodingSample(string Composer, string? Orchestra);

public sealed class MusicImportEncodingDiagnostic(IDbContextFactory<CadenzaDbContext> dbContextFactory)
{
    public async Task<IReadOnlyList<MusicImportEncodingSample>> ReadSamplesAsync(
        CancellationToken cancellationToken = default)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.Tracks
            .AsNoTracking()
            .Where(track => track.Composer.Contains("Händel")
                || (track.Orchestra != null && track.Orchestra.Contains("Münchener")))
            .OrderBy(track => track.Composer)
            .ThenBy(track => track.Orchestra)
            .Select(track => new MusicImportEncodingSample(track.Composer, track.Orchestra))
            .Take(5)
            .ToArrayAsync(cancellationToken);
    }
}
