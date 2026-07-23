using System.Collections.Frozen;

namespace MusicLibrary.Application.Filesystem;

public enum LibraryDataScope
{
    All,
    Prime,
    New,
    SecondSort
}

public sealed class LibraryDataScopeMembership
{
    internal LibraryDataScopeMembership(
        LibraryDataScope scope,
        FrozenSet<int> catalogDiscIds,
        FrozenSet<int> allCatalogDiscIds,
        AudioStorageRootRole? selectedRootRole,
        bool includesOrphanUnresolvedEvidence)
    {
        Scope = scope;
        CatalogDiscIds = catalogDiscIds;
        this.allCatalogDiscIds = allCatalogDiscIds;
        SelectedRootRole = selectedRootRole;
        IncludesOrphanUnresolvedEvidence = includesOrphanUnresolvedEvidence;
    }

    public LibraryDataScope Scope { get; }

    public IReadOnlySet<int> CatalogDiscIds { get; }

    public AudioStorageRootRole? SelectedRootRole { get; }

    public bool IncludesOrphanUnresolvedEvidence { get; }

    public bool IncludesCatalogDisc(int discId) => CatalogDiscIds.Contains(discId);

    public bool IncludesLocationEvidence(AudioDiscLocationObservation location)
    {
        ArgumentNullException.ThrowIfNull(location);

        return IncludesLocationEvidence(
            location.CatalogDiscId,
            LibraryDataScopeClassifier.IsUnresolved(location.Status));
    }

    public bool IncludesLocationEvidence(AudioFileLocationObservation location)
    {
        ArgumentNullException.ThrowIfNull(location);

        return IncludesLocationEvidence(
            location.DiscLocation.CatalogDiscId,
            LibraryDataScopeClassifier.IsUnresolved(location.DiscLocation.Status)
                || LibraryDataScopeClassifier.IsUnresolved(location.Status));
    }

    private readonly FrozenSet<int> allCatalogDiscIds;

    private bool IncludesLocationEvidence(int? catalogDiscId, bool isUnresolved)
    {
        if (Scope == LibraryDataScope.All)
        {
            return true;
        }

        if (Scope == LibraryDataScope.New && isUnresolved)
        {
            return true;
        }

        if (catalogDiscId is int discId)
        {
            if (CatalogDiscIds.Contains(discId))
            {
                return true;
            }

            return IncludesOrphanUnresolvedEvidence
                && !allCatalogDiscIds.Contains(discId)
                && isUnresolved;
        }

        return IncludesOrphanUnresolvedEvidence && isUnresolved;
    }
}

public static class LibraryDataScopeClassifier
{
    public static LibraryDataScopeMembership Classify(
        AudioLocationSnapshotState snapshot,
        LibraryDataScope scope)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        var catalogDiscIds = snapshot.CatalogTracks
            .Select(track => track.DiscId)
            .ToFrozenSet();

        if (scope == LibraryDataScope.All)
        {
            return CreateMembership(scope, catalogDiscIds, catalogDiscIds);
        }

        var roleByRootKey = snapshot.Roots.ToFrozenDictionary(
            root => root.Key,
            root => root.Role,
            StringComparer.OrdinalIgnoreCase);
        var activeRolesByDiscId = new Dictionary<int, HashSet<AudioStorageRootRole>>();

        foreach (var location in snapshot.DiscLocations)
        {
            if (location.CatalogDiscId is not int catalogDiscId
                || !catalogDiscIds.Contains(catalogDiscId)
                || !IsActive(location.Status)
                || !roleByRootKey.TryGetValue(location.RootKey, out var role))
            {
                continue;
            }

            if (!activeRolesByDiscId.TryGetValue(catalogDiscId, out var roles))
            {
                roles = [];
                activeRolesByDiscId.Add(catalogDiscId, roles);
            }

            roles.Add(role);
        }

        var selectedRootRole = GetSelectedRootRole(scope);
        var includedDiscIds = catalogDiscIds
            .Where(discId => IsIncluded(
                scope,
                selectedRootRole,
                activeRolesByDiscId.GetValueOrDefault(discId)))
            .ToFrozenSet();

        return CreateMembership(scope, includedDiscIds, catalogDiscIds);
    }

    public static bool IsActive(AudioLocationStatus status) =>
        status is AudioLocationStatus.Known;

    public static bool IsUnresolved(AudioLocationStatus status) =>
        status is AudioLocationStatus.Unverified
            or AudioLocationStatus.Stale
            or AudioLocationStatus.Missing;

    public static AudioStorageRootRole? GetSelectedRootRole(LibraryDataScope scope) => scope switch
    {
        LibraryDataScope.All => null,
        LibraryDataScope.Prime => AudioStorageRootRole.Curated,
        LibraryDataScope.New => AudioStorageRootRole.Staging,
        LibraryDataScope.SecondSort => AudioStorageRootRole.Secondary,
        _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, "Unsupported library data scope.")
    };

    private static bool IsIncluded(
        LibraryDataScope scope,
        AudioStorageRootRole? selectedRootRole,
        IReadOnlySet<AudioStorageRootRole>? activeRoles)
    {
        if (scope == LibraryDataScope.New && (activeRoles is null || activeRoles.Count == 0))
        {
            return true;
        }

        return selectedRootRole.HasValue
            && activeRoles?.Contains(selectedRootRole.Value) == true;
    }

    private static LibraryDataScopeMembership CreateMembership(
        LibraryDataScope scope,
        FrozenSet<int> catalogDiscIds,
        FrozenSet<int> allCatalogDiscIds) =>
        new(
            scope,
            catalogDiscIds,
            allCatalogDiscIds,
            GetSelectedRootRole(scope),
            scope is LibraryDataScope.New or LibraryDataScope.All);
}
