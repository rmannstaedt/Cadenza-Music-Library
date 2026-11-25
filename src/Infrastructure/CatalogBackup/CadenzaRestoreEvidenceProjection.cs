using System.Text.Json;
using System.Text.Json.Nodes;
using Cadenza.Application.Models;
using Cadenza.Domain.Entities;
using Cadenza.Infrastructure.Persistence;

namespace Cadenza.Infrastructure.Backup;

// Carries saved restore records and their related catalog values from one committed SQL snapshot.
internal sealed record CatalogRestoreIssueEvidence(
    IReadOnlyCollection<CatalogRestoreEvidence> Records,
    IReadOnlyDictionary<Guid, Disc> Discs,
    IReadOnlyDictionary<Guid, Track> Tracks);

// Translates persisted recovery evidence back into backup values and currently applicable repair alerts.
internal static class CadenzaRestoreEvidenceProjection
{
    // Restores original values and records in exports when the related recovery evidence is still current.
    public static CadenzaBackupDocument RestoreOriginalValues(
        CadenzaBackupDocument document, IReadOnlyCollection<CatalogRestoreEvidence> evidence)
    {
        if (evidence.Count == 0)
        {
            return document;
        }

        var discFields = evidence.Where(row => row.Kind == CatalogRestoreEvidenceKind.DiscField)
            .ToLookup(row => row.DiscPortableId);
        var trackFields = evidence.Where(row => row.Kind == CatalogRestoreEvidenceKind.TrackField)
            .ToLookup(row => row.TrackPortableId);
        var discIds = document.Discs.Select(disc => disc.PortableId).ToHashSet();
        var retained = evidence.Where(row => row.DiscPortableId is null || discIds.Contains(row.DiscPortableId)).ToArray();
        var roots = ReadLocationRecords<CadenzaBackupStorageRoot>(retained, CatalogRestoreEvidenceKind.StorageRoot);
        var localByKey = document.AudioStorageRoots!.ToDictionary(root => root.Key, StringComparer.OrdinalIgnoreCase);
        var rawRootKeys = roots.OfType<CadenzaBackupStorageRoot>().Select(root => root.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return document with
        {
            Discs = document.Discs.Select(disc => RestoreFields(disc, discFields[disc.PortableId]) with
            {
                Tracks = disc.Tracks.Select(track => RestoreFields(track, trackFields[track.PortableId])).ToArray()
            }).ToArray(),
            AudioStorageRoots = document.AudioStorageRoots!.Where(root => !rawRootKeys.Contains(root.Key))
                .Concat(roots.Select(root => KeepCurrentSourceState(root, localByKey))).ToArray(),
            DiscFileLocations = document.DiscFileLocations!
                .Concat(ReadLocationRecords<CadenzaBackupDiscLocation>(retained, CatalogRestoreEvidenceKind.DiscFolder)).ToArray(),
            AudioFileLocations = document.AudioFileLocations!
                .Concat(ReadLocationRecords<CadenzaBackupAudioFileLocation>(retained, CatalogRestoreEvidenceKind.AudioFile)).ToArray()
        };
    }

    private static CadenzaBackupStorageRoot KeepCurrentSourceState(
        CadenzaBackupStorageRoot root, IReadOnlyDictionary<string, CadenzaBackupStorageRoot> local)
    {
        // An imported source can be inactive locally even though the preserved observation came from an active source.
        return root is not null && !string.IsNullOrWhiteSpace(root.Key)
            && local.TryGetValue(root.Key, out var current)
            && string.Equals(root.RootPath, current.RootPath, StringComparison.OrdinalIgnoreCase)
            && string.Equals(root.Role, current.Role, StringComparison.OrdinalIgnoreCase)
            && string.Equals(root.GenreKey, current.GenreKey, StringComparison.OrdinalIgnoreCase)
            ? root with { IsEnabled = current.IsEnabled }
            : root!;
    }

    // Retains recovery issues whose recorded replacement value still matches the captured catalog row.
    public static IReadOnlyCollection<CatalogRepairIssue> ProjectPersistedIssues(
        CatalogRestoreIssueEvidence? evidence, GenreCatalogSnapshot catalog)
    {
        if (evidence is null)
        {
            return [];
        }

        var sourceGenres = ReadLocationRecords<CadenzaBackupStorageRoot>(evidence.Records, CatalogRestoreEvidenceKind.StorageRoot)
            .OfType<CadenzaBackupStorageRoot>().Where(root => !string.IsNullOrWhiteSpace(root.Key))
            .GroupBy(root => root.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key,
                group => catalog.FindActive(EnumDisplay.ToTrackGenre(group.First().GenreKey))?.Name,
                StringComparer.OrdinalIgnoreCase);
        var issues = new List<CatalogRepairIssue>();
        foreach (var row in evidence.Records)
        {
            if (row.TrackPortableId is Guid trackKey)
            {
                if (evidence.Tracks.TryGetValue(trackKey, out var track) && track.Disc is not null
                    && IsStillPresent(row, CadenzaBackupMapper.ToBackupTrack(track)))
                {
                    issues.Add(CadenzaNativeRestorePlanner.MetadataIssue(track.Disc, track, row.Reason, catalog));
                }
                continue;
            }

            var disc = row.DiscPortableId is Guid discKey ? evidence.Discs.GetValueOrDefault(discKey) : null;
            if (disc is null && row.DiscPortableId.HasValue)
            {
                continue;
            }

            if (row.Kind == CatalogRestoreEvidenceKind.DiscField && disc is not null)
            {
                if (IsStillPresent(row, CadenzaBackupMapper.ToBackupDisc(disc, new Dictionary<int, Track[]>())))
                {
                    issues.Add(CadenzaNativeRestorePlanner.MetadataIssue(disc, null, row.Reason));
                }
                continue;
            }

            var genre = row.RootKey is { } rootKey ? sourceGenres.GetValueOrDefault(rootKey) : null;
            issues.Add(new CatalogRepairIssue(row.Reason, disc?.DiscIndex ?? row.ObservedDiscIndex, Genre: genre,
                RootKey: row.RootKey, RelativePath: row.RelativePath, DiscId: disc?.Id));
        }

        return issues;
    }

    // Checks that the current value still matches the replacement recorded during restore.
    private static bool IsStillPresent<T>(CatalogRestoreEvidence evidence, T saved)
    {
        var current = JsonSerializer.SerializeToElement(saved);
        return current.GetProperty(evidence.Field!).GetRawText() == evidence.StoredJson;
    }

    private static T RestoreFields<T>(T saved, IEnumerable<CatalogRestoreEvidence> evidence)
    {
        var rows = evidence as IReadOnlyCollection<CatalogRestoreEvidence> ?? evidence.ToArray();
        if (rows.Count == 0)
        {
            return saved;
        }

        var record = JsonSerializer.SerializeToNode(saved)!.AsObject();
        foreach (var row in rows)
        {
            var current = record[row.Field!]?.ToJsonString() ?? "null";
            if (current == row.StoredJson)
            {
                record[row.Field!] = JsonNode.Parse(row.OriginalJson);
            }
        }

        return record.Deserialize<T>()!;
    }

    private static T[] ReadLocationRecords<T>(IEnumerable<CatalogRestoreEvidence> rows, CatalogRestoreEvidenceKind kind) =>
        rows.Where(row => row.Kind == kind).Select(row => JsonSerializer.Deserialize<T>(row.OriginalJson)!).ToArray();
}
