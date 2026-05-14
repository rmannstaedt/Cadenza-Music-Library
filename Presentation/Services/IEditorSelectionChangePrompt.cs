namespace MusicLibrary.Presentation.Services;

public interface IEditorSelectionChangePrompt
{
    Task<EditorSelectionChangeChoice> ConfirmSelectionChangeAsync();
}

public enum EditorSelectionChangeChoice
{
    Save,
    Discard,
    Cancel
}
