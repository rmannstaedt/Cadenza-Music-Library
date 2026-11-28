namespace Cadenza.Presentation.Services;

// Protects pending edits by supplying cancellation when no selection-change dialog is configured.
public sealed class DefaultEditorSelectionChangePrompt : IEditorSelectionChangePrompt
{
    // Cancels the transition so the current editor draft remains open.
    public Task<EditorSelectionChangeChoice> ConfirmSelectionChangeAsync()
    {
        return Task.FromResult(EditorSelectionChangeChoice.Cancel);
    }
}
