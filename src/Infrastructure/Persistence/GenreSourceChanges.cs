using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Microsoft.EntityFrameworkCore;

namespace Cadenza.Infrastructure.Persistence;

// Applies source handovers inside either genre transaction while retaining prior root observations.
internal static class GenreSourceChanges
{
    public static async Task ApplyAsync(CadenzaDbContext context, Guid operationId,
        IReadOnlyList<AudioStorageRoot> releases, IReadOnlyList<GenreConfigurationSource> additions,
        IReadOnlyList<AudioStorageRoot> overlapping, GenreSourceAvailabilityCheck? availability,
        CancellationToken cancellationToken)
    {
        var releasedKeys = releases.Select(source => source.Key).ToArray();
        if (releasedKeys.Length > 0)
        {
            var released = await context.AudioStorageRoots.Where(root => releasedKeys.Contains(root.Key)).ToArrayAsync(cancellationToken);
            var releasedIds = released.Select(root => root.Id).ToArray();
            var bindings = await context.GenreSourceBindings.Where(binding => releasedIds.Contains(binding.AudioStorageRootId))
                .ToArrayAsync(cancellationToken);
            foreach (var root in released)
            {
                root.IsEnabled = false;
            }
            foreach (var binding in bindings)
            {
                binding.LegacyFolderName = null;
            }
            // Release all old ownership before adding new bindings so a configuration can swap paths.
            await context.SaveChangesAsync(cancellationToken);
        }

        if (additions.Count == 0)
        {
            return;
        }

        var added = additions.Select((source, index) => new AudioStorageRootEntity
        {
            Key = $"source-{operationId:N}-{index}",
            RootPath = source.Folder.Path,
            Role = source.Folder.Tier,
            DisplayName = AudioGenreStorageCatalog.GetTierName(source.Folder.Tier),
            PreferencePriority = source.Folder.Tier switch
            {
                AudioStorageRootRole.Curated => 0,
                AudioStorageRootRole.Secondary => 1,
                _ => 2
            },
            IsEnabled = true,
            LastFailedScanUtc = availability?.UnavailablePaths.Contains(source.Folder.Path) == true ? availability.CheckedAtUtc : null
        }).ToArray();

        context.AudioStorageRoots.AddRange(added);
        await context.SaveChangesAsync(cancellationToken);
        var overlappingKeys = overlapping.Select(source => source.Key).ToArray();
        if (overlappingKeys.Length > 0)
        {
            var retained = await context.AudioStorageRoots.AsNoTracking()
                .Where(root => root.IsEnabled && overlappingKeys.Contains(root.Key)).ToArrayAsync(cancellationToken);
            await NestedSourceObservations.MarkStaleAsync(context, added.Select(root => root.RootPath), retained, cancellationToken);
        }
        for (var index = 0; index < added.Length; index++)
        {
            if (additions[index].Genre is { } genre)
            {
                context.GenreSourceBindings.Add(new GenreSourceBinding { AudioStorageRootId = added[index].Id, Genre = genre });
            }
        }
    }
}
