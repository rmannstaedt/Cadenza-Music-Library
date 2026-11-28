using Cadenza.Presentation.ViewModels;

namespace Cadenza;

// Tracks whether the catalog viewport should still follow the disc being edited.
internal sealed class EditorViewportFollowSession
{
    private int generation;
    private int? followedDiscId;
    private int editorSessionVersion;
    private bool isUserViewChangePending;

    public int Generation => generation;

    public int? FollowedDiscId => followedDiscId;

    public bool IsActive => followedDiscId is not null;

    // Starts a follow generation only when the editor's source disc is visible in the catalog.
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

    // Ends the follow generation so late editor-save callbacks cannot move the viewport.
    public void End()
    {
        generation++;
        followedDiscId = null;
        isUserViewChangePending = false;
    }

    // Defers decisions while a deliberate browser view change is still loading.
    public void MarkUserViewChange()
    {
        if (IsActive)
        {
            isUserViewChangePending = true;
        }
    }

    // Stops following when the user's new view no longer displays the followed disc.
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

    // Accepts a saved row only for the active editor session and current browser visibility.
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
