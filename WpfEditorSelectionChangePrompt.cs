using System.Windows;
using MusicLibrary.Presentation.Services;

namespace MusicLibrary;

public sealed class WpfEditorSelectionChangePrompt : IEditorSelectionChangePrompt
{
    public Task<EditorSelectionChangeChoice> ConfirmSelectionChangeAsync()
    {
        var result = MessageBox.Show(
            "The current editor window contains unsaved changes. Save them before changing selection?",
            "Unsaved changes",
            MessageBoxButton.YesNoCancel,
            MessageBoxImage.Question);

        return Task.FromResult(result switch
        {
            MessageBoxResult.Yes => EditorSelectionChangeChoice.Save,
            MessageBoxResult.No => EditorSelectionChangeChoice.Discard,
            _ => EditorSelectionChangeChoice.Cancel
        });
    }
}
