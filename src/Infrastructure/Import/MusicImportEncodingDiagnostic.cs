using Microsoft.EntityFrameworkCore;
using Cadenza.Infrastructure.Persistence;

namespace Cadenza.Infrastructure.Import;

// Carries known accented text from the catalog for the encoding diagnostic.
public sealed record MusicImportEncodingSample(string Composer, string? Orchestra);

// Retrieves diagnostic text from the persisted catalog to check whether the original CSV decoding survived import.
public sealed class MusicImportEncodingDiagnostic(IDbContextFactory<CadenzaDbContext> dbContextFactory)
{
    // Reads a small sample with known accented names without modifying the catalog.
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
