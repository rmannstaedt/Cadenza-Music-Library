using Microsoft.EntityFrameworkCore;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Filesystem;

namespace MusicLibrary.Infrastructure.Persistence;

public sealed class AudioStorageRootSynchronizer : IAudioStorageRootSynchronizer
{
    private readonly IDbContextFactory<MusicLibraryDbContext> dbContextFactory;

    public AudioStorageRootSynchronizer(IDbContextFactory<MusicLibraryDbContext> dbContextFactory)
    {
        this.dbContextFactory = dbContextFactory;
    }

    public Task SynchronizeAsync(
        IReadOnlyCollection<AudioStorageRoot> configuredRoots,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(configuredRoots);
        EnsureValidConfiguration(configuredRoots);

        return DbContextRetryExecutor.ExecuteAsync(
            dbContextFactory,
            dbContext => SynchronizeAttemptAsync(dbContext, configuredRoots, cancellationToken),
            cancellationToken);
    }

    private static async Task SynchronizeAttemptAsync(
        MusicLibraryDbContext dbContext,
        IReadOnlyCollection<AudioStorageRoot> configuredRoots,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var existingRoots = await dbContext.AudioStorageRoots.ToArrayAsync(cancellationToken);
        var rootsByKey = existingRoots.ToDictionary(root => root.Key, StringComparer.OrdinalIgnoreCase);
        var configuredRootKeys = configuredRoots
            .Select(root => root.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var existingRoot in existingRoots)
        {
            existingRoot.IsEnabled = configuredRootKeys.Contains(existingRoot.Key);
        }

        foreach (var configured in configuredRoots)
        {
            if (!rootsByKey.TryGetValue(configured.Key, out var entity))
            {
                entity = new AudioStorageRootEntity
                {
                    Key = configured.Key,
                    IsEnabled = true
                };
                dbContext.AudioStorageRoots.Add(entity);
                rootsByKey.Add(configured.Key, entity);
            }

            entity.DisplayName = configured.DisplayName;
            entity.RootPath = configured.RootPath;
            entity.Role = configured.Role;
            entity.PreferencePriority = configured.PreferencePriority;
            entity.IsEnabled = true;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static void EnsureValidConfiguration(IReadOnlyCollection<AudioStorageRoot> roots)
    {
        if (roots.Select(root => root.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count() != roots.Count
            || roots.Select(root => Path.GetFullPath(root.RootPath))
                .Distinct(StringComparer.OrdinalIgnoreCase).Count() != roots.Count)
        {
            throw new InvalidOperationException("Configured audio storage roots must have unique keys and paths.");
        }
    }
}
