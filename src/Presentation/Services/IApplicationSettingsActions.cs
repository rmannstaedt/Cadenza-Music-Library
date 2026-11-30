namespace Cadenza.Presentation.Services;

using Cadenza.Application.Filesystem;
using Cadenza.Application.Models;

// Lets the workspace invoke native-backup UI flows without depending on WPF dialogs.
public interface ILibraryBackupActions
{
    // Starts an explicit export so the user can choose where to save the native backup.
    Task ExportLibraryBackupAsync();

    // Runs the replacement review and reports whether the workspace needs to reload the catalog.
    Task<bool> ReplaceLibraryFromBackupAsync();

    // Runs incremental import review and returns the committed change summary when available.
    Task<CadenzaBackupImportResult?> ImportNewOrModifiedLibraryBackupAsync();

}

// Opens the workstation database configuration from the shell settings menu.
public interface IWorkstationSettingsActions
{
    // Opens Database Setup for an explicit change to the workstation connection.
    Task SelectSqlServerAsync();

}

// Opens the catalog-wide genre editor and returns the saved state for the view selector.
public interface IGenreManagementActions
{
    Task<GenreManagementResult?> ShowManageGenresAsync();
}

// Carries the confirmed catalog and the enabled roots when the saved inventory was reloaded.
public sealed record GenreManagementResult(GenreCatalogSnapshot Catalog, IReadOnlyCollection<AudioStorageRoot>? EnabledRoots);

// Keeps help and application information actions independent of the shell's view-model state.
public interface IApplicationHelpActions
{
    // Opens the keyboard and workflow reference alongside the active workspace.
    Task ShowQuickReferenceAsync();

    // Opens the illustrated guide shipped with the application.
    Task OpenUserGuideAsync();

    // Shows details about the application version running in the current process.
    Task ShowAboutAsync();

}
