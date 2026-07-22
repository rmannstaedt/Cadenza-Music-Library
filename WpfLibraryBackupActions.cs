using Microsoft.Win32;
using System.Windows;
using MusicLibrary.Application.Abstractions;
using MusicLibrary.Application.Models;
using MusicLibrary.Presentation.Services;

namespace MusicLibrary;

public sealed class WpfLibraryBackupActions : ILibraryBackupActions
{
    private readonly IMusicLibraryBackupService backupService;
    private readonly IAudioLocationSnapshotPublisher audioLocationSnapshotPublisher;

    public WpfLibraryBackupActions(
        IMusicLibraryBackupService backupService,
        IAudioLocationSnapshotPublisher audioLocationSnapshotPublisher)
    {
        this.backupService = backupService;
        this.audioLocationSnapshotPublisher = audioLocationSnapshotPublisher;
    }

    public async Task ExportLibraryBackupAsync()
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export Music Library Backup",
            Filter = "JSON files (*.json)|*.json",
            DefaultExt = ".musiclibrary.json",
            AddExtension = true,
            OverwritePrompt = true,
            FileName = $"MusicLibrary-{DateTime.Now:yyyyMMdd-HHmmss}.musiclibrary.json"
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            await backupService.ExportAsync(dialog.FileName);
            MessageBox.Show(
                "Music Library backup was exported successfully.",
                "Export Library Backup",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Music Library could not export the backup.\n\n{exception.Message}",
                "Export Library Backup",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    public async Task<bool> ReplaceLibraryFromBackupAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Replace Music Library From File",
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
                FormatDurableSuccess("Music Library was replaced from the selected file.", publication),
                "Replace Library From File",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return true;
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Music Library could not replace the library from the selected file.\n\n{exception.Message}",
                "Replace Library From File",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return false;
        }
    }

    public async Task<MusicLibraryBackupImportResult?> ImportNewOrModifiedLibraryBackupAsync()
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
                FormatDurableSuccess("Music Library import completed.", publication),
                "Import New Or Modified Library Data",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return result;
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                $"Music Library could not import new or modified data.\n\n{exception.Message}",
                "Import New Or Modified Library Data",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return null;
        }
    }

    private static bool ConfirmReplaceLibrary()
    {
        var result = MessageBox.Show(
            "This will permanently replace the current Music Library database contents with the selected file.\n\nThe existing library cannot be restored from inside Music Library unless you have a separate backup.\n\nContinue?",
            "Replace Library From File",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Warning,
            MessageBoxResult.Cancel);

        return result == MessageBoxResult.OK;
    }

    private static bool ConfirmImportNewOrModifiedLibraryData(MusicLibraryBackupImportResult preview)
    {
        var result = MessageBox.Show(
            $"Music Library will import the following new or modified data.\n\n{FormatImportResult(preview)}\n\nContinue?",
            "Import New Or Modified Library Data",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Information,
            MessageBoxResult.Cancel);

        return result == MessageBoxResult.OK;
    }

    private static string FormatImportResult(MusicLibraryBackupImportResult result)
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
