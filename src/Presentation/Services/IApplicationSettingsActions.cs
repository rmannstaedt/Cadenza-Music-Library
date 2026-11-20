namespace Cadenza.Presentation.Services;

using Cadenza.Application.Models;

public interface ILibraryBackupActions
{
    Task ExportLibraryBackupAsync();

    Task<bool> ReplaceLibraryFromBackupAsync();

    Task<CadenzaBackupImportResult?> ImportNewOrModifiedLibraryBackupAsync();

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
