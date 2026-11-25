using System.Windows;
using Cadenza.Presentation.Services;

namespace Cadenza;

// Converts WPF confirmation responses into the editor's save, discard, or cancel choice.
public sealed class WpfEditorSelectionChangePrompt : IEditorSelectionChangePrompt
{
    // Asks how to resolve the live draft before the editor changes selection or closes.
    public Task<EditorSelectionChangeChoice> ConfirmSelectionChangeAsync()
    {
        var result = MessageBox.Show(
            "The current editor window contains unsaved changes. Save them before continuing?",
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
