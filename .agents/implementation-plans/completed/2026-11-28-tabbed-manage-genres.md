# Tabbed Manage Genres

- **Status** Completed
- **Created and updated** 2026-11-28
- **Context** Ruben wants direct editing on Tiers, Genres, and Folders without genre, with a duplicate-free inactive source history.
- **Related** [user guide](../../../docs/USER_GUIDE.md), [UI behaviour](../../../docs/ui-behaviour.md), and the implementation-plan and UI-review skills.

## Contract

Open Manage Genres on Genres. Put global tier names in Tiers. Use a single reorderable Genres list for selection, drag and drop, keyboard moves, and spacers. Keep Add, Edit, and Delete together, followed by export, import, and Reset to default. Display the editable unassigned source list when its tab opens. Group visible inactive rows within each genre or unassigned list by stable tier and normalized Windows path. Retain each history record and its observations in SQL.

Keep one pending edit at a time, with visible apply or discard controls. Tabs switch freely while the overview is clean. Existing review, validation, reset, CSV, genre reassignment, and navigation refresh boundaries apply. Each successful change reloads the committed state in the same dialog and section. Reload failure retains the confirmed commit and an explicit retry. Window size and stable identities carry forward.

## Stages

1. Presentation. Deduplicate displayed history and coordinate the inline tier, order, and source drafts. Reuse label and order validation, path normalization, and the existing genre/source preview. Verify no commit on selection, dragging, tab entry, or discard and correct selection and paths after apply and reopen. Stop on unintended catalog mutation or draft leakage.
2. WPF. Host the three sections in ManageGenresWindow and reuse the source row form and WPF reorder mechanics. Keep clear focus, keyboard controls, row alignment, scrolling, and action state. Remove the superseded tier-name and order windows. Update the existing WPF and desktop scenarios. Changes can be reverted by restoring the presentation and window files. No SQL migration is required.
3. Verification and documentation. Run the solution build, focused tests, and full non-desktop suite. Update the user guide and UI contract. Live FlaUI needs the owner's confirmation that the desktop is free. Continue automatically after each passing stage.

## Final User Test Instructions

Open Settings, then Manage Genres on a disposable catalog with duplicate inactive history. Check that Genres opens with the saved list, including spacers. Drag a genre, apply the order, then rename a tier in Tiers and apply its review. Open Folders without genre, edit one source, review and apply it, and verify the new path is shown in the same tab. Expand the history and check each inactive tier and path appears once. Make a second edit and discard it. Reopen the manager and check the saved changes, then close it and confirm the main selector uses the applied order and tier label. Remove the disposable catalog after verification.

Post-completion user test: mandatory.

## Completion log

- 2026-11-28. Recorded the tab scope, display grouping, pending edit behavior, and verification.
- 2026-11-28. Stages 1 and 2 implemented. The manager owns the section and commit lifecycle. The Genres tab uses one reorderable WPF list, while the two source sections share the existing row editor and review presentation. Inactive history display keeps one entry per role and normalized path without changing SQL records.
- 2026-11-28. Built with zero warnings or errors. All 90 focused checks passed, including model apply and discard, duplicate history variants, and compiled WPF tab switching and source review at minimum size. Updated the existing FlaUI scenarios for the inline workflows.
- 2026-11-28. Stage 3 complete. The final build had zero warnings or errors, the complete non-desktop suite passed 965 tests, and the diff check passed. No build or test processes remained. The user guide and UI contract describe the new tabs. Live FlaUI drag, focus, and owner acceptance remain pending.
- 2026-11-28. Live Manage Genres verification passed all three Release FlaUI tests. Native mouse drag moved both a genre and a spacer. The tests also confirmed keyboard movement, saved order in the main selector, CSV order preservation, retained Folder Tree selection, and source editing across reopen. The first run showed the test's partly visible source row could scroll before drop. The updated test verifies fully visible source and target rows and waits for Settings to become available after closing the manager.
