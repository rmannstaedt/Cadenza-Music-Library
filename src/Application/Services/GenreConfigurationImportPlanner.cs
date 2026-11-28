using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Domain.Enums;

namespace Cadenza.Application.Services;

// Resolves CSV folder assignments against the receiving catalog while preserving its definitions and menu.
public static class GenreConfigurationImportPlanner
{
    public static GenreConfigurationImportDraft Prepare(string path, GenreConfigurationImport file, GenreCatalogSnapshot catalog)
    {
        var tiers = TiersByName(catalog.TierLabels);
        var unmatched = file.Rows.Select(row => row.TierName).Where(name => !tiers.ContainsKey(name))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return new GenreConfigurationImportDraft(path, file, catalog, Array.AsReadOnly(unmatched));
    }

    public static GenreConfiguration Resolve(GenreConfigurationImportDraft draft,
        IReadOnlyDictionary<string, AudioStorageRootRole> mappings)
    {
        var tiers = ResolveTiers(draft, mappings);
        var catalog = draft.Catalog;
        var savedGenres = catalog.Active.ToDictionary(genre => genre.Name, genre => genre.Key, StringComparer.OrdinalIgnoreCase);
        var sources = new List<GenreConfigurationSource>();
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in draft.File.Rows)
        {
            try
            {
                TrackGenre? owner = null;
                if (row.GenreName.Length > 0)
                {
                    if (!savedGenres.TryGetValue(row.GenreName, out var genre))
                    {
                        throw new ArgumentException($"Genre '{row.GenreName}' is unavailable. Add or rename it in Manage Genres before importing.");
                    }
                    owner = genre;
                }

                var folder = GenreChangePlanner.ValidateSource(new GenreSourceDraft(row.SourcePath, tiers[row.TierName]));
                if (!paths.Add(folder.Path))
                {
                    throw new ArgumentException($"The source path '{folder.Path}' occurs more than once.");
                }
                sources.Add(new GenreConfigurationSource(owner, folder));
            }
            catch (ArgumentException exception)
            {
                throw new InvalidDataException($"CSV row {row.Line}. {exception.Message}", exception);
            }
        }

        // Feed the saved presentation through the shared review so its approval cannot apply a stale order.
        return GenreConfigurationPlanner.Validate(new GenreConfiguration(catalog.TierLabels,
            catalog.Active, catalog.NavigationLayout, sources));
    }

    // Detects catalog edits between resolving source names and taking the SQL review snapshot.
    public static bool IsCurrent(GenreConfigurationImportDraft draft, GenreCatalogSnapshot current) =>
        draft.Catalog.TierLabels == current.TierLabels && draft.Catalog.HasSameDefinitions(current)
        && draft.Catalog.NavigationLayout.SequenceEqual(current.NavigationLayout);

    private static Dictionary<string, AudioStorageRootRole> ResolveTiers(GenreConfigurationImportDraft draft,
        IReadOnlyDictionary<string, AudioStorageRootRole> mappings)
    {
        var needed = draft.UnmatchedTierNames.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (mappings.Count != needed.Count || mappings.Any(mapping =>
            !needed.Remove(mapping.Key) || !AudioTierLabels.Roles.Contains(mapping.Value)))
        {
            throw new InvalidOperationException("Choose an existing tier for each unmatched tier name in the CSV.");
        }

        var tiers = TiersByName(draft.Catalog.TierLabels);
        foreach (var (name, role) in mappings)
        {
            tiers.Add(name, role);
        }
        return tiers;
    }

    private static Dictionary<string, AudioStorageRootRole> TiersByName(AudioTierLabels labels) =>
        AudioTierLabels.Roles.ToDictionary(labels.For, role => role, StringComparer.OrdinalIgnoreCase);
}
