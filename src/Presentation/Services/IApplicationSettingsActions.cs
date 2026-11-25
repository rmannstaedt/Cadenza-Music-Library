namespace Cadenza.Presentation.Services;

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

// Defines the two workstation configuration surfaces exposed from the shell settings menu.
public interface IWorkstationSettingsActions
{
    // Opens Database Setup for an explicit change to the workstation connection.
    Task SelectSqlServerAsync();

    // Opens settings for reviewing and applying the profile's tier paths.
    Task ConfigureAudioStorageFoldersAsync();

}

// Keeps help and application information actions independent of the shell's view-model state.
public interface IApplicationHelpActions
{
    // Opens the keyboard and workflow reference alongside the active workspace.
    Task ShowQuickReferenceAsync();

    // Shows details about the application version running in the current process.
    Task ShowAboutAsync();

}
