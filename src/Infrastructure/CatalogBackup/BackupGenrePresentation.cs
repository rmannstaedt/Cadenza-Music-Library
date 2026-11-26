using System.Text.Json;
using System.Text.Json.Serialization;
using Cadenza.Application.Models;

namespace Cadenza.Infrastructure.Backup;

// Keeps optional version 8 preferences tolerant of missing or damaged data without blocking catalog restore.
internal sealed record BackupGenrePresentation(
    [property: JsonRequired] AudioTierLabels TierLabels,
    [property: JsonRequired] IReadOnlyList<GenreNavigationEntry>? NavigationLayout)
{
    public static BackupGenrePresentation FromCatalog(GenreCatalogSnapshot catalog) =>
        new(catalog.TierLabels, catalog.CustomLayout);

    public static BackupGenrePresentation? Read(JsonElement? raw, GenreCatalogSnapshot target, JsonSerializerOptions options,
        ICollection<CatalogRepairIssue> issues)
    {
        if (raw is null)
        {
            return null;
        }
        try
        {
            if (raw.Value.Deserialize<BackupGenrePresentation>(options) is not { TierLabels: { } labels } preferences)
            {
                throw new JsonException("The genre presentation object is incomplete.");
            }
            var layout = preferences.NavigationLayout is { } entries
                ? GenreNavigationLayout.Validate(entries, target.Active) : null;
            return new BackupGenrePresentation(labels.Validate(), layout);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            issues.Add(new CatalogRepairIssue(
                "The backup's tier names or navigation order are unusable. The current presentation settings will be retained."));
            return null;
        }
    }
}
