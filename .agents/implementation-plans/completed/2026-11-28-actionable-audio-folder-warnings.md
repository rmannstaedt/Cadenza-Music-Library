# Report unavailable folders that have saved audio files

- **Status** Completed
- **Created and updated** 2026-11-28
- **Context** Ruben wants the warning panel to stay quiet for absent folders that have no saved file references. He also wants to select and copy its text.
- **Related** [user guide](../../../docs/USER_GUIDE.md), [UI behaviour](../../../docs/ui-behaviour.md), and the implementation-plan and UI-review skills.

## Contract

Report an unavailable enabled source when the current SQL snapshot retains a matched audio file or an unmatched file under its key. A folder-only observation is insufficient. Keep actual scan errors and other catalog or storage diagnostics actionable. Use the same condition for the automatic FILES warning and routine unavailable-folder entries in the startup issue count. The source review and explicitly requested refresh keep their availability and outcome details.

Keep the error panel red, bottom-aligned, sized to its contents, and capped with scrolling. Use read-only text that supports mouse and keyboard selection and copy. Keep the panel visible across views and collapsed when empty.

## Implementation and verification

1. Reuse the published audio snapshot for the file-reference check. Index root keys once per snapshot when needed. Filter automatic warnings while retaining scan evidence, recovery, and configuration semantics. Verify empty, matched, and unmatched sources, independent repair alerts, and republishing after references clear. Stop on a lost warning for retained files or a scan error.
2. Replace the warning panel's display text with a read-only selection control. Keep the existing key routing for text entry and the panel's scrollbar and size. Verify the actual WPF control can select a substring and enables Copy. Update the guide and behaviour rules. Build and run the full non-desktop suite. A live desktop run requires the owner's confirmation that the computer is free.

The targeted presentation and markup edits are the rollback boundary. No data migration is needed.

## Final User Test Instructions

Use a disposable catalog with two enabled unavailable sources. Keep saved audio files under one source and leave the other empty. Open the main window and the relevant Folder Tree. Confirm the referenced folder is reported and the unused folder stays quiet. Select part of the red box and press Ctrl+C, then paste into a local text editor. Check that the selection copies exactly. Restore access to the referenced source and refresh, then confirm the panel collapses once the last issue clears. Remove the disposable configuration when finished.

Post-completion user test: mandatory.

## Completion log

- 2026-11-28. Recorded the file-reference condition and copy behaviour.
- 2026-11-28. Implemented the shared saved-file condition for automatic warnings and kept the original scan evidence available. Replaced the error panel text with a read-only WPF selector and updated the user and project documentation.
- 2026-11-28. The solution built with zero warnings or errors. All 65 focused checks passed, including WPF substring selection and its Copy command. All 963 non-desktop tests passed. The diff check passed and no build or test processes remained. Live desktop clipboard and owner acceptance remain pending.
