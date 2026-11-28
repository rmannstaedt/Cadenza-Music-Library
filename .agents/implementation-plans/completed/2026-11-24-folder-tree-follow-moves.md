# Follow disc moves from Folder Tree refresh

| | |
| --- | --- |
| Status | Completed |
| Created | 2026-11-24 |
| Last updated | 2026-11-24 |
| Owner and context | Ruben · Spohr 1903 moved from BAROQUE back to CLASSICAL while Cadenza was open |
| Related rules | BR-14.15 through BR-14.19 · UI-33.20 and UI-33.21 |

## Goal

A refresh of the source genre finds a relocated catalog disc, reconciles its new filepath, and updates the catalog genre when the scan proves the single-genre placement. Spohr's previously refreshed source path was marked missing. Classical had not been scanned by that refresh, so its catalog tracks still showed Baroque.

The previous genre relocation plan established the complete-coverage, unique-Disc-ID, and split-disc requirements. The same rules apply to newly observed moves and existing differences. An ordinary scoped refresh still scans its own roots first. Follow up across remaining enabled roots only for catalog Disc IDs with move evidence from that refresh. A previously confirmed missing path remains eligible on retry. Startup, the editor's full-root refresh, and Unknown intake keep their existing entry points.

## Stages

1. Reproduce a source-only Folder Tree refresh with temporary folders and an isolated SQL catalog. Exercise the normal tab command and test the unchanged source state, the move, and the destination and catalog views.
2. In Application, identify follow-up discs by disappeared folder occurrences or a verified folder genre differing from the catalog. Reuse the primary evidence and perform a selected-disc scan of the other roots in the same refresh batch. Keep the complete-coverage SQL check and publish both legs together. Keep unrelated disc inventory out of the selected scan. Preserve confirmed partial path changes when cancellation or a later failure interrupts the batch.
3. Verify intact and split moves, retry from a previously missing path, a duplicate Disc ID across genres, an unavailable root, and an ordinary scoped refresh with no move evidence. Review result status and the relevant standards. Build the solution, run the non-desktop suite, and update the user guide and applicable rules. The follow-up can be reverted in source without migrating or editing the catalog.

## Final user test instructions

In NEW, move a known disc folder to a different genre with the same Disc ID. Use **Refresh tab** in the source genre's Folder Tree. After it finishes, check that FILES under the destination contains the disc, the destination index lists its catalog tracks, and the editor shows the destination genre. Repeat on a disposable catalog with distinct split suffixes. A cross-genre duplicate should preserve the saved genre. Restore or remove the disposable test folders when finished.

Post-completion user test: mandatory.

## Completion log

- The previous complete-scan path updates the catalog when every enabled root was scanned. The scoped refresh currently reconciles only the active pane's roots, which accounts for the reported source disappearance and unfinished destination discovery.
- Before the fix, all three source-only regression cases reproduced the missing genre notification. After the fix, one source refresh updated both prepared Folder Trees and the catalog for an intact disc, a split disc, and a previously missing disc.
- Verified scoped refresh with no move, unrelated Disc IDs, cross-genre duplicates, an unavailable root, an incomplete split, nested disc folders, and cancellation followed by retry.
- The solution built with zero warnings and errors. All 844 non-desktop tests passed. The Git whitespace and process checks were clean. Verification used disposable audio directories and SQL catalogs.
