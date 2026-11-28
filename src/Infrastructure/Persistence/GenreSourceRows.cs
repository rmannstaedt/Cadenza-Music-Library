using Cadenza.Application.Filesystem;
using Cadenza.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Cadenza.Infrastructure.Persistence;

// Reads roots together with their genre associations without replacing their observation identities.
internal static class GenreSourceRows
{
    public static IQueryable<Row> Query(CadenzaDbContext context, bool enabledOnly = false) =>
        from root in context.AudioStorageRoots.AsNoTracking()
        where !enabledOnly || root.IsEnabled
        join source in context.GenreSourceBindings.AsNoTracking() on root.Id equals source.AudioStorageRootId into matches
        from source in matches.DefaultIfEmpty()
        orderby root.PreferencePriority, root.Id
        select new Row(root, source);

    // Holds the persisted binding and the legacy scope for initial fixtures created without migrations.
    internal sealed record Row(AudioStorageRootEntity Root, GenreSourceBinding? Binding)
    {
        public AudioStorageRoot ToModel()
        {
            AudioGenreStorageCatalog.TryGetByRootKey(Root.Key, out var legacy);
            return Root.ToModel() with
            {
                GenreKey = Binding is not null ? Binding.Genre
                    : legacy is not null ? new TrackGenre(legacy.GenreFilter) : null,
                LegacyFolderName = Binding is not null ? Binding.LegacyFolderName : legacy?.FolderName
            };
        }
    }
}
