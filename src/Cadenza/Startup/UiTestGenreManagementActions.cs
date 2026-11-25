using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Presentation.Services;
using Cadenza.Presentation.ViewModels;

namespace Cadenza;

// Supplies test-only catalog state to the real Manage Genres window when FlaUI starts the fixture host.
internal sealed class UiTestGenreManagementActions : IGenreManagementActions
{
    private GenreCatalogSnapshot catalog = GenreCatalogSnapshot.Default;
    private IReadOnlyList<AudioStorageBinding> bindings = [];

    public Task<GenreCatalogSnapshot?> ShowManageGenresAsync()
    {
        var editor = new ManageGenresViewModel(catalog, bindings, PrepareAsync, ApplyAsync);
        var window = new ManageGenresWindow(editor) { Owner = System.Windows.Application.Current.MainWindow };
        return Task.FromResult(window.ShowDialog() == true ? editor.CommittedCatalog : null);
    }

    private Task<GenreChangePreview> PrepareAsync(GenreChangeRequest request)
    {
        var key = request.Definition?.Key;
        var roots = bindings.Where(binding => binding.IsEnabled).Select(binding => binding.Root).ToArray();
        return Task.FromResult(GenreChangePlanner.Prepare(Guid.NewGuid(), request,
            new GenreChangeState(catalog, [], roots.Where(root => root.GenreKey == key).ToArray(),
                roots.Where(root => root.GenreKey != key).ToArray())));
    }

    private Task<GenreCatalogSnapshot> ApplyAsync(GenreChangePreview change)
    {
        var definition = change.Request.Definition;
        var disabled = (definition is { IsRetired: true } ? change.CurrentSources : change.ReleasedSources)
            .Select(root => root.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bindings = bindings.Select(binding => disabled.Contains(binding.Root.Key) ? binding with { IsEnabled = false } : binding)
            .Concat(change.AddedSources.Select((source, index) => new AudioStorageBinding(
                new AudioStorageRoot($"source-{change.OperationId:N}-{index}", AudioGenreStorageCatalog.GetTierName(source.Tier),
                    source.Path, source.Tier, 0) { GenreKey = definition?.Key }, true))).ToArray();
        if (definition is not null)
        {
            catalog = new GenreCatalogSnapshot(catalog.Definitions.Where(genre => genre.Key != definition.Key).Append(definition));
        }
        return Task.FromResult(catalog);
    }
}
