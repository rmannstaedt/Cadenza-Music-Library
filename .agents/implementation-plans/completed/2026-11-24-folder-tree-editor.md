# Open Edit Music from Folder Tree

| | |
| --- | --- |
| Status | Completed |
| Created | 2026-11-24 |
| Last updated | 2026-11-24 |
| Owner and context | Ruben · Folder Tree double-click and Disc filepaths layout |
| Baseline | 7481f8a |

## Goal

A left-button double-click on a catalog-linked file row opens Edit Music from either a docked or detached Folder Tree. The disc identity comes from the recorded folder. Use the strongest unique credible filename match on that disc to choose a catalog track. If the filename is inconclusive, open the first catalog track. A physical track number and a catalog track number have independent meanings. Unknown intake and scan issue rows have no catalog editor target.

The user explicitly chose editing for Folder Tree double-click. Ordinary catalog views keep the workstation's remembered double-click setting. Explicit Play and playback shortcuts retain exact-file targeting in Folder Tree.

Use one **Disc filepaths** heading in Edit Music. Align the path field under it to the left edge of the section and use the remaining space beside Open folder. Apply the same layout to the placeholder and to all retained folder paths.

## Stages

1. Wire the shared Folder Tree pane to the existing catalog editor. Use the existing filename scoring, selection-change prompt, and editor loading and activation. Cover exact row selection, uncertain filename fallback, and a dirty editor changing to a second disc. Keep physical relationships and persistence intact.
2. Simplify the filepath section layout and preserve accessible names, Refresh filepaths, and Open folder. Update the rule, guides, and interaction tests.
3. Build, run the non-desktop suite, then verify the native double-click, docked and detached panes, and the filepath width in the test copy. The owner confirmed that desktop automation may run. Roll back the source changes to restore the previous interaction and layout.

## Final user test instructions

In a Folder Tree with a registered disc, double-click a file row. Check the Disc ID and track shown in Edit Music. Check that the filepath begins below the single **Disc filepaths** heading and fills the row up to **Open folder**. Close Edit Music and use the Folder Tree's Play button to play the selected file. If using a detached NEW pane, repeat the double-click there.

Post-completion user test: mandatory.

## Completion log

- Verified the clicked catalog identity and explicit Play in both a docked and a detached Folder Tree. A separate desktop check verified the single Disc filepaths heading, left alignment of the field, its width up to Open folder, and the file-manager command.
- Verified filename selection independent of physical track numbering, equal-score ambiguity, and Cancel and Discard from a dirty editor.
- The solution built with zero warnings and errors. All 848 non-desktop tests and three targeted desktop cases passed. The desktop test copy exited and the Git whitespace and process checks were clean.
