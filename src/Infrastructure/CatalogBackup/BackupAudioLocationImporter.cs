using Microsoft.EntityFrameworkCore;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Infrastructure.Filesystem;
using Cadenza.Infrastructure.Persistence;

namespace Cadenza.Infrastructure.Backup;

// Reconciles backup inventory with local SQL root bindings during replacement and incremental import.
internal static class BackupAudioLocationImporter
{
    // Detaches retained observations before replacement so they can later resolve to the rebuilt catalog's identities.
    public static async Task PrepareForReplacementAsync(
        CadenzaDbContext dbContext,
        CancellationToken cancellationToken)
    {
        var discLocations = await dbContext.DiscFolderLocations.ToArrayAsync(cancellationToken);
        var audioFileLocations = await dbContext.AudioFileLocations.ToArrayAsync(cancellationToken);

        foreach (var location in discLocations)
        {
            location.DiscId = null;
            location.Status = AudioLocationStatus.Stale;
        }

        foreach (var location in audioFileLocations)
        {
            location.Status = AudioLocationStatus.Stale;
        }
    }

    // Associates retained evidence with the rebuilt catalog, then applies any inventory present in the backup format.
    public static async Task ApplyReplacementAsync(
        CadenzaDbContext dbContext,
        CadenzaBackupDocument? document,
        CancellationToken cancellationToken)
    {
        await ReassociateExistingStaleObservationsAsync(dbContext, cancellationToken);

        if (document is { FormatVersion: >= 6 })
        {
            await ApplyReplacementPayloadAsync(dbContext, document, cancellationToken);
        }
    }

    // Collects incoming inventory and affected local observations for the import preview and approval.
    public static async Task<IncrementalAudioInventory> ReadIncrementalAsync(
        CadenzaDbContext dbContext,
        IncrementalImportPlan plan,
        GenreCatalogSnapshot catalog,
        CancellationToken cancellationToken)
    {
        var indexes = plan.GetAffectedDiscIndexes();
        if (indexes.Count == 0)
        {
            return IncrementalAudioInventory.Empty;
        }

        var document = plan.Document;
        var roots = new Dictionary<string, AudioStorageRootEntity>(StringComparer.OrdinalIgnoreCase);
        if (document.FormatVersion >= 8)
        {
            var bindings = await GenreSourceRows.Query(dbContext).ToArrayAsync(cancellationToken);
            roots = BackupGenreCatalog.MatchLocalRoots(document, bindings, catalog);
            var unmatched = document.DiscFileLocations!
                .Where(folder => folder.CatalogDiscIndex is int index && indexes.Contains(index)
                    && !roots.ContainsKey(folder.RootKey))
                .ToLookup(folder => folder.CatalogDiscIndex!.Value);
            foreach (var affected in unmatched.OrderBy(group => group.Key))
            {
                plan.PreserveLocalInventoryFor(affected.Key);
                indexes.Remove(affected.Key);
                foreach (var rootKey in affected.Select(folder => folder.RootKey).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    plan.AddInventoryChange(affected.Key,
                        $"Keep local file observations. Backup source '{rootKey}' has no matching local binding.");
                }
            }
            if (indexes.Count == 0)
            {
                return IncrementalAudioInventory.Empty;
            }
        }
        else if (document.FormatVersion >= 6)
        {
            roots = await ResolveLocalRootsAsync(dbContext, document.AudioStorageRoots!, cancellationToken);
        }
        var sourceFolders = document.FormatVersion >= 6
            ? document.DiscFileLocations!.Where(location =>
                location.CatalogDiscIndex is int index && indexes.Contains(index)).ToArray()
            : [];
        var incomingByKey = sourceFolders.ToDictionary(
            location => LocationKey(location.RootKey, location.RelativeFolderPath), StringComparer.OrdinalIgnoreCase);
        var sourceFiles = document.FormatVersion >= 6
            ? document.AudioFileLocations!.Where(file =>
                incomingByKey.ContainsKey(LocationKey(file.RootKey, file.DiscRelativeFolderPath))).ToArray()
            : [];
        var affectedDiscIds = indexes.Select(plan.FindExistingDisc)
            .OfType<Domain.Entities.Disc>()
            .Select(disc => disc.Id)
            .ToHashSet();
        var incomingRootIds = sourceFolders.Select(location => roots[location.RootKey].Id).Distinct().ToArray();
        var incomingPathKeys = sourceFolders.Select(location => AudioPathKey.Create(location.RelativeFolderPath))
            .Distinct().ToArray();
        var discIndexes = indexes.ToArray();
        var discIds = affectedDiscIds.ToArray();
        var existingLocations = await dbContext.DiscFolderLocations
            .Include(location => location.AudioFiles)
            .Include(location => location.AudioStorageRoot)
            .Where(location =>
                (!location.DiscId.HasValue && EF.Parameter(discIndexes).Contains(location.ObservedDiscIndex))
                || (location.DiscId.HasValue && EF.Parameter(discIds).Contains(location.DiscId.Value))
                || (EF.Parameter(incomingRootIds).Contains(location.AudioStorageRootId)
                    && EF.Parameter(incomingPathKeys).Contains(location.RelativeFolderPathKey)))
            .ToArrayAsync(cancellationToken);

        var retiringFolders = existingLocations.Where(location => location.DiscId is int id
            ? affectedDiscIds.Contains(id)
            : indexes.Contains(location.ObservedDiscIndex)).ToArray();
        var matchedFolders = new List<DiscFolderLocationEntity>();
        foreach (var folder in existingLocations)
        {
            if (!incomingByKey.TryGetValue(LocationKey(folder.AudioStorageRoot.Key, folder.RelativeFolderPath), out var incoming))
            {
                continue;
            }

            var discIndex = incoming.CatalogDiscIndex!.Value;
            if (folder.DiscId is int ownerId && ownerId != plan.FindExistingDisc(discIndex)?.Id)
            {
                throw new InvalidDataException(
                    $"The folder '{folder.RelativeFolderPath}' in '{folder.AudioStorageRoot.Key}' is already linked to another catalog disc. Review the inventory for Disc ID {discIndex}.");
            }

            matchedFolders.Add(folder);
        }

        return new IncrementalAudioInventory(
            roots, sourceFolders, sourceFiles, retiringFolders, matchedFolders);
    }

    // Retires affected local observations and reconciles the incoming inventory in the caller's transaction.
    public static async Task ApplyIncrementalAsync(
        CadenzaDbContext dbContext,
        IncrementalAudioInventory inventory,
        IReadOnlySet<int> affectedDiscIndexes,
        CancellationToken cancellationToken)
    {
        foreach (var discLocation in inventory.RetiringFolders)
        {
            discLocation.Status = AudioLocationStatus.Stale;
            foreach (var audioFile in discLocation.AudioFiles)
            {
                audioFile.Status = AudioLocationStatus.Stale;
            }
        }

        if (inventory.SourceFolders.Count == 0)
        {
            return;
        }

        var discIndexes = affectedDiscIndexes.ToArray();
        var catalogDiscs = await dbContext.Discs.Where(disc => EF.Parameter(discIndexes).Contains(disc.DiscIndex))
            .ToDictionaryAsync(disc => disc.DiscIndex, cancellationToken);
        var discLocations = await UpsertDiscLocationsAsync(
            dbContext, inventory.Roots, catalogDiscs, inventory.SourceFolders,
            cancellationToken, inventory.MatchedFolders);
        await UpsertAudioFileLocationsAsync(
            dbContext, discLocations, inventory.SourceFiles, cancellationToken,
            inventory.MatchedFolders.SelectMany(folder => folder.AudioFiles));
    }

    private static async Task ApplyReplacementPayloadAsync(
        CadenzaDbContext dbContext,
        CadenzaBackupDocument document,
        CancellationToken cancellationToken)
    {
        var roots = await ResolveLocalRootsAsync(dbContext, document.AudioStorageRoots!, cancellationToken);
        var catalogDiscs = await dbContext.Discs
            .ToDictionaryAsync(disc => disc.DiscIndex, cancellationToken);
        var discLocations = await UpsertDiscLocationsAsync(
            dbContext,
            roots,
            catalogDiscs,
            document.DiscFileLocations!,
            cancellationToken);

        await UpsertAudioFileLocationsAsync(
            dbContext,
            discLocations,
            document.AudioFileLocations!,
            cancellationToken);
    }

    // Resolves backup root keys to compatible local bindings before their observations can be imported.
    private static async Task<Dictionary<string, AudioStorageRootEntity>> ResolveLocalRootsAsync(
        CadenzaDbContext dbContext,
        IReadOnlyCollection<CadenzaBackupStorageRoot> sourceRoots,
        CancellationToken cancellationToken)
    {
        var roots = await dbContext.AudioStorageRoots.ToArrayAsync(cancellationToken);
        var rootsByKey = roots.ToDictionary(root => root.Key, StringComparer.OrdinalIgnoreCase);

        foreach (var source in sourceRoots)
        {
            if (!rootsByKey.ContainsKey(source.Key))
            {
                throw new InvalidDataException(
                    $"Backup audio location root '{source.Key}' is not configured on this workstation.");
            }
        }

        return rootsByKey;
    }

    private static async Task<Dictionary<string, DiscFolderLocationEntity>> UpsertDiscLocationsAsync(
        CadenzaDbContext dbContext,
        IReadOnlyDictionary<string, AudioStorageRootEntity> roots,
        IReadOnlyDictionary<int, Domain.Entities.Disc> catalogDiscs,
        IReadOnlyCollection<CadenzaBackupDiscLocation> sourceLocations,
        CancellationToken cancellationToken,
        IEnumerable<DiscFolderLocationEntity>? existingLocations = null)
    {
        var existing = existingLocations ?? await dbContext.DiscFolderLocations
            .Include(location => location.AudioStorageRoot)
            .ToArrayAsync(cancellationToken);
        var existingByKey = existing.ToDictionary(
            location => LocationKey(location.AudioStorageRoot.Key, location.RelativeFolderPath),
            StringComparer.OrdinalIgnoreCase);

        foreach (var source in sourceLocations)
        {
            var key = LocationKey(source.RootKey, source.RelativeFolderPath);
            if (!existingByKey.TryGetValue(key, out var location))
            {
                location = new DiscFolderLocationEntity
                {
                    AudioStorageRootId = roots[source.RootKey].Id,
                    RelativeFolderPath = source.RelativeFolderPath,
                    RelativeFolderPathKey = AudioPathKey.Create(source.RelativeFolderPath)
                };
                dbContext.DiscFolderLocations.Add(location);
                existingByKey.Add(key, location);
            }

            Domain.Entities.Disc? catalogDisc = null;
            if (source.CatalogDiscIndex.HasValue)
            {
                catalogDiscs.TryGetValue(source.CatalogDiscIndex.Value, out catalogDisc);
            }

            location.DiscId = catalogDisc?.Id;
            location.ObservedDiscIndex = source.ObservedDiscIndex;
            location.SegmentSuffix = source.SegmentSuffix;
            location.NamingFormat = Enum.Parse<AudioFolderNamingFormat>(source.NamingFormat, true);
            location.Status = ImportedStatus(catalogDisc is not null, source.Status);
            location.LastSeenUtc = source.LastSeenUtc;
            location.LastVerifiedUtc = source.LastVerifiedUtc;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return existingByKey;
    }

    private static async Task UpsertAudioFileLocationsAsync(
        CadenzaDbContext dbContext,
        IReadOnlyDictionary<string, DiscFolderLocationEntity> discLocations,
        IReadOnlyCollection<CadenzaBackupAudioFileLocation> sourceLocations,
        CancellationToken cancellationToken,
        IEnumerable<AudioFileLocationEntity>? existingLocations = null)
    {
        var existing = existingLocations ?? await dbContext.AudioFileLocations
            .Include(location => location.DiscFolderLocation)
            .ThenInclude(location => location.AudioStorageRoot)
            .ToArrayAsync(cancellationToken);
        var existingByKey = existing.ToDictionary(
            location => AudioFileLocationKey(
                location.DiscFolderLocation.AudioStorageRoot.Key,
                location.DiscFolderLocation.RelativeFolderPath,
                location.RelativeFilePath),
            StringComparer.OrdinalIgnoreCase);

        foreach (var source in sourceLocations)
        {
            var key = AudioFileLocationKey(
                source.RootKey,
                source.DiscRelativeFolderPath,
                source.RelativeFilePath);
            if (!existingByKey.TryGetValue(key, out var location))
            {
                location = new AudioFileLocationEntity
                {
                    DiscFolderLocation = discLocations[
                        LocationKey(source.RootKey, source.DiscRelativeFolderPath)],
                    RelativeFilePath = source.RelativeFilePath,
                    RelativeFilePathKey = AudioPathKey.Create(source.RelativeFilePath)
                };
                dbContext.AudioFileLocations.Add(location);
                existingByKey.Add(key, location);
            }

            location.PhysicalTrackIndex = source.PhysicalTrackIndex;
            location.Status = ImportedStatus(location.DiscFolderLocation.DiscId is not null, source.Status);
            location.LastSeenUtc = source.LastSeenUtc;
            location.LastVerifiedUtc = source.LastVerifiedUtc;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static async Task ReassociateExistingStaleObservationsAsync(
        CadenzaDbContext dbContext,
        CancellationToken cancellationToken)
    {
        var discs = await dbContext.Discs
            .ToDictionaryAsync(disc => disc.DiscIndex, cancellationToken);
        var discLocations = await dbContext.DiscFolderLocations.ToArrayAsync(cancellationToken);

        foreach (var discLocation in discLocations)
        {
            if (discs.TryGetValue(discLocation.ObservedDiscIndex, out var disc))
            {
                discLocation.DiscId = disc.Id;
            }
        }
    }

    internal static AudioLocationStatus ImportedStatus(bool hasCatalogDisc, string status) =>
        !hasCatalogDisc || Enum.Parse<AudioLocationStatus>(status, ignoreCase: true)
            is AudioLocationStatus.Stale or AudioLocationStatus.Missing
            ? AudioLocationStatus.Stale
            : AudioLocationStatus.Unverified;

    internal static string LocationKey(string rootKey, string relativeFolderPath) =>
        $"{rootKey}\0{AudioPathKey.Create(relativeFolderPath)}";

    private static string AudioFileLocationKey(
        string rootKey,
        string relativeFolderPath,
        string relativeFilePath) =>
        $"{LocationKey(rootKey, relativeFolderPath)}\0{AudioPathKey.Create(relativeFilePath)}";
}

// Carries the incoming and retiring inventory verified by the incremental import preview.
internal sealed record IncrementalAudioInventory(
    IReadOnlyDictionary<string, AudioStorageRootEntity> Roots,
    IReadOnlyCollection<CadenzaBackupDiscLocation> SourceFolders,
    IReadOnlyCollection<CadenzaBackupAudioFileLocation> SourceFiles,
    IReadOnlyCollection<DiscFolderLocationEntity> RetiringFolders,
    IReadOnlyCollection<DiscFolderLocationEntity> MatchedFolders)
{
    public static IncrementalAudioInventory Empty { get; } =
        new(new Dictionary<string, AudioStorageRootEntity>(), [], [], [], []);
}
