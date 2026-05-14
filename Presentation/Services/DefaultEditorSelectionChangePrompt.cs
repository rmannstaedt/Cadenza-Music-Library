namespace MusicLibrary.Presentation.Services;

public sealed class DefaultEditorSelectionChangePrompt : IEditorSelectionChangePrompt
{
    public Task<EditorSelectionChangeChoice> ConfirmSelectionChangeAsync()
    {
        return Task.FromResult(EditorSelectionChangeChoice.Cancel);
    }
}
