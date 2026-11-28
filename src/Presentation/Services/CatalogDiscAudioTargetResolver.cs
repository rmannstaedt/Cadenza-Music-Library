using System.IO;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Services;

namespace Cadenza.Presentation.Services;

// Distinguishes a folder target, a credible file match, and the first-file fallback reported by catalog actions.
public enum CatalogDiscAudioTargetResolution
{
    Folder,
    CredibleFileMatch,
    FirstFileFallback
}

// Carries the resolved occurrence and file, plus confidence evidence for playback and Folder Tree navigation.
public sealed record CatalogDiscAudioTarget(
    int DiscId,
    int DiscIndex,
    string? GenreFilter,
    string RootKey,
    string FolderPath,
    string RelativeFolderPath,
    string? SelectedFilePath,
    string? SelectedRelativeFilePath,
    CatalogDiscAudioTargetResolution Resolution,
    bool DiscSpansActiveStorageRoles);

// Resolves an explicit catalog audio action from retained tier evidence before any platform handoff.
public static class CatalogDiscAudioTargetResolver
{
    // Reports whether the disc has active occurrences in multiple roles for scope uncertainty messages.
    public static bool DiscSpansActiveStorageRoles(
        AudioLocationSnapshotState state,
        int discId)
    {
        ArgumentNullException.ThrowIfNull(state);

        return DiscSpansActiveStorageRolesCore(state, discId, BuildRootsByKey(state));
    }

    // Resolves a preferred eligible folder for reveal independently of track-specific filename evidence.
    public static CatalogDiscAudioTarget? ResolveFolder(
        AudioLocationSnapshotState state,
        int discId,
        LibraryDataScope dataScope = LibraryDataScope.All) =>
        ResolveFolderCore(state, discId, dataScope);

    // Resolves the disc playback target using the selected scope and the disc's available track context.
    public static CatalogDiscAudioTarget? ResolvePlayable(
        AudioLocationSnapshotState state,
        int discId,
        LibraryDataScope dataScope = LibraryDataScope.All) =>
        ResolvePlayable(state, discId, trackId: null, dataScope);

    // Compares filename candidates across eligible occurrences, preserving priority on ties and falling back to the first file.
    public static CatalogDiscAudioTarget? ResolvePlayable(
        AudioLocationSnapshotState state,
        int discId,
        int? trackId,
        LibraryDataScope dataScope = LibraryDataScope.All,
        bool includeSourcesWithoutGenre = false)
    {
        var rootsByKey = BuildRootsByKey(state);
        var discSpansActiveStorageRoles = DiscSpansActiveStorageRolesCore(
            state,
            discId,
            rootsByKey);
        var locations = ResolveEligibleLocations(state, discId, dataScope, rootsByKey)
            .Select(location => CreateResolvedLocation(location, rootsByKey, includeSourcesWithoutGenre))
            .Where(location => location is not null)
            .Select(location => location!)
            .ToArray();
        var selectedRootRole = LibraryDataScopeClassifier.GetSelectedRootRole(dataScope);
        var catalogTrack = trackId.HasValue
            ? state.CatalogTracks.FirstOrDefault(track =>
                track.DiscId == discId && track.TrackId == trackId.Value)
            : null;

        var candidates = locations
            .SelectMany(location => state.AudioFileLocations
                .Where(file => file.DiscLocation.CatalogDiscId == discId)
                .Where(file => string.Equals(
                    file.DiscLocation.RootKey,
                    location.Location.RootKey,
                    StringComparison.OrdinalIgnoreCase))
                .Where(file => string.Equals(
                    file.DiscLocation.RelativeFolderPath,
                    location.Location.RelativeFolderPath,
                    StringComparison.OrdinalIgnoreCase))
                .Where(file => PathRevealEligibility.CanReveal(file.Status))
                .Where(file => !selectedRootRole.HasValue
                    || LibraryDataScopeClassifier.IsActive(file.Status))
                .OrderBy(file => file.PhysicalTrackIndex)
                .ThenBy(file => file.RelativeFilePath, StringComparer.OrdinalIgnoreCase)
                .Select(file => new ResolvedFileCandidate(location, file)))
            .ToArray();
        if (candidates.Length == 0)
        {
            return null;
        }

        var match = catalogTrack is null
            ? null
            : CatalogAudioFileCandidateMatcher.FindBestMatch(
                catalogTrack,
                candidates
                    .Select(candidate => new CatalogAudioFileCandidate(
                        candidate.File.RelativeFilePath,
                        candidate.File.PhysicalTrackIndex))
                    .ToArray());
        var selected = match is null ? candidates[0] : candidates[match.CandidateIndex];
        return CreateTarget(
            selected.Location,
            selected.File,
            match is null
                ? CatalogDiscAudioTargetResolution.FirstFileFallback
                : CatalogDiscAudioTargetResolution.CredibleFileMatch,
            discSpansActiveStorageRoles);
    }

    private static CatalogDiscAudioTarget? ResolveFolderCore(
        AudioLocationSnapshotState state,
        int discId,
        LibraryDataScope dataScope)
    {
        var rootsByKey = BuildRootsByKey(state);
        var discSpansActiveStorageRoles = DiscSpansActiveStorageRolesCore(
            state,
            discId,
            rootsByKey);
        var locations = ResolveEligibleLocations(state, discId, dataScope, rootsByKey);

        foreach (var location in locations)
        {
            var resolved = CreateResolvedLocation(location, rootsByKey);
            if (resolved is null)
            {
                continue;
            }

            return CreateTarget(
                resolved,
                file: null,
                CatalogDiscAudioTargetResolution.Folder,
                discSpansActiveStorageRoles);
        }

        return null;
    }

    private static IReadOnlyDictionary<string, AudioStorageRoot> BuildRootsByKey(
        AudioLocationSnapshotState state) =>
        state.Roots.ToDictionary(root => root.Key, StringComparer.OrdinalIgnoreCase);

    private static bool DiscSpansActiveStorageRolesCore(
        AudioLocationSnapshotState state,
        int discId,
        IReadOnlyDictionary<string, AudioStorageRoot> rootsByKey) =>
        state.DiscLocations
            .Where(location => location.CatalogDiscId == discId)
            .Where(location => LibraryDataScopeClassifier.IsActive(location.Status))
            .Where(location => rootsByKey.TryGetValue(location.RootKey, out var root) && !root.IsUnavailable)
            .Select(location => rootsByKey[location.RootKey].Role)
            .Distinct()
            .Take(2)
            .Count() > 1;

    private static IOrderedEnumerable<AudioDiscLocationObservation> ResolveEligibleLocations(
        AudioLocationSnapshotState state,
        int discId,
        LibraryDataScope dataScope,
        IReadOnlyDictionary<string, AudioStorageRoot> rootsByKey)
    {
        var selectedRootRole = LibraryDataScopeClassifier.GetSelectedRootRole(dataScope);
        return state.DiscLocations
            .Where(location => location.CatalogDiscId == discId)
            .Where(location => PathRevealEligibility.CanReveal(location.Status))
            .Where(location => rootsByKey.TryGetValue(location.RootKey, out var root) && !root.IsUnavailable)
            .Where(location => !selectedRootRole.HasValue
                || rootsByKey[location.RootKey].Role == selectedRootRole.Value)
            .Where(location => !selectedRootRole.HasValue
                || LibraryDataScopeClassifier.IsActive(location.Status))
            .OrderBy(location => rootsByKey[location.RootKey].PreferencePriority)
            .ThenBy(location => location.RelativeFolderPath, StringComparer.OrdinalIgnoreCase)
            .ThenBy(location => location.RootKey, StringComparer.OrdinalIgnoreCase);
    }

    private static ResolvedLocation? CreateResolvedLocation(
        AudioDiscLocationObservation location,
        IReadOnlyDictionary<string, AudioStorageRoot> rootsByKey,
        bool includeSourcesWithoutGenre = false)
    {
        var root = rootsByKey[location.RootKey];
        var genre = root.GenreKey?.Key;
        if (genre is null && AudioGenreStorageCatalog.TryGetByRootKey(location.RootKey, out var legacy))
        {
            genre = legacy?.GenreFilter;
        }

        return genre is null && !includeSourcesWithoutGenre ? null : new ResolvedLocation(location, root, genre);
    }

    private static CatalogDiscAudioTarget CreateTarget(
        ResolvedLocation location,
        AudioFileLocationObservation? file,
        CatalogDiscAudioTargetResolution resolution,
        bool discSpansActiveStorageRoles)
    {
        var folderPath = Path.Combine(
            location.Root.RootPath,
            location.Location.RelativeFolderPath);
        return new CatalogDiscAudioTarget(
            location.Location.CatalogDiscId!.Value,
            location.Location.ObservedDiscIndex,
            location.GenreFilter,
            location.Location.RootKey,
            folderPath,
            location.Location.RelativeFolderPath,
            file is null ? null : Path.Combine(folderPath, file.RelativeFilePath),
            file?.RelativeFilePath,
            resolution,
            discSpansActiveStorageRoles);
    }

    // Associates a retained occurrence with the enabled root and genre used to route the resolved target.
    private sealed record ResolvedLocation(
        AudioDiscLocationObservation Location,
        AudioStorageRoot Root,
        string? GenreFilter);

    // Keeps a file candidate tied to its occurrence while matching across multiple folders or roles.
    private sealed record ResolvedFileCandidate(
        ResolvedLocation Location,
        AudioFileLocationObservation File);
}
