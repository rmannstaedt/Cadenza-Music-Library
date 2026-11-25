namespace Cadenza.Presentation.Services;

// Lets the editor resolve pending changes before navigating, reusing, or closing its draft.
public interface IEditorSelectionChangePrompt
{
    // Requests the user's save, discard, or cancel decision for the pending editor changes.
    Task<EditorSelectionChangeChoice> ConfirmSelectionChangeAsync();
}

// Carries the disposition of an unsaved draft to the workflow attempting to leave it.
public enum EditorSelectionChangeChoice
{
    Save,
    Discard,
    Cancel
}
