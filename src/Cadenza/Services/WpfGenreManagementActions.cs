using Cadenza.Application.Abstractions;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Presentation.Services;
using Cadenza.Presentation.ViewModels;

namespace Cadenza;

// Opens the modal editor with committed source bindings and returns after an approved change.
public sealed class WpfGenreManagementActions(GenreCatalog genres, IAudioStorageRootSynchronizer roots)
    : IGenreManagementActions
{
    public async Task<GenreCatalogSnapshot?> ShowManageGenresAsync()
    {
        var bindings = await roots.ReadCommittedBindingsAsync();
        var viewModel = new ManageGenresViewModel(genres.Current, bindings,
            request => genres.PreviewAsync(request, CancellationToken.None),
            async approved =>
            {
                await genres.ApplyAsync(approved, CancellationToken.None);
                return genres.Current;
            });
        var window = new ManageGenresWindow(viewModel) { Owner = System.Windows.Application.Current.MainWindow };
        return window.ShowDialog() == true ? viewModel.CommittedCatalog : null;
    }
}
