using Microsoft.EntityFrameworkCore;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;

namespace Cadenza.Infrastructure.Persistence;

// Applies local configuration to committed SQL roots while protecting observations and in-progress rename evidence.
public sealed class AudioStorageRootSynchronizer : IAudioStorageRootSynchronizer
{
    private readonly IDbContextFactory<CadenzaDbContext> dbContextFactory;

    public AudioStorageRootSynchronizer(IDbContextFactory<CadenzaDbContext> dbContextFactory)
    {
        this.dbContextFactory = dbContextFactory;
    }

    // Reads persisted bindings for final settings verification, including disabled root history.
    public Task<IReadOnlyList<AudioStorageBinding>> ReadCommittedBindingsAsync(
        CancellationToken cancellationToken = default) =>
        DbContextRetryExecutor.ExecuteAsync<IReadOnlyList<AudioStorageBinding>>(
            dbContextFactory,
            async dbContext =>
            {
                var roots = await GenreSourceRows.Query(dbContext)
                    .ToArrayAsync(cancellationToken);
                var enabled = roots.Where(root => root.Root.IsEnabled).Select(root => root.ToModel()).ToArray();
                EnsureValidConfiguration(enabled);
                return roots.Select(root => new AudioStorageBinding(root.ToModel(), root.Root.IsEnabled)).ToArray();
            },
            cancellationToken);

    // Reproduces historical root changes for compatibility and journal recovery fixtures.
    internal Task SynchronizeAsync(
        IReadOnlyCollection<AudioStorageRoot> configuredRoots,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(configuredRoots);
        EnsureValidConfiguration(configuredRoots);

        return DbContextRetryExecutor.ExecuteAsync(
            dbContextFactory,
            dbContext => SynchronizeAttemptAsync(dbContext, configuredRoots, restoreOnly: false, cancellationToken),
            cancellationToken);
    }

    // Restores only bindings consistent with every started journal entry that refers to the root.
    public Task RestoreJournalBindingsAsync(
        IReadOnlyCollection<AudioStorageRoot> configuredRoots,
        IReadOnlyCollection<AudioFolderOperationJournal> operations,
        CancellationToken cancellationToken = default)
    {
        var startedEntries = operations.SelectMany(operation => operation.Entries)
            .Where(entry => entry.State == AudioFolderOperationEntryState.Started)
            .ToLookup(entry => entry.RootKey, StringComparer.OrdinalIgnoreCase);
        var originalBindings = configuredRoots.Where(root => startedEntries.Contains(root.Key)
            && startedEntries[root.Key].All(entry =>
                AudioStorageRootBinding.MatchesJournaledPath(root.RootPath, entry.SourceRelativePath, entry.SourcePath)
                && AudioStorageRootBinding.MatchesJournaledPath(root.RootPath, entry.TargetRelativePath, entry.TargetPath)))
            .ToArray();
        return originalBindings.Length == 0
            ? Task.CompletedTask
            : DbContextRetryExecutor.ExecuteAsync(
                dbContextFactory,
                context => SynchronizeAttemptAsync(context, originalBindings, restoreOnly: true, cancellationToken),
                cancellationToken);
    }

    // Stages path releases and new bindings in one transaction so roots can swap paths without losing history.
    private static async Task SynchronizeAttemptAsync(
        CadenzaDbContext dbContext,
        IReadOnlyCollection<AudioStorageRoot> configuredRoots,
        bool restoreOnly,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await AudioLocationSqlLock.AcquireAsync(dbContext, "Exclusive", cancellationToken);
        var existingRoots = await dbContext.AudioStorageRoots.ToArrayAsync(cancellationToken);
        var rootsByKey = existingRoots.ToDictionary(root => root.Key, StringComparer.OrdinalIgnoreCase);
        var configuredByKey = configuredRoots.ToDictionary(root => root.Key, StringComparer.OrdinalIgnoreCase);
        var changedBindingIds = new List<int>();

        // Release every path that is about to change before enabling incoming paths, including swaps.
        foreach (var existing in existingRoots.Where(root => root.IsEnabled))
        {
            if (configuredByKey.TryGetValue(existing.Key, out var incoming)
                ? !PathsMatch(existing.RootPath, incoming.RootPath)
                : !restoreOnly)
            {
                existing.IsEnabled = false;
            }
        }
        await dbContext.SaveChangesAsync(cancellationToken);

        foreach (var configured in configuredRoots)
        {
            var configuredPath = AudioStorageRootBinding.Normalize(configured.RootPath);
            if (!rootsByKey.TryGetValue(configured.Key, out var entity))
            {
                if (restoreOnly)
                {
                    continue;
                }

                entity = new AudioStorageRootEntity
                {
                    Key = configured.Key,
                    IsEnabled = true
                };
                dbContext.AudioStorageRoots.Add(entity);
                rootsByKey.Add(configured.Key, entity);
            }
            else if (!PathsMatch(entity.RootPath, configuredPath))
            {
                changedBindingIds.Add(entity.Id);
                entity.LastSuccessfulScanUtc = null;
                entity.LastFailedScanUtc = null;
            }

            entity.DisplayName = configured.DisplayName;
            entity.RootPath = configuredPath;
            entity.Role = configured.Role;
            entity.PreferencePriority = configured.PreferencePriority;
            entity.IsEnabled = true;
        }

        if (changedBindingIds.Count > 0)
        {
            // Retain the inventory for review, but a scan of the new path must establish its trust.
            await dbContext.AudioFileLocations
                .Where(file => changedBindingIds.Contains(file.DiscFolderLocation.AudioStorageRootId))
                .ExecuteUpdateAsync(update => update
                    .SetProperty(file => file.Status, AudioLocationStatus.Stale)
                    .SetProperty(file => file.LastVerifiedUtc, (DateTime?)null), cancellationToken);
            await dbContext.DiscFolderLocations
                .Where(folder => changedBindingIds.Contains(folder.AudioStorageRootId))
                .ExecuteUpdateAsync(update => update
                    .SetProperty(folder => folder.Status, AudioLocationStatus.Stale)
                    .SetProperty(folder => folder.LastVerifiedUtc, (DateTime?)null), cancellationToken);
            if (!restoreOnly)
            {
                await NestedSourceObservations.MarkStaleAsync(dbContext,
                    existingRoots.Where(root => changedBindingIds.Contains(root.Id)).Select(root => root.RootPath),
                    existingRoots.Where(root => root.IsEnabled && !changedBindingIds.Contains(root.Id)).ToArray(),
                    cancellationToken);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static bool PathsMatch(string existing, string configured) =>
        AudioStorageRootBinding.TryNormalizeAbsolutePath(existing, out var normalized) && string.Equals(
            normalized, AudioStorageRootBinding.Normalize(configured),
            StringComparison.OrdinalIgnoreCase);

    internal static void EnsureValidConfiguration(IReadOnlyCollection<AudioStorageRoot> roots)
    {
        if (roots.Any(root => !Path.IsPathFullyQualified(root.RootPath)))
        {
            throw new InvalidOperationException("Configured audio storage roots require absolute paths.");
        }

        if (roots.Select(root => root.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count() != roots.Count
            || roots.Select(root => AudioStorageRootBinding.Normalize(root.RootPath))
                .Distinct(StringComparer.OrdinalIgnoreCase).Count() != roots.Count)
        {
            throw new InvalidOperationException("Configured audio storage roots must have unique keys and paths.");
        }
    }
}
