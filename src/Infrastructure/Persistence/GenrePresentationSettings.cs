using System.Text.Json;
using Cadenza.Application.Models;
using Microsoft.EntityFrameworkCore;

namespace Cadenza.Infrastructure.Persistence;

// Holds optional catalog-wide display preferences. An upgraded catalog can continue with defaults.
internal sealed class GenrePresentationSettings
{
    public const int SingletonId = 1;
    public int Id { get; init; } = SingletonId;
    public string CuratedLabel { get; set; } = AudioTierLabels.Default.Curated;
    public string StagingLabel { get; set; } = AudioTierLabels.Default.Staging;
    public string SecondaryLabel { get; set; } = AudioTierLabels.Default.Secondary;
    public string? NavigationLayoutJson { get; set; }

    public AudioTierLabels TierLabels => new(CuratedLabel, StagingLabel, SecondaryLabel);
    public IReadOnlyList<GenreNavigationEntry>? NavigationLayout => NavigationLayoutJson is null
        ? null : JsonSerializer.Deserialize<GenreNavigationEntry[]>(NavigationLayoutJson);

    public void SetTierLabels(AudioTierLabels labels)
    {
        CuratedLabel = labels.Curated;
        StagingLabel = labels.Staging;
        SecondaryLabel = labels.Secondary;
    }

    public void SetNavigation(IReadOnlyList<GenreNavigationEntry>? layout) =>
        NavigationLayoutJson = layout is null ? null : JsonSerializer.Serialize(layout);

    public static async Task<GenrePresentationSettings> GetOrCreateAsync(
        CadenzaDbContext context, CancellationToken cancellationToken)
    {
        var row = await context.GenrePresentation.FindAsync([SingletonId], cancellationToken);
        if (row is null)
        {
            row = new GenrePresentationSettings();
            context.GenrePresentation.Add(row);
        }
        return row;
    }

    public static async Task<GenreCatalogSnapshot> ReadCatalogAsync(
        CadenzaDbContext context, CancellationToken cancellationToken)
    {
        var definitions = await context.Genres.AsNoTracking().ToArrayAsync(cancellationToken);
        var settings = await context.GenrePresentation.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == SingletonId, cancellationToken);
        return new GenreCatalogSnapshot(definitions, settings?.TierLabels, settings?.NavigationLayout);
    }
}
