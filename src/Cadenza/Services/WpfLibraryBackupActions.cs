using Microsoft.Win32;
using System.Windows;
using Cadenza.Application.Abstractions;
using Cadenza.Application.Models;
using Cadenza.Presentation.Services;

namespace Cadenza;

public sealed class WpfLibraryBackupActions : ILibraryBackupActions
{
    private readonly ICadenzaBackupService backupService;
    private readonly IAudioLocationSnapshotPublisher audioLocationSnapshotPublisher;

    public WpfLibraryBackupActions(
        ICadenzaBackupService backupService,
        IAudioLocationSnapshotPublisher audioLocationSnapshotPublisher)
    {
        this.backupService = backupService;
        this.audioLocationSnapshotPublisher = audioLocationSnapshotPublisher;
    }

    public async Task ExportLibraryBackupAsync()
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export Cadenza Backup",
            Filter = "JSON files (*.json)|*.json",
            DefaultExt = ".cadenza.json",
            AddExtension = true,
            OverwritePrompt = true,
            FileName = $"Cadenza-{DateTime.Now:yyyyMMdd-HHmmss}.cadenza.json"
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            await backupService.ExportAsync(dialog.FileName);
            MessageBox.Show(
                "Cadenza backup was exported successfully.",
                "Export Library Backup",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Cadenza could not export the backup.\n\n{exception.Message}",
                "Export Library Backup",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    public async Task<bool> ReplaceLibraryFromBackupAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Replace Cadenza From File",
            Filter = "CSV files (*.csv)|*.csv|JSON files (*.json)|*.json",
            CheckFileExists = true
        };

        if (dialog.ShowDialog() != true || !ConfirmReplaceLibrary())
        {
            return false;
        }

        try
        {
            await backupService.ReplaceFromImportFileAsync(dialog.FileName);
            var publication = await audioLocationSnapshotPublisher.PublishAsync();
            MessageBox.Show(
                FormatDurableSuccess("Cadenza was replaced from the selected file.", publication),
                "Replace Library From File",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return true;
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Cadenza could not replace the library from the selected file.\n\n{exception.Message}",
                "Replace Library From File",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return false;
        }
    }

    public async Task<CadenzaBackupImportResult?> ImportNewOrModifiedLibraryBackupAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Import New Or Modified Library Data",
            Filter = "JSON files (*.json)|*.json",
            CheckFileExists = true
        };

        if (dialog.ShowDialog() != true)
        {
            return null;
        }

        try
        {
            var preview = await backupService.PreviewNewOrModifiedFromBackupAsync(dialog.FileName);

            if (!ConfirmImportNewOrModifiedLibraryData(preview))
            {
                return null;
            }

            var result = await backupService.ImportNewOrModifiedFromBackupAsync(dialog.FileName);
            var publication = await audioLocationSnapshotPublisher.PublishAsync();
            MessageBox.Show(
                FormatDurableSuccess("Cadenza import completed.", publication),
                "Import New Or Modified Library Data",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return result;
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Cadenza could not import new or modified data.\n\n{exception.Message}",
                "Import New Or Modified Library Data",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return null;
        }
    }

    private static bool ConfirmReplaceLibrary()
    {
        var result = MessageBox.Show(
            "This will permanently replace the current Cadenza database contents with the selected file.\n\nThe existing library cannot be restored from inside Cadenza unless you have a separate backup.\n\nContinue?",
            "Replace Library From File",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Warning,
            MessageBoxResult.Cancel);

        return result == MessageBoxResult.OK;
    }

    private static bool ConfirmImportNewOrModifiedLibraryData(CadenzaBackupImportResult preview)
    {
        var result = MessageBox.Show(
            $"Cadenza will import the following new or modified data.\n\n{FormatImportResult(preview)}\n\nContinue?",
            "Import New Or Modified Library Data",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Information,
            MessageBoxResult.Cancel);

        return result == MessageBoxResult.OK;
    }

    private static string FormatImportResult(CadenzaBackupImportResult result)
    {
        return $"Added discs: {result.AddedDiscCount}\nUpdated discs: {result.UpdatedDiscCount}\nAdded tracks: {result.AddedTrackCount}\nUpdated tracks: {result.UpdatedTrackCount}\nSkipped discs: {result.SkippedDiscCount}\nSkipped tracks: {result.SkippedTrackCount}";
    }

    private static string FormatDurableSuccess(
        string successMessage,
        AudioLocationPublicationResult publication)
    {
        return publication.Succeeded
            ? successMessage
            : $"{successMessage}\n\n{publication.WarningMessage}";
    }
}
