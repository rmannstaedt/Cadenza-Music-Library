using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Presentation.Services;
using Cadenza.Presentation.ViewModels;

namespace Cadenza;

// Returns the latest committed catalog and source bindings when Manage Genres closes.
public sealed class WpfGenreManagementActions(GenreCatalog genres, IUserSettingsStore userSettings,
    GenreConfigurationWorkflow workflow)
    : IGenreManagementActions
{
    public async Task<GenreManagementResult?> ShowManageGenresAsync()
    {
        Task<GenreConfigurationInventory> LoadInventoryAsync() => workflow.LoadForManagementAsync(CancellationToken.None);

        var viewModel = new ManageGenresViewModel(await LoadInventoryAsync(),
            request => genres.PreviewAsync(request, CancellationToken.None),
            async approved =>
            {
                await genres.ApplyAsync(approved, CancellationToken.None);
                return genres.Current;
            }, LoadInventoryAsync,
            (expected, desired) => genres.SetTierLabelsAsync(expected, desired, CancellationToken.None),
            (expected, desired) => genres.SetNavigationAsync(expected, desired, CancellationToken.None));
        var window = new ManageGenresWindow(viewModel, userSettings, System.Windows.Application.Current.MainWindow,
            new WpfGenreConfigurationActions(
                path => workflow.ExportAsync(path, CancellationToken.None),
                path => workflow.ReadImportAsync(path, CancellationToken.None),
                (draft, mappings) => workflow.ReviewImportAsync(draft, mappings, CancellationToken.None),
                (file, approved) => workflow.ApplyImportAsync(file, approved, CancellationToken.None),
                desired => workflow.ReviewAsync(desired, CancellationToken.None),
                approved => workflow.ApplyAsync(approved, CancellationToken.None)));
        window.ShowDialog();
        return viewModel.CommittedResult;
    }
}
