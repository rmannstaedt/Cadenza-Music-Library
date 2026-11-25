using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Domain.Entities;
using Cadenza.Domain.Enums;
using Cadenza.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cadenza.Infrastructure.Backup;

// Prepares genre definitions separately from user-supplied source paths that need local review.
internal static class BackupGenreCatalog
{
    public static GenreCatalogSnapshot ForExistingCatalog(GenreDefinition[] definitions) =>
        definitions.Length == 0 ? GenreCatalogSnapshot.Default : new GenreCatalogSnapshot(definitions);

    public static CadenzaBackupGenre ToBackup(GenreDefinition genre) =>
        new(genre.Key.Key, genre.Name, genre.Type.ToString(), genre.CreditPolicy.ToString(), genre.IsRetired);

    // Only a matching local binding can receive version 8 inventory from a backup.
    public static Dictionary<string, AudioStorageRootEntity> MatchLocalRoots(
        CadenzaBackupDocument document, IReadOnlyCollection<GenreSourceRows.Row> localRoots, GenreCatalogSnapshot catalog)
    {
        if (document.FormatVersion < 8)
        {
            return localRoots.ToDictionary(row => row.Root.Key, row => row.Root, StringComparer.OrdinalIgnoreCase);
        }

        var matches = new Dictionary<string, AudioStorageRootEntity>(StringComparer.OrdinalIgnoreCase);
        var localByKey = localRoots.ToDictionary(row => row.Root.Key, StringComparer.OrdinalIgnoreCase);
        foreach (var source in (document.AudioStorageRoots ?? []).OfType<CadenzaBackupStorageRoot>())
        {
            if (string.IsNullOrWhiteSpace(source.Key) || !localByKey.TryGetValue(source.Key, out var local)
                || !AudioStorageRootBinding.TryNormalizeAbsolutePath(source.RootPath ?? string.Empty, out var sourcePath)
                || !AudioStorageRootBinding.TryNormalizeAbsolutePath(local.Root.RootPath, out var localPath)
                || !sourcePath.Equals(localPath, StringComparison.OrdinalIgnoreCase)
                || !Enum.TryParse<AudioStorageRootRole>(source.Role, true, out var role) || local.Root.Role != role)
            {
                continue;
            }

            var incoming = EnumDisplay.ToTrackGenre(source.GenreKey);
            var localGenre = local.ToModel().GenreKey ?? TrackGenre.Unknown;
            if (incoming == localGenre && (incoming == TrackGenre.Unknown || catalog.Find(incoming) is not null))
            {
                matches.TryAdd(source.Key, local.Root);
            }
        }

        return matches;
    }

    public static IReadOnlyList<string> DescribeReplacement(
        IReadOnlyCollection<GenreDefinition> current, IReadOnlyCollection<GenreDefinition> incoming)
    {
        if (incoming.Count == 0)
        {
            return [];
        }

        var currentByKey = current.ToDictionary(genre => genre.Key);
        var incomingByKey = incoming.ToDictionary(genre => genre.Key);
        var activated = incoming.Count(genre => !genre.IsRetired
            && (!currentByKey.TryGetValue(genre.Key, out var existing) || existing.IsRetired));
        var updated = incoming.Count(genre => !genre.IsRetired && currentByKey.TryGetValue(genre.Key, out var existing)
            && !existing.IsRetired && existing != genre);
        var retired = current.Count(genre => !genre.IsRetired
            && (!incomingByKey.TryGetValue(genre.Key, out var replacement) || replacement.IsRetired));
        return [$"Genre definitions from the backup will add or reactivate {activated}, update {updated}, and retire {retired} genres.",
            "Foreign source folders are kept as inactive history for review."];
    }

    // Reviewed increments may add definitions. Existing choices and previously retired keys stay local.
    public static GenreDefinition[] PlanIncrementalAdditions(
        IncrementalImportPlan plan, GenreCatalogSnapshot current)
    {
        var issues = new List<CatalogRepairIssue>();
        var supplied = ReadDefinitions(plan.Document, issues);
        var additions = new List<GenreDefinition>();
        var names = current.Active.Select(genre => genre.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var definition in supplied)
        {
            if (current.Find(definition.Key) is { } existing)
            {
                if (existing != definition)
                {
                    plan.AddCatalogChange(CadenzaIncrementalImportChangeKind.Conflict,
                        $"Keep the local definition of '{existing.Name}'. The backup contains '{definition.Name}' ({definition.Type}, {definition.CreditPolicy}{(definition.IsRetired ? ", retired" : "")}).");
                }
            }
            else if (!definition.IsRetired)
            {
                if (names.Add(definition.Name))
                {
                    additions.Add(definition);
                    plan.AddCatalogChange(CadenzaIncrementalImportChangeKind.Add, $"Add genre '{definition.Name}' ({definition.Type}).");
                }
                else
                {
                    plan.AddCatalogChange(CadenzaIncrementalImportChangeKind.Conflict,
                        $"The local genre '{definition.Name}' has a different identifier. Tracks referencing the backup genre will need review.");
                }
            }
        }
        foreach (var issue in issues)
        {
            plan.AddCatalogChange(CadenzaIncrementalImportChangeKind.RepairIssue, issue.Reason);
        }

        var addedKeys = additions.Select(genre => genre.Key.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var source in (plan.Document.AudioStorageRoots ?? []).OfType<CadenzaBackupStorageRoot>()
                     .Where(root => root.GenreKey is not null && addedKeys.Contains(root.GenreKey)))
        {
            plan.AddCatalogChange(CadenzaIncrementalImportChangeKind.Inventory,
                $"Keep the source folder '{source.RootPath}' ({source.Role}) as inactive history if its binding is new here.");
        }

        return additions.ToArray();
    }

    public static GenreDefinition[] ReadDefinitions(CadenzaBackupDocument document, ICollection<CatalogRepairIssue> issues)
    {
        var keys = new HashSet<TrackGenre>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var definitions = new List<GenreDefinition>();
        foreach (var source in document.Genres ?? [])
        {
            if (source is null || string.IsNullOrWhiteSpace(source.Key) || source.Key.Length > 64)
            {
                issues.Add(new CatalogRepairIssue("A genre definition in the backup has no usable identifier."));
                continue;
            }

            var key = new TrackGenre(source.Key);
            if (key == TrackGenre.Unknown || key == TrackGenre.Unassigned || !keys.Add(key))
            {
                issues.Add(new CatalogRepairIssue($"A genre definition in the backup repeats or uses a reserved identifier '{source.Key}'."));
                continue;
            }

            var type = Enum.TryParse<GenreType>(source.Type, true, out var suppliedType) && Enum.IsDefined(suppliedType)
                ? suppliedType : GenreType.Disc;
            var policy = Enum.TryParse<GenreCreditPolicy>(source.CreditPolicy, true, out var suppliedPolicy)
                && Enum.IsDefined(suppliedPolicy) ? suppliedPolicy : GenreCreditPolicy.RequireComposerOrPerformer;
            var name = source.Name?.Trim();
            if (string.IsNullOrWhiteSpace(name) || name.Length > 128 || name.Equals("Music", StringComparison.OrdinalIgnoreCase)
                || (!source.IsRetired && !names.Add(name)))
            {
                issues.Add(new CatalogRepairIssue($"Review the restored name of the genre '{source.Key}'."));
                name = $"Restored genre {key.Key}";
                for (var index = 2; !source.IsRetired && !names.Add(name); index++)
                {
                    name = $"Restored genre {key.Key} ({index})";
                }
            }
            if (!Enum.IsDefined(suppliedType) || !Enum.IsDefined(suppliedPolicy)
                || !string.Equals(type.ToString(), source.Type, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(policy.ToString(), source.CreditPolicy, StringComparison.OrdinalIgnoreCase))
            {
                issues.Add(new CatalogRepairIssue($"Review the restored type and credit rule for '{name}'.", Genre: name));
            }
            definitions.Add(new GenreDefinition(key, name, type, policy, source.IsRetired));
        }

        return definitions.ToArray();
    }

    // Retires displaced names before writing the full set so a name swap can use the existing unique index.
    public static async Task ApplyReplacementAsync(
        CadenzaDbContext context, IReadOnlyCollection<GenreDefinition> definitions, CancellationToken cancellationToken)
    {
        var current = await context.Genres.ToDictionaryAsync(genre => genre.Key, cancellationToken);
        var proposed = definitions.ToDictionary(genre => genre.Key);
        foreach (var existing in current.Values.Where(genre => !genre.IsRetired))
        {
            if (!proposed.TryGetValue(existing.Key, out var target) || target.IsRetired || target.Name != existing.Name)
            {
                context.Entry(existing).Property(genre => genre.IsRetired).CurrentValue = true;
            }
        }
        await context.SaveChangesAsync(cancellationToken);

        foreach (var definition in definitions)
        {
            if (current.TryGetValue(definition.Key, out var existing))
            {
                context.Entry(existing).CurrentValues.SetValues(definition);
            }
            else
            {
                context.Genres.Add(definition);
            }
        }

        var retired = current.Keys.Where(key => !proposed.TryGetValue(key, out var definition) || definition.IsRetired).ToArray();
        if (retired.Length > 0)
        {
            var sources = context.GenreSourceBindings.Where(source => retired.Contains(source.Genre))
                .Select(source => source.AudioStorageRootId);
            await context.AudioStorageRoots.Where(root => sources.Contains(root.Id))
                .ExecuteUpdateAsync(update => update.SetProperty(root => root.IsEnabled, false), cancellationToken);
        }
        await context.SaveChangesAsync(cancellationToken);
    }

    // Records foreign source descriptors as inactive catalog history. Their original observations remain repair evidence.
    public static async Task RetainUnboundSourcesAsync(
        CadenzaDbContext context, CadenzaBackupDocument document, CancellationToken cancellationToken,
        IReadOnlySet<TrackGenre>? limitedTo = null)
    {
        if (document.FormatVersion < 8)
        {
            return;
        }

        var existing = (await context.AudioStorageRoots.Select(root => root.Key).ToArrayAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var genres = limitedTo
            ?? (await context.Genres.Select(genre => genre.Key).ToArrayAsync(cancellationToken)).ToHashSet();
        var associatedRoots = new List<(AudioStorageRootEntity Root, TrackGenre Genre)>();
        foreach (var supplied in (document.AudioStorageRoots ?? []).OfType<CadenzaBackupStorageRoot>())
        {
            var genre = string.IsNullOrWhiteSpace(supplied.GenreKey) ? (TrackGenre?)null : new TrackGenre(supplied.GenreKey);
            if (string.IsNullOrWhiteSpace(supplied.Key) || supplied.Key.Length > 128 || existing.Contains(supplied.Key)
                || (genre is { } genreKey && !genres.Contains(genreKey))
                || !AudioStorageRootBinding.TryNormalizeAbsolutePath(supplied.RootPath ?? string.Empty, out var path)
                || path.Length > 450 || !Enum.TryParse<AudioStorageRootRole>(supplied.Role, true, out var role)
                || !Enum.IsDefined(role))
            {
                continue;
            }

            var root = new AudioStorageRootEntity
            {
                Key = supplied.Key,
                DisplayName = AudioGenreStorageCatalog.GetTierName(role),
                RootPath = path,
                Role = role,
                PreferencePriority = supplied.PreferencePriority,
                IsEnabled = false
            };
            context.AudioStorageRoots.Add(root);
            if (genre is { } sourceGenre)
            {
                associatedRoots.Add((root, sourceGenre));
            }
            existing.Add(root.Key);
        }
        await context.SaveChangesAsync(cancellationToken);
        context.GenreSourceBindings.AddRange(associatedRoots.Select(source => new GenreSourceBinding
        {
            AudioStorageRootId = source.Root.Id,
            Genre = source.Genre
        }));
        await context.SaveChangesAsync(cancellationToken);
    }
}
