using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Infrastructure.Filesystem;
using Cadenza.Infrastructure.Persistence;

namespace Cadenza.Infrastructure.Backup;

// Describes inventory effects and captures the catalog evidence used to recognize a stale approval.
internal static class IncrementalImportEvidence
{
    // Pairs incoming and retained observations so the review can show precisely what will change.
    public static void AddInventoryChanges(IncrementalImportPlan plan, IncrementalAudioInventory inventory)
    {
        var foldersByDiscIndex = inventory.SourceFolders.ToLookup(folder => folder.CatalogDiscIndex!.Value);
        var filesByFolder = inventory.SourceFiles.ToLookup(
            file => BackupAudioLocationImporter.LocationKey(file.RootKey, file.DiscRelativeFolderPath),
            StringComparer.OrdinalIgnoreCase);
        var matched = inventory.MatchedFolders.ToDictionary(
            folder => BackupAudioLocationImporter.LocationKey(folder.AudioStorageRoot.Key, folder.RelativeFolderPath),
            StringComparer.OrdinalIgnoreCase);
        var retiring = inventory.RetiringFolders.Select(folder => folder.Id).ToHashSet();
        var incomingKeys = inventory.SourceFolders
            .Select(folder => BackupAudioLocationImporter.LocationKey(folder.RootKey, folder.RelativeFolderPath))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var indicesByDiscId = plan.ExistingDiscsByDiscIndex.Values.ToDictionary(disc => disc.Id, disc => disc.DiscIndex);
        var retiringByDiscIndex = inventory.RetiringFolders.Where(folder => !incomingKeys.Contains(
                BackupAudioLocationImporter.LocationKey(folder.AudioStorageRoot.Key, folder.RelativeFolderPath)))
            .ToLookup(folder => folder.DiscId is int owner
                ? indicesByDiscId.GetValueOrDefault(owner, folder.ObservedDiscIndex)
                : folder.ObservedDiscIndex);
        foreach (var discIndex in plan.GetAffectedDiscIndexes().Order())
        {
            var folders = foldersByDiscIndex[discIndex];
            var effects = new List<CadenzaIncrementalInventoryEffect>();
            var fileCount = 0;
            foreach (var incoming in folders)
            {
                var key = BackupAudioLocationImporter.LocationKey(incoming.RootKey, incoming.RelativeFolderPath);
                var existing = matched.GetValueOrDefault(key);
                var localRoot = inventory.Roots[incoming.RootKey];
                var sourceFiles = filesByFolder[key].ToArray();
                fileCount += sourceFiles.Length;
                AddIncomingEffects(effects, incoming, existing, sourceFiles, localRoot,
                    existing is not null && retiring.Contains(existing.Id), indicesByDiscId);
            }
            foreach (var folder in retiringByDiscIndex[discIndex])
            {
                effects.Add(DescribeExisting(folder, file: null, retire: true));
                effects.AddRange(folder.AudioFiles.Select(file => DescribeExisting(folder, file, retire: true)));
            }

            plan.AddInventoryChange(discIndex,
                $"Reconcile the SQL inventory with {folders.Count()} saved folders and {fileCount} saved audio files.",
                effects.OrderBy(effect => effect.RootKey, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(effect => effect.RelativeFolderPath, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(effect => effect.RelativeFilePath, StringComparer.OrdinalIgnoreCase).ToArray());
        }
    }

    private static void AddIncomingEffects(
        ICollection<CadenzaIncrementalInventoryEffect> effects,
        CadenzaBackupDiscLocation incoming,
        DiscFolderLocationEntity? existing,
        CadenzaBackupAudioFileLocation[] sourceFiles,
        AudioStorageRootEntity root,
        bool retireUnmatchedFiles,
        IReadOnlyDictionary<int, int> indicesByDiscId)
    {
        var folderPath = existing?.RelativeFolderPath ?? incoming.RelativeFolderPath;
        var previousDisc = existing?.DiscId is int discId ? indicesByDiscId.GetValueOrDefault(discId) : (int?)null;
        effects.Add(DescribeIncoming(root, folderPath, null, existing?.Status, incoming.Status) with
        {
            FieldChanges = InventoryFields(
                ("Catalog Disc ID", FormatNumber(previousDisc), FormatNumber(incoming.CatalogDiscIndex)),
                ("Observed Disc ID", FormatNumber(existing?.ObservedDiscIndex), FormatNumber(incoming.ObservedDiscIndex)),
                ("Segment", existing?.SegmentSuffix, incoming.SegmentSuffix),
                ("Naming format", existing?.NamingFormat.ToString(),
                    Enum.Parse<AudioFolderNamingFormat>(incoming.NamingFormat, ignoreCase: true).ToString()),
                ("Last seen (UTC)", FormatTime(existing?.LastSeenUtc), FormatTime(incoming.LastSeenUtc)),
                ("Last verified (UTC)", FormatTime(existing?.LastVerifiedUtc), FormatTime(incoming.LastVerifiedUtc)))
        });
        var existingFiles = existing?.AudioFiles.ToDictionary(file => file.RelativeFilePathKey, StringComparer.OrdinalIgnoreCase);
        foreach (var file in sourceFiles)
        {
            var existingFile = existingFiles?.GetValueOrDefault(AudioPathKey.Create(file.RelativeFilePath));
            effects.Add(DescribeIncoming(root, folderPath,
                existingFile?.RelativeFilePath ?? file.RelativeFilePath, existingFile?.Status, file.Status) with
            {
                FieldChanges = InventoryFields(
                    ("Physical track number", FormatNumber(existingFile?.PhysicalTrackIndex), FormatNumber(file.PhysicalTrackIndex)),
                    ("Last seen (UTC)", FormatTime(existingFile?.LastSeenUtc), FormatTime(file.LastSeenUtc)),
                    ("Last verified (UTC)", FormatTime(existingFile?.LastVerifiedUtc), FormatTime(file.LastVerifiedUtc)))
            });
        }
        if (existing?.AudioFiles.Count > 0)
        {
            var newFileKeys = sourceFiles.Select(file => AudioPathKey.Create(file.RelativeFilePath))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var file in existing.AudioFiles.Where(file => !newFileKeys.Contains(file.RelativeFilePathKey)))
            {
                effects.Add(DescribeExisting(existing, file, retireUnmatchedFiles));
            }
        }
    }

    private static CadenzaIncrementalInventoryEffect DescribeIncoming(
        AudioStorageRootEntity root, string folder, string? file, AudioLocationStatus? current, string incoming) =>
        new(current.HasValue ? CadenzaIncrementalInventoryAction.Keep : CadenzaIncrementalInventoryAction.Add,
            root.Key, root.RootPath, folder, file, current?.ToString(),
            BackupAudioLocationImporter.ImportedStatus(hasCatalogDisc: true, incoming).ToString());

    private static CadenzaIncrementalInventoryEffect DescribeExisting(
        DiscFolderLocationEntity folder, AudioFileLocationEntity? file, bool retire)
    {
        var root = folder.AudioStorageRoot;
        var current = file?.Status ?? folder.Status;
        var proposed = retire ? AudioLocationStatus.Stale : current;
        return new CadenzaIncrementalInventoryEffect(
            current != proposed ? CadenzaIncrementalInventoryAction.Retire : CadenzaIncrementalInventoryAction.Keep,
            root.Key, root.RootPath, folder.RelativeFolderPath, file?.RelativeFilePath, current.ToString(), proposed.ToString());
    }

    private static IReadOnlyCollection<CadenzaIncrementalFieldChange> InventoryFields(
        params (string Name, string? Previous, string? Proposed)[] values) =>
        values.Where(value => !string.Equals(value.Previous, value.Proposed, StringComparison.Ordinal))
            .Select(value => new CadenzaIncrementalFieldChange(value.Name, value.Previous, value.Proposed)).ToArray();

    private static string? FormatNumber(int? number) => number?.ToString(CultureInfo.InvariantCulture);

    private static string? FormatTime(DateTime? value) =>
        value.HasValue ? CadenzaBackupMapper.NormalizeUtc(value.Value).ToString("O", CultureInfo.InvariantCulture) : null;

    // Hashes the relevant catalog and source evidence for comparison at apply time.
    public static async Task<string> CreateSignatureAsync(
        CadenzaDbContext dbContext,
        IncrementalImportPlan plan,
        IncrementalAudioInventory inventory,
        string sourceDigest,
        IReadOnlyCollection<Cadenza.Domain.Entities.GenreDefinition> currentGenres,
        CancellationToken cancellationToken)
    {
        var connection = dbContext.Database.GetDbConnection();
        int? nextDiscIndex = null;
        if (plan.AddedDiscs.Count > 0 || plan.UpdatedDiscs.Count > 0)
        {
            nextDiscIndex = await dbContext.CatalogStates.Where(state => state.Id == 1)
                .Select(state => (int?)state.NextDiscIndex).SingleOrDefaultAsync(cancellationToken);
            if (nextDiscIndex is null)
            {
                var highestDiscIndex = await dbContext.Discs.Select(disc => (int?)disc.DiscIndex)
                    .MaxAsync(cancellationToken);
                nextDiscIndex = (highestDiscIndex ?? 0) + 1;
            }
        }

        var folders = inventory.RetiringFolders.Concat(inventory.MatchedFolders)
            .DistinctBy(folder => folder.Id).OrderBy(folder => folder.Id).ToArray();
        var relevantRoots = inventory.SourceFolders.Select(folder => inventory.Roots[folder.RootKey])
            .Concat(folders.Select(folder => folder.AudioStorageRoot))
            .DistinctBy(root => root.Id).OrderBy(root => root.Id);
        var inventoryEvidence = folders.Select(folder => new
        {
            Folder = ScalarValues(dbContext.Entry(folder)),
            Files = folder.AudioFiles.OrderBy(file => file.Id).Select(file => ScalarValues(dbContext.Entry(file)))
        });
        using var hash = SHA256.Create();
        using var stream = new CryptoStream(Stream.Null, hash, CryptoStreamMode.Write);
        JsonSerializer.Serialize(stream, new
        {
            Source = sourceDigest,
            connection.DataSource,
            connection.Database,
            NextDiscIndex = nextDiscIndex,
            Genres = currentGenres,
            plan.Changes,
            NewDiscs = plan.AddedDiscs.Select(disc => new { disc.Source.DiscIndex, disc.Source.PortableId }),
            NewTracks = plan.AddedTracks.Select(track => new
            {
                track.SourceDisc.DiscIndex, track.SourceTrack.TrackIndex, track.SourceTrack.PortableId
            }),
            Catalog = ReadCatalogEvidence(dbContext, plan),
            Roots = relevantRoots.Select(root => new { root.Id, root.Key, root.RootPath, root.IsEnabled }),
            Inventory = inventoryEvidence
        });
        stream.FlushFinalBlock();
        return Convert.ToHexString(hash.Hash!);
    }

    private static IEnumerable<object> ReadCatalogEvidence(CadenzaDbContext dbContext, IncrementalImportPlan plan)
    {
        var sourceDiscs = plan.Document.Discs.ToLookup(disc => disc.DiscIndex);
        var usesPortableIds = plan.Document.FormatVersion >= 7;
        var portableTrackIds = usesPortableIds
            ? plan.Document.Discs.SelectMany(disc => disc.Tracks)
                .Select(track => track.PortableId!.Value).ToHashSet()
            : [];
        foreach (var disc in plan.ExistingDiscsByDiscIndex.Values.OrderBy(disc => disc.DiscIndex))
        {
            var sourceRows = sourceDiscs[disc.DiscIndex];
            var trackIndexes = sourceRows.SelectMany(row => row.Tracks ?? [])
                .Where(track => usesPortableIds || track.LastModifiedUtc.GetValueOrDefault() != default)
                .Select(track => track.TrackIndex).ToHashSet();
            if (!usesPortableIds && trackIndexes.Count == 0
                && !sourceRows.Any(row => row.LastModifiedUtc.GetValueOrDefault() != default))
            {
                continue;
            }

            yield return new
            {
                Disc = ScalarValues(dbContext.Entry(disc)),
                Tracks = disc.Tracks.Where(track => trackIndexes.Contains(track.TrackIndex) || portableTrackIds.Contains(track.PortableId))
                    .OrderBy(track => track.TrackIndex).Select(track => ScalarValues(dbContext.Entry(track)))
            };
        }
    }

    private static IEnumerable<KeyValuePair<string, object?>> ScalarValues(EntityEntry entry) =>
        entry.Properties.OrderBy(property => property.Metadata.Name, StringComparer.Ordinal)
            .Select(property => new KeyValuePair<string, object?>(property.Metadata.Name, property.OriginalValue));
}
