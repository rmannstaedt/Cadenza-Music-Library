using System.Collections.Concurrent;
using System.Collections.Frozen;
using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Application.Services;

public sealed class CatalogTrackTierConfidenceIndex
{
    private static readonly FrozenSet<AudioStorageRootRole> NoRoles =
        Array.Empty<AudioStorageRootRole>().ToFrozenSet();

    private readonly FrozenDictionary<int, AudioCatalogTrack> tracksById;
    private readonly FrozenDictionary<DiscRoleKey, CandidateSet> candidatesByDiscAndRole;
    private readonly ConcurrentDictionary<int, FrozenSet<AudioStorageRootRole>> confidentRolesByTrackId = new();

    public CatalogTrackTierConfidenceIndex(AudioLocationSnapshotState snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        tracksById = snapshot.CatalogTracks
            .GroupBy(track => track.TrackId)
            .ToFrozenDictionary(group => group.Key, group => group.First());
        candidatesByDiscAndRole = BuildCandidatesByDiscAndRole(snapshot);
    }

    public bool IncludesTrack(int? trackId, LibraryDataScope scope)
    {
        if (scope == LibraryDataScope.All || trackId is not int resolvedTrackId)
        {
            return true;
        }

        if (!tracksById.ContainsKey(resolvedTrackId))
        {
            return true;
        }

        return IncludesKnownTrack(resolvedTrackId, scope);
    }

    public IReadOnlySet<AudioStorageRootRole> GetConfidentMatchRoles(int trackId) =>
        confidentRolesByTrackId.GetOrAdd(trackId, FindConfidentMatchRoles);

    private bool IncludesKnownTrack(int trackId, LibraryDataScope scope)
    {
        var selectedRole = LibraryDataScopeClassifier.GetSelectedRootRole(scope)!.Value;
        var confidentRoles = GetConfidentMatchRoles(trackId);
        return confidentRoles.Count == 0 || confidentRoles.Contains(selectedRole);
    }

    private FrozenSet<AudioStorageRootRole> FindConfidentMatchRoles(int trackId)
    {
        if (!tracksById.TryGetValue(trackId, out var track))
        {
            return NoRoles;
        }

        var confidentRoles = Enum.GetValues<AudioStorageRootRole>()
            .Where(role =>
                candidatesByDiscAndRole.TryGetValue(new DiscRoleKey(track.DiscId, role), out var candidates)
                && CatalogAudioFileCandidateMatcher.FindBestMatch(track, candidates.Prepared) is not null)
            .ToFrozenSet();

        return confidentRoles.Count == 0 ? NoRoles : confidentRoles;
    }

    private static FrozenDictionary<DiscRoleKey, CandidateSet> BuildCandidatesByDiscAndRole(
        AudioLocationSnapshotState snapshot)
    {
        var roleByRootKey = snapshot.Roots.ToFrozenDictionary(
            root => root.Key,
            root => root.Role,
            StringComparer.OrdinalIgnoreCase);

        return snapshot.AudioFileLocations
            .Where(file => file.DiscLocation.CatalogDiscId.HasValue)
            .Where(file => LibraryDataScopeClassifier.IsActive(file.DiscLocation.Status))
            .Where(file => LibraryDataScopeClassifier.IsActive(file.Status))
            .Where(file => roleByRootKey.ContainsKey(file.DiscLocation.RootKey))
            .GroupBy(file => new DiscRoleKey(
                file.DiscLocation.CatalogDiscId!.Value,
                roleByRootKey[file.DiscLocation.RootKey]))
            .ToFrozenDictionary(
                group => group.Key,
                group => new CandidateSet(group
                    .OrderBy(file => file.PhysicalTrackIndex)
                    .ThenBy(file => file.RelativeFilePath, StringComparer.OrdinalIgnoreCase)
                    .Select(file => new CatalogAudioFileCandidate(
                        file.RelativeFilePath,
                        file.PhysicalTrackIndex))
                    .ToArray()));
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
