namespace Cadenza.Presentation.ViewModels;

// Requests a browser reload at the final saved identity and carries the editor session that owns it.
public sealed class EditorBrowserReloadRequest : EventArgs
{
    public EditorBrowserReloadRequest(
        int discId,
        int trackId,
        bool createdNewDisc,
        int editorSessionVersion)
    {
        DiscId = discId;
        TrackId = trackId;
        CreatedNewDisc = createdNewDisc;
        EditorSessionVersion = editorSessionVersion;
    }

    public int DiscId { get; }

    public int TrackId { get; }

    public bool CreatedNewDisc { get; }

    public int EditorSessionVersion { get; }
}

// Reports whether the saved row became visible after the linked browser reload.
public sealed class EditorBrowserReloadCompletedEventArgs : EventArgs
{
    public EditorBrowserReloadCompletedEventArgs(
        EditorBrowserReloadRequest request,
        bool restoredTargetRow)
    {
        Request = request;
        RestoredTargetRow = restoredTargetRow;
    }

    public EditorBrowserReloadRequest Request { get; }

    public bool RestoredTargetRow { get; }
}
