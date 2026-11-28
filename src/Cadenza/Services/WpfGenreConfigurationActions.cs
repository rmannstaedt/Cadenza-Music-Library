using System.Windows;
using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Presentation.ViewModels;
using Microsoft.Win32;

namespace Cadenza;

// Opens the configuration file pickers and routes approved changes through the modal review.
internal sealed class WpfGenreConfigurationActions(
    Func<string, Task> export,
    Func<string, Task<GenreConfigurationImportDraft>> readImport,
    Func<GenreConfigurationImportDraft, IReadOnlyDictionary<string, AudioStorageRootRole>, Task<GenreConfigurationFileReview>> reviewImport,
    Func<GenreConfigurationFileReview, GenreConfigurationApproval, Task<GenreCatalogSnapshot>> applyImport,
    Func<GenreConfiguration, Task<GenreConfigurationReview>> reviewReplacement,
    Func<GenreConfigurationApproval, Task<GenreCatalogSnapshot>> applyReplacement)
{
    public async Task<string?> ExportAsync(Window owner)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export Source Folders",
            Filter = "CSV files (*.csv)|*.csv",
            DefaultExt = ".csv",
            FileName = "cadenza-source-folders.csv"
        };
        if (dialog.ShowDialog(owner) != true)
        {
            return null;
        }
        await export(dialog.FileName);
        return dialog.FileName;
    }

    public async Task<GenreCatalogSnapshot?> ImportAsync(Window owner)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Import Source Folders",
            Filter = "CSV files (*.csv)|*.csv",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(owner) != true)
        {
            return null;
        }
        var import = await readImport(dialog.FileName);
        IReadOnlyDictionary<string, AudioStorageRootRole> mappings = new Dictionary<string, AudioStorageRootRole>();
        if (import.UnmatchedTierNames.Count > 0)
        {
            var mappingEditor = new GenreImportTierMappingViewModel(import);
            if (new GenreImportTierMappingWindow(mappingEditor, owner).ShowDialog() != true || mappingEditor.Mappings is not { } matched)
            {
                return null;
            }
            mappings = matched;
        }
        var fileReview = await reviewImport(import, mappings);
        var editor = new GenreConfigurationReviewViewModel(fileReview.Review, approved => applyImport(fileReview, approved));
        return new GenreConfigurationReviewWindow(editor, owner, "Review Source Folder Import").ShowDialog() == true
            ? editor.CommittedCatalog : null;
    }

    public async Task<GenreCatalogSnapshot?> ResetAsync(Window owner)
    {
        var review = await reviewReplacement(HistoricalGenreConfiguration.Create());
        var editor = new GenreConfigurationReviewViewModel(review, applyReplacement, showAllFolders: true);
        var window = new GenreConfigurationReviewWindow(editor, owner, "Review Original Genre Configuration", ExportAsync);
        return window.ShowDialog() == true ? editor.CommittedCatalog : null;
    }
}
