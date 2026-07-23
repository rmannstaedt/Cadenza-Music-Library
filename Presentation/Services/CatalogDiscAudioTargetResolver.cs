using System.IO;
using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Presentation.Services;

public sealed record CatalogDiscAudioTarget(
    int DiscId,
    int DiscIndex,
    string GenreFilter,
    string RootKey,
    string FolderPath,
    string RelativeFolderPath,
    string? FirstFilePath,
    string? FirstRelativeFilePath);

public static class CatalogDiscAudioTargetResolver
{
    public static CatalogDiscAudioTarget? ResolveFolder(
        AudioLocationSnapshotState state,
        int discId,
        LibraryDataScope dataScope = LibraryDataScope.All) =>
        Resolve(state, discId, dataScope, requirePhysicalFile: false);

    public static CatalogDiscAudioTarget? ResolvePlayable(
        AudioLocationSnapshotState state,
        int discId,
        LibraryDataScope dataScope = LibraryDataScope.All) =>
        Resolve(state, discId, dataScope, requirePhysicalFile: true);

    private static CatalogDiscAudioTarget? Resolve(
        AudioLocationSnapshotState state,
        int discId,
        LibraryDataScope dataScope,
        bool requirePhysicalFile)
    {
        var selectedRootRole = LibraryDataScopeClassifier.GetSelectedRootRole(dataScope);
        var rootsByKey = state.Roots.ToDictionary(
            root => root.Key,
            StringComparer.OrdinalIgnoreCase);
        var locations = state.DiscLocations
            .Where(location => location.CatalogDiscId == discId)
            .Where(location => PathRevealEligibility.CanReveal(location.Status))
            .Where(location => rootsByKey.ContainsKey(location.RootKey))
            .Where(location => !selectedRootRole.HasValue
                || rootsByKey[location.RootKey].Role == selectedRootRole.Value)
            .Where(location => !selectedRootRole.HasValue
                || LibraryDataScopeClassifier.IsActive(location.Status))
            .OrderBy(location => rootsByKey[location.RootKey].PreferencePriority)
            .ThenBy(location => location.RelativeFolderPath, StringComparer.OrdinalIgnoreCase);

        foreach (var location in locations)
        {
            if (!AudioGenreStorageCatalog.TryGetByRootKey(location.RootKey, out var scope)
                || scope is null)
            {
                continue;
            }

            var firstFile = state.AudioFileLocations
                .Where(file => file.DiscLocation.CatalogDiscId == discId)
                .Where(file => string.Equals(
                    file.DiscLocation.RootKey,
                    location.RootKey,
                    StringComparison.OrdinalIgnoreCase))
                .Where(file => string.Equals(
                    file.DiscLocation.RelativeFolderPath,
                    location.RelativeFolderPath,
                    StringComparison.OrdinalIgnoreCase))
                .Where(file => PathRevealEligibility.CanReveal(file.Status))
                .Where(file => !selectedRootRole.HasValue
                    || LibraryDataScopeClassifier.IsActive(file.Status))
                .OrderBy(file => file.PhysicalTrackIndex)
                .ThenBy(file => file.RelativeFilePath, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
            if (requirePhysicalFile && firstFile is null)
            {
                continue;
            }

            var root = rootsByKey[location.RootKey];
            var folderPath = Path.Combine(root.RootPath, location.RelativeFolderPath);
            return new CatalogDiscAudioTarget(
                discId,
                location.ObservedDiscIndex,
                scope.GenreFilter,
                location.RootKey,
                folderPath,
                location.RelativeFolderPath,
                firstFile is null
                    ? null
                    : Path.Combine(folderPath, firstFile.RelativeFilePath),
                firstFile?.RelativeFilePath);
        }

        return null;
    }
}
