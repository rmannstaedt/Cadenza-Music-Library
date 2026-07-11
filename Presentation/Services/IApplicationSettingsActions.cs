namespace MusicLibrary.Presentation.Services;

using MusicLibrary.Application.Models;

public interface IApplicationSettingsActions
{
    Task ExportLibraryBackupAsync();

    Task<bool> ReplaceLibraryFromBackupAsync();

    Task<MusicLibraryBackupImportResult?> ImportNewOrModifiedLibraryBackupAsync();

    Task SelectSqlServerAsync();

    Task ShowQuickReferenceAsync();

    Task ShowAboutAsync();

    Task CheckForUpdatesAsync();
}
