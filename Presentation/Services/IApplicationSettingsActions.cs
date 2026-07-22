namespace MusicLibrary.Presentation.Services;

using MusicLibrary.Application.Models;

public interface ILibraryBackupActions
{
    Task ExportLibraryBackupAsync();

    Task<bool> ReplaceLibraryFromBackupAsync();

    Task<MusicLibraryBackupImportResult?> ImportNewOrModifiedLibraryBackupAsync();

}

public interface IWorkstationSettingsActions
{
    Task SelectSqlServerAsync();

    Task ConfigureAudioStorageFoldersAsync();

}

public interface IApplicationHelpActions
{
    Task ShowQuickReferenceAsync();

    Task ShowAboutAsync();

}

public interface IUpdateCheckActions
{
    Task CheckForUpdatesAsync();
}
