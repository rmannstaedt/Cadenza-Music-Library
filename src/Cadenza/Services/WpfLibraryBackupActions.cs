using Microsoft.Win32;
using System.Windows;
using Cadenza.Application.Models;
using Cadenza.Application.Services;
using Cadenza.Presentation.Services;
using Cadenza.Presentation.ViewModels;

namespace Cadenza;

// Runs the file picker, preview, and confirmation surfaces for the Application backup operations.
public sealed class WpfLibraryBackupActions : ILibraryBackupActions
{
    private readonly CadenzaBackupOperations backupOperations;

    public WpfLibraryBackupActions(CadenzaBackupOperations backupOperations)
    {
        this.backupOperations = backupOperations;
    }

    // Prompts for the destination and reports the result of exporting a consistent native backup.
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
            await backupOperations.ExportAsync(dialog.FileName);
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

    // Prepares and confirms replacement before reporting whether the shell should reload the catalog.
    public async Task<bool> ReplaceLibraryFromBackupAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Replace Cadenza From File",
            Filter = "CSV files (*.csv)|*.csv|JSON files (*.json)|*.json",
            CheckFileExists = true
        };

        if (dialog.ShowDialog() != true)
        {
            return false;
        }

        try
        {
            while (true)
            {
                var preview = await Task.Run(() => backupOperations.PrepareReplacementAsync(dialog.FileName));
                if (!ConfirmReplaceLibrary(preview))
                {
                    return false;
                }

                try
                {
                    var result = await backupOperations.ApplyReplacementAsync(preview);
                    ShowReplacementResult(result);
                    return true;
                }
                catch (CadenzaReplacementExpiredException exception)
                {
                    MessageBox.Show(exception.Message, "Replacement changed", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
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

    // Shows the incremental changes and legacy match choices before applying the reviewed approval.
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
            var approval = await Task.Run(() => backupOperations.PrepareIncrementalImportAsync(dialog.FileName));
            var review = new IncrementalImportReviewViewModel(approval, allowLegacyReview: true);
            if (!ConfirmImport(review))
            {
                return null;
            }

            var confirmedMatches = review.GetConfirmedMatches();
            if (confirmedMatches.Count > 0)
            {
                var reviewed = await Task.Run(() => backupOperations.ReviewLegacyImportMatchesAsync(approval, confirmedMatches));
                if (reviewed is null)
                {
                    ShowStalePreview("The backup or catalog has changed. Open a new preview before applying changes.");
                    return null;
                }

                if (!ConfirmImport(new IncrementalImportReviewViewModel(reviewed, allowLegacyReview: false)))
                {
                    return null;
                }

                approval = reviewed;
            }

            CadenzaIncrementalImportOutcome outcome;
            do
            {
                outcome = await Task.Run(() => backupOperations.ApplyIncrementalImportAsync(approval));
            }
            while (outcome.Status == CadenzaIncrementalImportStatus.Indeterminate
                && MessageBox.Show(
                    $"{outcome.Message}\n\nRetry this approved import?",
                    "Import outcome unconfirmed",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning,
                    MessageBoxResult.No) == MessageBoxResult.Yes);

            if (outcome.Status == CadenzaIncrementalImportStatus.StalePreview)
            {
                ShowStalePreview(outcome.Message);
            }

            if (outcome.Result is not { } result)
            {
                return null;
            }

            MessageBox.Show(
                FormatDurableSuccess("Cadenza import completed.", result.Publication ?? AudioLocationPublicationResult.Success),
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

    private static bool ConfirmImport(IncrementalImportReviewViewModel review) =>
        new IncrementalBackupPreviewWindow(review) { Owner = System.Windows.Application.Current?.MainWindow }.ShowDialog() == true;

    private static void ShowStalePreview(string? message) =>
        MessageBox.Show(message, "Import preview expired", MessageBoxButton.OK, MessageBoxImage.Warning);

    private static bool ConfirmReplaceLibrary(CadenzaReplacementPreview preview)
    {
        var details = $"The selected file contains {preview.DiscCount} discs and {preview.TrackCount} tracks.";
        if (preview.GenreChanges.Count > 0)
        {
            details += Environment.NewLine + Environment.NewLine + string.Join(Environment.NewLine, preview.GenreChanges);
        }

        if (preview.Issues.Count > 0)
        {
            var issues = preview.Issues.Take(6).Select(issue =>
                issue.DiscIndex is int index ? $"Disc ID {index}. {issue.Reason}" : issue.Reason);
            details += $"{Environment.NewLine}{Environment.NewLine}Restore can proceed with {preview.Issues.Count} repair issues."
                + Environment.NewLine + string.Join(Environment.NewLine, issues);
            if (preview.Issues.Count > 6)
            {
                details += $"{Environment.NewLine}And {preview.Issues.Count - 6} more.";
            }
        }

        var result = MessageBox.Show(
            $"{details}\n\nThis will permanently replace the current Cadenza database contents. A separate backup is needed to restore the existing library.\n\nContinue?",
            "Replace Library From File",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Warning,
            MessageBoxResult.Cancel);

        return result == MessageBoxResult.OK;
    }

    internal static void ShowReplacementResult(CadenzaReplacementResult result)
    {
        var message = $"Cadenza restored {result.DiscCount} discs and {result.TrackCount} tracks.";
        if (result.Issues.Count > 0)
        {
            message += $"{Environment.NewLine}{Environment.NewLine}{result.Issues.Count} entries need repair.";
        }

        MessageBox.Show(FormatDurableSuccess(message, result.Publication), "Replace Library From File",
            MessageBoxButton.OK, MessageBoxImage.Information);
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
