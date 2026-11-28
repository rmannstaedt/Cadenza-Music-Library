using Cadenza.Application.Abstractions;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Domain.Enums;
using Cadenza.Presentation.Services;
using Cadenza.Presentation.ViewModels;

namespace Cadenza;

// Supplies test-only catalog state to the real Manage Genres window when FlaUI starts the fixture host.
internal sealed class UiTestGenreManagementActions(IUserSettingsStore userSettings, IGenreConfigurationFile file,
    UiTestAudioLocationState locations) : IGenreManagementActions
{
    private GenreCatalogSnapshot catalog = GenreCatalogSnapshot.Default;
    private IReadOnlyList<AudioStorageBinding> bindings = locations.Current.Roots.Select(root =>
        new AudioStorageBinding(AudioGenreStorageCatalog.TryGetByRootKey(root.Key, out var scope)
            ? root with { GenreKey = new TrackGenre(scope!.GenreFilter) } : root, true)).ToArray();

    public Task<GenreManagementResult?> ShowManageGenresAsync()
    {
        var editor = new ManageGenresViewModel(ReadInventory(), PrepareAsync, ApplyAsync, () => Task.FromResult(ReadInventory()),
            (_, labels) => Task.FromResult(catalog = catalog.WithTierLabels(labels)),
            (_, layout) => Task.FromResult(catalog = catalog.WithNavigation(layout)));
        var window = new ManageGenresWindow(editor, userSettings, System.Windows.Application.Current.MainWindow,
            new WpfGenreConfigurationActions(
                path => file.WriteAsync(path, ReadInventory(), CancellationToken.None),
                ReadImportAsync, ReviewImportAsync, ApplyImportAsync,
                desired => Task.FromResult(ReviewReplacement(desired)), ApplyReplacementAsync));
        window.ShowDialog();
        return Task.FromResult(editor.CommittedResult);
    }

    private GenreConfigurationInventory ReadInventory() => new(catalog, bindings);

    private async Task<GenreConfigurationImportDraft> ReadImportAsync(string path) =>
        GenreConfigurationImportPlanner.Prepare(path, await file.ReadAsync(path, CancellationToken.None), catalog);

    private Task<GenreConfigurationFileReview> ReviewImportAsync(GenreConfigurationImportDraft draft,
        IReadOnlyDictionary<string, AudioStorageRootRole> mappings) => Task.FromResult(new GenreConfigurationFileReview(
            ReviewReplacement(GenreConfigurationImportPlanner.Resolve(draft, mappings)), draft.Path, draft.File.Fingerprint));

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
