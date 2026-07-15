using System.Windows;
using MusicLibrary.Application.Filesystem;
using MusicLibrary.Presentation.Services;

namespace MusicLibrary;

public sealed class WpfFolderTransformationConfirmationPrompt : IFolderTransformationConfirmationPrompt
{
    public Task<bool> ConfirmAsync(
        AudioFolderTransformationPlan plan,
        IReadOnlyCollection<string> approvedEntryIds)
    {
        var direction = plan.Target == AudioFolderTransformationTarget.TrailingHash
            ? "#dddd format"
            : "leading dddd format";
        var result = MessageBox.Show(
            $"Music Library will rename {approvedEntryIds.Count} explicitly checked folder(s) to {direction}.\n\n"
            + "The complete checked set will be revalidated first. Execution stops at the first failure, never overwrites a target, and writes a durable SQL journal for recovery and reversal.\n\n"
            + "Pause FreeFileSync and close tools that may hold these folders open before continuing.\n\nRename the checked folder(s)?",
            "Confirm Folder Rename",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Warning,
            MessageBoxResult.Cancel);
        return Task.FromResult(result == MessageBoxResult.OK);
    }
}
