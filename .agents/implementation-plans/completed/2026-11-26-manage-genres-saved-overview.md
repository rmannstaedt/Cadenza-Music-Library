# Manage Genres saved overview

- **Status** Completed
- **Created and updated** 2026-11-26
- **Context** Ruben found that the path and tier text sit above the adjacent buttons. Applying closes the manager and makes it difficult to inspect saved sources, especially folders without a genre.
- **Related** [UI behaviour](../../../docs/ui-behaviour.md), [user guide](../../../docs/USER_GUIDE.md), [genre configuration plan](../completed/2026-11-26-manage-genres-configuration.md), and the UI review and implementation plan skills.

## Goal

Center the path and tier text. Keep Manage Genres open after each approved change and show the saved settings for the edited genre or the folders without a genre. Provide a direct way to browse those folders. Publish the final committed catalog to the main window when the manager closes.

## Implementation

1. Align the editable source row and expose a read-only overview of the current selection. Keep the separate Folders without a genre button visible. Edit starts a draft for the selected overview. Preserve source ownership, tier roles, and approval behavior. Verify the actual WPF row and its keyboard and automation bindings.
2. Refresh the manager from a coherent SQL inventory after individual edits, tier names, arrangement, CSV import, and reset. Keep the selected genre by key where possible. If refresh fails after a confirmed save, retain the commit result, show a reload action, and block edits from the stale overview. The main-window result follows confirmed commits even when the last draft was discarded or the window was closed with Escape. Verify repeated commits, cancel, failed apply, and failed refresh with retry.
3. Update the user guide and UI requirements. Run the solution build and non-desktop suite. Update the existing desktop tests for the new lifecycle. Run them when the owner confirms the desktop is free. Review that the changes stay in Presentation and WPF and reuse the existing inventory reader.

Stop for a false saved state or a lost commit. Roll back the targeted changes if necessary. The existing SQL transaction, backup format, and source rules are the compatibility boundary. The user has authorized implementing this follow-up. No decision gates remain.

## Final User Test Instructions

Open Manage Genres against a disposable catalog. Open Folders without a genre and check the saved paths before choosing Edit. Verify the path and tier text align with Browse and Remove. Change a folder, review and apply, and confirm the manager stays open and displays the saved path. Edit a different genre, discard its draft, then close the manager and check the previously applied setting. Reopen Manage Genres and view the saved folders again. Remove the disposable catalog when finished.

Post-completion user test: mandatory.

## Completion log

- 2026-11-26. Confirmed the current window uses the commit event to close, and the source-only entry opens editing directly. Started the follow-up.
- 2026-11-26. Centered the editable path and tier text in the WPF row. The manager now returns to the reloaded saved overview after each apply. Folders without a genre has a direct read-only view and the common Edit action. A reload failure retains the confirmed commit and offers a retry. Closing returns the newest confirmed catalog even after a later draft is discarded.
- 2026-11-26. The solution build passed with zero warnings or errors. All 85 focused tests and all 954 non-desktop tests passed. The checks measured the real WPF path and tier captions and covered the save, discard, and reload lifecycle. Updated the three desktop scenarios for the longer management session. The live run is pending desktop availability. Owner acceptance is pending. The whitespace check passed and the test processes exited.
