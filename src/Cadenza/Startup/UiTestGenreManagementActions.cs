using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Presentation.Services;
using Cadenza.Presentation.ViewModels;

namespace Cadenza;

// Supplies test-only catalog state to the real Manage Genres window when FlaUI starts the fixture host.
internal sealed class UiTestGenreManagementActions(IUserSettingsStore userSettings, IGenreConfigurationFile file) : IGenreManagementActions
{
    private GenreCatalogSnapshot catalog = GenreCatalogSnapshot.Default;
    private IReadOnlyList<AudioStorageBinding> bindings = [];

    public Task<GenreCatalogSnapshot?> ShowManageGenresAsync()
    {
        var editor = new ManageGenresViewModel(catalog, bindings, PrepareAsync, ApplyAsync);
        var window = new ManageGenresWindow(editor, userSettings, System.Windows.Application.Current.MainWindow,
            (_, labels) => Task.FromResult(catalog = catalog.WithTierLabels(labels)),
            (_, layout) => Task.FromResult(catalog = catalog.WithNavigation(layout)),
            new WpfGenreConfigurationActions(
                path => file.WriteAsync(path, new GenreConfigurationInventory(catalog, bindings), CancellationToken.None),
                ReviewImportAsync, ApplyImportAsync, desired => Task.FromResult(ReviewReplacement(desired)), ApplyReplacementAsync));
        return Task.FromResult(window.ShowDialog() == true ? editor.CommittedCatalog : null);
    }

    private async Task<GenreConfigurationFileReview> ReviewImportAsync(string path)
    {
        var imported = await file.ReadAsync(path, CancellationToken.None);
        var review = ReviewReplacement(imported.Configuration);
        return new GenreConfigurationFileReview(review, path, imported.Fingerprint);
    }

    private GenreConfigurationReview ReviewReplacement(GenreConfiguration desired) =>
        GenreConfigurationPlanner.Prepare(Guid.NewGuid(), desired, new(catalog, bindings), []);

    private async Task<GenreCatalogSnapshot> ApplyImportAsync(GenreConfigurationFileReview review, GenreConfigurationApproval approved)
    {
        if (await file.ReadFingerprintAsync(review.Path, CancellationToken.None) != review.Fingerprint)
        {
            throw new InvalidOperationException("The configuration file has changed. Import it again to review the current version.");
        }
        return await ApplyReplacementAsync(approved);
    }

    private Task<GenreCatalogSnapshot> ApplyReplacementAsync(GenreConfigurationApproval approved)
    {
        var desired = approved.Review.Desired;
        var active = desired.Genres.Select(genre => genre.Key).ToHashSet();
        var definitions = catalog.Definitions.Where(genre => !active.Contains(genre.Key)).Select(genre => genre with { IsRetired = true })
            .Concat(desired.Genres);
        var releases = approved.Review.ReleasedSources.Select(root => root.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bindings = bindings.Select(binding => releases.Contains(binding.Root.Key) ? binding with { IsEnabled = false } : binding)
            .Concat(approved.Review.AddedSources.Select((source, index) => new AudioStorageBinding(
                new AudioStorageRoot($"source-{approved.Review.OperationId:N}-{index}", desired.TierLabels.For(source.Folder.Tier),
                    source.Folder.Path, source.Folder.Tier, 0) { GenreKey = source.Genre }, true))).ToArray();
        catalog = new GenreCatalogSnapshot(definitions, desired.TierLabels, desired.UseDefaultLayout ? null : desired.Layout);
        return Task.FromResult(catalog);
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
            catalog = catalog.WithDefinitions(catalog.Definitions.Where(genre => genre.Key != definition.Key).Append(definition));
        }
        return Task.FromResult(catalog);
    }
}
