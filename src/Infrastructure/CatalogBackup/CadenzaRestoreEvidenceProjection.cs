using System.Text.Json;
using System.Text.Json.Nodes;
using Cadenza.Application.Models;
using Cadenza.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Cadenza.Infrastructure.Backup;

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
        var rawRootKeys = roots.OfType<CadenzaBackupStorageRoot>().Select(root => root.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return document with
        {
            Discs = document.Discs.Select(disc => RestoreFields(disc, discFields[disc.PortableId]) with
            {
                Tracks = disc.Tracks.Select(track => RestoreFields(track, trackFields[track.PortableId])).ToArray()
            }).ToArray(),
            AudioStorageRoots = document.AudioStorageRoots!.Where(root => !rawRootKeys.Contains(root.Key))
                .Concat(roots).ToArray(),
            DiscFileLocations = document.DiscFileLocations!
                .Concat(ReadLocationRecords<CadenzaBackupDiscLocation>(retained, CatalogRestoreEvidenceKind.DiscFolder)).ToArray(),
            AudioFileLocations = document.AudioFileLocations!
                .Concat(ReadLocationRecords<CadenzaBackupAudioFileLocation>(retained, CatalogRestoreEvidenceKind.AudioFile)).ToArray()
        };
    }

    // Rechecks original recovery issues against the live values before passing them to the session snapshot.
    public static async Task<IReadOnlyCollection<CatalogRepairIssue>> ReadPersistedIssuesAsync(
        CadenzaDbContext context, CancellationToken cancellationToken)
    {
        var rows = await context.CatalogRestoreEvidence.AsNoTracking().OrderBy(row => row.Id)
            .ToArrayAsync(cancellationToken);
        if (rows.Length == 0)
        {
            return [];
        }

        var discIds = rows.Select(row => row.DiscPortableId).OfType<Guid>().Distinct().ToArray();
        var trackIds = rows.Select(row => row.TrackPortableId).OfType<Guid>().Distinct().ToArray();
        var discs = discIds.Length == 0
            ? new Dictionary<Guid, Domain.Entities.Disc>()
            : await context.Discs.AsNoTracking().Where(disc => EF.Parameter(discIds).Contains(disc.PortableId))
                .ToDictionaryAsync(disc => disc.PortableId, cancellationToken);
        var tracks = trackIds.Length == 0
            ? new Dictionary<Guid, Domain.Entities.Track>()
            : await context.Tracks.AsNoTracking().Include(track => track.Disc)
                .Where(track => EF.Parameter(trackIds).Contains(track.PortableId))
                .ToDictionaryAsync(track => track.PortableId, cancellationToken);
        var issues = new List<CatalogRepairIssue>();
        foreach (var row in rows)
        {
            if (row.TrackPortableId is Guid trackKey)
            {
                if (tracks.TryGetValue(trackKey, out var track) && track.Disc is not null
                    && IsStillPresent(row, CadenzaBackupMapper.ToBackupTrack(track)))
                {
                    issues.Add(CadenzaNativeRestorePlanner.MetadataIssue(track.Disc, track, row.Reason));
                }
                continue;
            }

            var disc = row.DiscPortableId is Guid discKey ? discs.GetValueOrDefault(discKey) : null;
            if (disc is null && row.DiscPortableId.HasValue)
            {
                continue;
            }

            if (row.Kind == CatalogRestoreEvidenceKind.DiscField && disc is not null)
            {
                if (IsStillPresent(row, CadenzaBackupMapper.ToBackupDisc(disc, new Dictionary<int, Domain.Entities.Track[]>())))
                {
                    issues.Add(CadenzaNativeRestorePlanner.MetadataIssue(disc, null, row.Reason));
                }
                continue;
            }

            issues.Add(new CatalogRepairIssue(row.Reason, disc?.DiscIndex ?? row.ObservedDiscIndex,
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
