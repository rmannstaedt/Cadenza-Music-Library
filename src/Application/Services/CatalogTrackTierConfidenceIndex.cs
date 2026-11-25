using System.Collections.Concurrent;
using System.Collections.Frozen;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;

namespace Cadenza.Application.Services;

public sealed class CatalogTrackTierConfidenceIndex
{
    private static readonly AudioStorageRootRole[] StorageRoles = Enum.GetValues<AudioStorageRootRole>();
    private static readonly FrozenSet<AudioStorageRootRole> NoRoles =
        Array.Empty<AudioStorageRootRole>().ToFrozenSet();

    private readonly FrozenDictionary<int, AudioCatalogTrack> tracksById;
    private readonly FrozenDictionary<DiscRoleKey, CandidateSet> candidatesByDiscAndRole;
    private readonly ConcurrentDictionary<int, FrozenSet<AudioStorageRootRole>> confidentRolesByTrackId = new();

    public CatalogTrackTierConfidenceIndex(AudioLocationSnapshotState snapshot)
        : this((snapshot ?? throw new ArgumentNullException(nameof(snapshot))).CatalogTracks, GetActiveCandidates(snapshot))
    {
    }

    internal CatalogTrackTierConfidenceIndex(
        IEnumerable<AudioCatalogTrack> catalogTracks,
        IEnumerable<CatalogTierFileCandidate> files)
    {
        tracksById = catalogTracks
            .GroupBy(track => track.TrackId)
            .ToFrozenDictionary(group => group.Key, group => group.First());
        candidatesByDiscAndRole = files
            .GroupBy(file => new DiscRoleKey(file.DiscId, file.Role))
            .ToFrozenDictionary(
                group => group.Key,
                group => new CandidateSet(group
                    .OrderBy(file => file.PhysicalTrackIndex)
                    .ThenBy(file => file.RelativeFilePath, StringComparer.OrdinalIgnoreCase)
                    .Select(file => new CatalogAudioFileCandidate(file.RelativeFilePath, file.PhysicalTrackIndex))
                    .ToArray()));
    }

    public bool IncludesTrack(int? trackId, LibraryDataScope scope)
    {
        if (scope == LibraryDataScope.All || trackId is not int resolvedTrackId)
        {
            return true;
        }

        if (!tracksById.TryGetValue(resolvedTrackId, out var track))
        {
            return true;
        }

        return IncludesKnownTrack(track, scope);
    }

    public IReadOnlySet<AudioStorageRootRole> GetConfidentMatchRoles(int trackId) =>
        confidentRolesByTrackId.GetOrAdd(trackId, FindConfidentMatchRoles);

    private bool IncludesKnownTrack(AudioCatalogTrack track, LibraryDataScope scope)
    {
        var selectedRole = LibraryDataScopeClassifier.GetSelectedRootRole(scope)!.Value;
        // Only a confident match outside this role can exclude the track.
        if (!HasCandidatesInOtherTiers(track.DiscId, selectedRole))
        {
            return true;
        }

        var confidentRoles = GetConfidentMatchRoles(track.TrackId);
        return confidentRoles.Count == 0 || confidentRoles.Contains(selectedRole);
    }

    private bool HasCandidatesInOtherTiers(int discId, AudioStorageRootRole selectedRole)
    {
        foreach (var role in StorageRoles)
        {
            if (role != selectedRole && candidatesByDiscAndRole.ContainsKey(new DiscRoleKey(discId, role)))
            {
                return true;
            }
        }

        return false;
    }

    private FrozenSet<AudioStorageRootRole> FindConfidentMatchRoles(int trackId)
    {
        if (!tracksById.TryGetValue(trackId, out var track))
        {
            return NoRoles;
        }

        var confidentRoles = StorageRoles
            .Where(role =>
                candidatesByDiscAndRole.TryGetValue(new DiscRoleKey(track.DiscId, role), out var candidates)
                && CatalogAudioFileCandidateMatcher.FindBestMatch(track, candidates.Prepared) is not null)
            .ToFrozenSet();

        return confidentRoles.Count == 0 ? NoRoles : confidentRoles;
    }

    private static IEnumerable<CatalogTierFileCandidate> GetActiveCandidates(
        AudioLocationSnapshotState snapshot)
    {
        var roleByRootKey = snapshot.Roots.ToFrozenDictionary(
            root => root.Key,
            root => root.Role,
            StringComparer.OrdinalIgnoreCase);

        foreach (var file in snapshot.AudioFileLocations)
        {
            if (file.DiscLocation.CatalogDiscId is int discId
                && LibraryDataScopeClassifier.IsActive(file.DiscLocation.Status)
                && LibraryDataScopeClassifier.IsActive(file.Status)
                && roleByRootKey.TryGetValue(file.DiscLocation.RootKey, out var role))
            {
                yield return new CatalogTierFileCandidate(discId, role, file.RelativeFilePath, file.PhysicalTrackIndex);
            }
        }
    }

    private sealed class CandidateSet
    {
        private readonly Lazy<CatalogAudioFileCandidateMatcher.PreparedCatalogAudioFileCandidate[]> prepared;

        public CandidateSet(CatalogAudioFileCandidate[] candidates)
        {
            prepared = new Lazy<CatalogAudioFileCandidateMatcher.PreparedCatalogAudioFileCandidate[]>(
                () => CatalogAudioFileCandidateMatcher.PrepareCandidates(candidates),
                LazyThreadSafetyMode.ExecutionAndPublication);
        }

        public IReadOnlyList<CatalogAudioFileCandidateMatcher.PreparedCatalogAudioFileCandidate> Prepared =>
            prepared.Value;
    }

    private readonly record struct DiscRoleKey(int DiscId, AudioStorageRootRole Role);
}
