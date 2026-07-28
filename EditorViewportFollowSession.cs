using MusicLibrary.Presentation.ViewModels;

namespace MusicLibrary;

internal sealed class EditorViewportFollowSession
{
    private int generation;
    private int? followedDiscId;
    private int editorSessionVersion;
    private bool isUserViewChangePending;

    public int Generation => generation;

    public int? FollowedDiscId => followedDiscId;

    public bool IsActive => followedDiscId is not null;

    public void Start(
        int? sourceDiscId,
        bool sourceDiscIsVisible,
        int currentEditorSessionVersion)
    {
        generation++;
        isUserViewChangePending = false;
        editorSessionVersion = currentEditorSessionVersion;
        followedDiscId = sourceDiscId is > 0 && sourceDiscIsVisible
            ? sourceDiscId
            : null;
    }

    public void End()
    {
        generation++;
        followedDiscId = null;
        isUserViewChangePending = false;
    }

    public void MarkUserViewChange()
    {
        if (IsActive)
        {
            isUserViewChangePending = true;
        }
    }

    public void SettleUserViewChange(bool followedDiscIsVisible)
    {
        if (!isUserViewChangePending)
        {
            return;
        }

        isUserViewChangePending = false;

        if (!followedDiscIsVisible)
        {
            followedDiscId = null;
        }
    }

    public bool TryAcceptSavedRow(
        EditorBrowserReloadRequest request,
        bool targetRowIsAvailable)
    {
        if (!IsActive)
        {
            return false;
        }

        if (request.EditorSessionVersion != editorSessionVersion)
        {
            return false;
        }

        isUserViewChangePending = false;

        if (request.CreatedNewDisc)
        {
            if (!targetRowIsAvailable)
            {
                followedDiscId = null;
                return false;
            }

            followedDiscId = request.DiscId;
            return true;
        }

        return followedDiscId == request.DiscId && targetRowIsAvailable;
    }
}
