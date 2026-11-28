# Show Folder Tree repair alerts beside Settings

| | |
| --- | --- |
| Status | Completed |
| Owner acceptance | Pending visual check |
| Created | 2026-11-24 |
| Last updated | 2026-11-24 |
| Owner and context | Ruben · application-wide visibility for Folder Tree repairs |
| Baseline | fcf7367 |

## Goal and current behavior

The sidebar panel next to Settings shows storage apply and offline errors. Folder Tree FILES can mark rows `Needs repair` and ERRORS lists the cause, but opening another view gives no indication of those unresolved repairs.

Show a single red line such as `File errors in PRIME Baroque.` for each affected tier and genre. Keep the panel visible in the main window across views, searches, and tier changes. Use the shared SQL snapshot, which already receives new evidence after scans, edits, and restore. Present the last-known issue from startup in any view after loading that snapshot.

## Scope and assumptions

The affected surfaces are the main-window sidebar, its Presentation state, and the scope evidence shared with Folder Tree. Report each matching tier for a split placement. Use the ALL tier selector when the active tier cannot be established. Route an unclassified genre to the general Music Folder Tree. The ERRORS pane remains the place to inspect the reason and underlying disc or path. The work uses existing snapshot, storage, and catalog contracts.

## Stage 1 — Implement and exercise snapshot-driven alerts

- Combine existing storage messages with a deduplicated projection of unresolved Folder Tree repair issues in the main-window view model.
- Resolve move tiers from the current root binding, explicit filepath issues from the scoped root, and catalog-only issues from available catalog genre and known disc locations. Use the same current root check as the ERRORS pane.
- Use the existing deferred startup snapshot from ordinary ALL and Folder Tree startup. Refresh alert text on publication, including when the affected genre is unopened.
- Bind general error text and visibility in the sidebar. Keep the focused scroll panel's keyboard behavior and give it an accessible name that covers both types of errors.
- Verify startup publication, aggregation, scope and view transitions, binding changes, and disappearance after repair. Demonstrate that an unrelated storage error can survive a catalog repair. Revert the Presentation and WPF changes together if the feature needs to roll back.

## Stage 2 — Review, document, and verify

- Apply code-review, ui-review, and documentation-refresh to the diff. Inspect ownership, versioned updates, and the sidebar binding and size limits.
- Update the user guide, UI contract, and the relevant architecture note.
- Build the solution and run the non-desktop test suite, including the XAML contract and snapshot lifecycle regression. Check that test processes exit. Desktop automation requires a separate free-desktop confirmation.
- Close the implementation after the checks pass. Record the owner visual acceptance separately.

Both stages can continue automatically. The work has no open implementation decision.

## Final User Test Instructions

1. In a disposable catalog with a disposable PRIME audio base, move a known Sounds & Other disc with a creditless track into BAROQUE. Refresh the applicable Folder Tree. Verify that FILES marks the disc `Needs repair`, ERRORS shows the repair reason, and the red panel shows `File errors in PRIME Baroque.` once.
2. Switch to an unrelated genre's Index, search there, and change the tier. The line should stay visible beside Settings. Close and reopen on that unrelated view. Wait for the last-known catalog state to load and verify that the line appears without opening Folder Tree.
3. Return to PRIME Baroque ERRORS, add the missing credit, and refresh the folders. Verify the line clears. If it was the last error, the panel should disappear. If there is a separate offline storage warning, that warning should remain until access is restored and refreshed.
4. Remove only the disposable profile, catalog, and audio folders created for the check.

Post-completion user test: mandatory.

## Completion log

- 2026-11-24 · Traced the current WPF sidebar and authoritative repair evidence. Ready for implementation.
- 2026-11-24 · **Stage 1 complete.** The main-window sidebar now combines storage warnings and Folder Tree repair summaries. It uses the existing deferred startup snapshot and updates across views, searches, and tiers. Scope tests cover duplicate rows, pending moves, a rebound root, known catalog locations, and ALL/Music fallbacks.
- 2026-11-24 · **Stage 2 complete.** Code and UI review caught a redundant startup read, which was removed. Updated the user guide, UI contract, project guide, and architecture note. The solution built with zero warnings and errors. The focused alert and XAML tests passed 3/3, and the complete non-desktop suite passed 897/897. Whitespace and process checks passed. Owner visual acceptance is pending using the disposable fixture above.
