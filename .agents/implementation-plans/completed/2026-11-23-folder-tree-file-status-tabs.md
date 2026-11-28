# Folder Tree files, missing paths, and NEW intake

| | |
| --- | --- |
| Status | Completed |
| Created | 2026-11-23 |
| Last updated | 2026-11-23 |
| Execution | Implemented and verified. Owner acceptance pending. |

The owner requested a FILES tab for each Folder Tree scope, a MISSING tab that appears only for missing files in the selected tier and genre, and an Unknown tab exclusive to NEW. The owner confirmed actual unprocessed FLACs under the configured NEW base's -incoming- directory as the contents of Unknown, and a root warning when storage is unavailable.

## Ownership and acceptance

- Presentation owns FILES and MISSING projection, per-scope tab availability, selection and detach lifecycle, and use of the existing stable FILES pane keys. ALL combines enabled roles for the selected workspace. MISSING reflects confirmed missing physical-file observations and previously found files from unavailable roots in that scope. The existing SQL-only forget action applies to confirmed missing observations.
- Keep separate intake evidence from the SQL disc-owned location snapshot. Infrastructure reads the one configured intake directory without following reparse points. Application owns the shared session snapshot. Trigger the lightweight intake read after the main window appears and on explicit Unknown refresh. The catalog scan worker and its compact protocol continue to handle the SQL location index. The UI-test role supplies synthetic intake results.
- The intake has no catalog genre. Under NEW it is the same read-only list in every genre workspace. It supports explicit reveal and playback. It supplies no catalog assignment or folder-conversion command.
- Use the root health already recorded by successful or failed reconciliation. FILES replaces the unavailable root's cached rows with a warning. MISSING shows its previously found files as `missing (root unavailable)`. Existing SQL observations remain available for recovery when the root returns. Imported unverified and stale observations become eligible for the tabs after a successful scan proves their status.

## Stages

1. Implement typed pane roles, scope-aware FILES and MISSING projections, root warning, and WPF tab lifecycle. Cover multiple roles, a missing file under an active folder, empty-to-populated-to-empty tabs, restore/fallback, and prior pane settings.
2. Implement configured read-only intake inventory and publish it through the NEW Unknown pane. Cover unassigned paths, startup/refresh publication, disabled/absent/unavailable roots, and no filesystem work upon navigation.
3. Review the changed WPF and data boundaries, align operator docs, and run the required build and filtered non-UI suite. Use isolated fixtures. FlaUI can run after the owner confirms a free desktop. The changes can be reverted as a code change without a database rollback.

## Completion log

- Stage 1 complete. FILES and MISSING use the actual storage scope. Verified root warnings, recovered files, tab presence and removal, selection, tab detachment, layout, and existing List files navigation.
- Stage 2 complete. The read-only Unknown intake is shared across NEW genres. Tested temporary directories, nested and case-insensitive FLAC enumeration, unavailable and absent folders, cancellation, and a view containing 8,209 files.
- Stage 3 complete. The solution built with zero warnings and errors. The filtered non-desktop suite passed 790 tests. Thirteen targeted WPF and performance checks passed in the isolated UI test role. The process audit and Git whitespace check were clean. The project guide, user guide, UI rules, and architecture notes describe the verified behavior.

- Follow-up complete. An unavailable root now puts its last-known files in MISSING while retaining the root warning in FILES. A temporary-folder and LocalDB test exercised root removal and recovery through both Refresh tab commands. The solution build passed with zero warnings and errors, 791 non-desktop tests passed, and four targeted WPF checks passed.

## Final User Test Instructions

Use a disposable Cadenza profile and a test catalog containing a disc with a known Disc ID. Set PRIME and NEW to separate temporary bases, such as `C:\Temp\CadenzaFolderTreeTest\Music` and `C:\Temp\CadenzaFolderTreeTest\CD-RIP`. Use a copy of a playable FLAC and a recognized disc folder for the chosen catalog Disc ID.

1. Place the copy in the recognized disc folder under `Music\BAROQUE`. Open **PRIME > Baroque > folder tree > FILES** and choose **Refresh tab**. Check that the file appears and there is no MISSING tab.
2. Move the test FLAC outside the configured bases while leaving the PRIME base available. Refresh **FILES**. Check that the file appears in **MISSING** in **PRIME > Baroque** and **ALL > Baroque**. Check that it is absent from **FILES** and from the MISSING results of other tiers and genres.
3. Select **MISSING**. Restore the FLAC to its original path and choose **Refresh tab**. Check that MISSING disappears, FILES becomes selected, and the file reappears.
4. Rename the entire disposable PRIME base and refresh **PRIME > Baroque > folder tree > FILES**. Check that FILES shows the root warning and the file appears in MISSING as `missing (root unavailable)`. Select it and verify that **Forget selected...** is unavailable. Restore the base and refresh MISSING. Check that the file returns to FILES and the empty MISSING tab closes.
5. Place a copy in the disposable NEW base's `-incoming-` directory. Open **NEW > Baroque > folder tree > Unknown** and choose **Refresh tab**. Check that the copy appears in Unknown across NEW genre views. Check that it is absent from staged FILES until you file it under a recognized disc folder in a configured genre. Move the copy to that folder and refresh both tabs. Check that it leaves Unknown and appears in FILES for its physical genre.
6. Close the test instance and remove the disposable profile, test catalog, and copied audio.

Post-completion user test: mandatory.
