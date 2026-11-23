using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Infrastructure.Persistence;

namespace Cadenza.Infrastructure.Backup;

internal static class IncrementalImportEvidence
{
    public static void AddInventoryChanges(IncrementalImportPlan plan, IncrementalAudioInventory inventory)
    {
        var foldersByDiscIndex = inventory.SourceFolders.ToLookup(folder => folder.CatalogDiscIndex!.Value);
        var filesByFolder = inventory.SourceFiles.ToLookup(
            file => BackupAudioLocationImporter.LocationKey(file.RootKey, file.DiscRelativeFolderPath),
            StringComparer.OrdinalIgnoreCase);
        foreach (var discIndex in plan.GetAffectedDiscIndexes().Order())
        {
            var folders = foldersByDiscIndex[discIndex];
            var fileCount = folders.Sum(folder => filesByFolder[
                BackupAudioLocationImporter.LocationKey(folder.RootKey, folder.RelativeFolderPath)].Count());
            plan.AddInventoryChange(discIndex,
                $"Reconcile the SQL inventory with {folders.Count()} saved folders and {fileCount} saved audio files.");
        }
    }

    public static async Task<string> CreateSignatureAsync(
        CadenzaDbContext dbContext,
        IncrementalImportPlan plan,
        IncrementalAudioInventory inventory,
        string sourceDigest,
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
