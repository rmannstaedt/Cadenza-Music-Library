using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Presentation.Services;
using Cadenza.Presentation.ViewModels;

namespace Cadenza;

// Opens the modal editor with committed source bindings and returns after an approved change.
public sealed class WpfGenreManagementActions(GenreCatalog genres, IUserSettingsStore userSettings,
    GenreConfigurationWorkflow workflow)
    : IGenreManagementActions
{
    public async Task<GenreCatalogSnapshot?> ShowManageGenresAsync()
    {
        var inventory = await workflow.LoadForManagementAsync(CancellationToken.None);
        var viewModel = new ManageGenresViewModel(inventory.Catalog, inventory.Bindings,
            request => genres.PreviewAsync(request, CancellationToken.None),
            async approved =>
            {
                await genres.ApplyAsync(approved, CancellationToken.None);
                return genres.Current;
            });
        var window = new ManageGenresWindow(viewModel, userSettings, System.Windows.Application.Current.MainWindow,
            (expected, desired) => genres.SetTierLabelsAsync(expected, desired, CancellationToken.None),
            (expected, desired) => genres.SetNavigationAsync(expected, desired, CancellationToken.None),
            new WpfGenreConfigurationActions(
                path => workflow.ExportAsync(path, CancellationToken.None),
                path => workflow.ReviewImportAsync(path, CancellationToken.None),
                (file, approved) => workflow.ApplyImportAsync(file, approved, CancellationToken.None),
                desired => workflow.ReviewAsync(desired, CancellationToken.None),
                approved => workflow.ApplyAsync(approved, CancellationToken.None)));
        return window.ShowDialog() == true ? viewModel.CommittedCatalog : null;
    }
}
