# Match genre navigation to saved tier sources

- **Status** Completed
- **Created and updated** 2026-11-28
- **Context** Heavy Metal remains in the PRIME selector and its Folder Tree can remain open after PRIME has no assigned source for that genre.
- **Related** [UI behaviour](../../../docs/ui-behaviour.md), [business rules](../../../docs/business-rules.md), and the implementation-plan and UI-review skills.

## Contract and source of truth

Music is available in each enabled tier. ALL shows all active genres. A limiting tier shows a genre while it has an enabled source assigned there. Configured offline sources count. A folder without a genre remains accessible through Music. The saved Arrange Genres layout controls the order of the visible entries and spacers.

Build startup navigation from the already loaded source bindings. Use the refreshed inventory after a confirmed Manage Genres save or CSV import, including when the separate filepath publication fails. If the overview reload fails, use a fresh published snapshot when available. Keep the confirmed catalog and the last verified sources when neither read succeeds. Show the existing refresh error. A native replacement can supply its fresh published bindings through the same selector refresh.

If the current view disappears, select Music's equivalent view or Music/index. Preserve the view and tier-specific row anchor when the view is still available. A tier that loses its last enabled source falls back to ALL. Route List files through Music Folder Tree when the matching physical file belongs to a folder without a genre and its specific genre is hidden.

## Implementation and verification

1. Pass verified enabled folders to the browser. Rebuild view options and retain stable selection and expansion when the tier or committed configuration changes. Reuse the saved order and legacy source keys. Verify startup, switches, hidden-view fallback, offline and multiple folders, and List files.
2. Propagate the committed inventory on close for both management paths. Verify the shell using committed roots independently of filepath publication, and cover the desktop configuration lifecycle in the FlaUI fixture. Update the user guide, UI rules, and durable decision. Build and run the full non-desktop suite. Live desktop automation requires the owner's confirmation that the desktop is free.

Keep changes within browsing and the management result path. The targeted changes are the rollback boundary.

## Final User Test Instructions

Use a disposable catalog with a Heavy Metal source in PRIME and another tier, plus another PRIME genre. Start in PRIME Heavy Metal Folder Tree. Remove its last PRIME source in Manage Genres, apply, and close. Check that PRIME selects Music Folder Tree and Heavy Metal appears under the other tier and ALL. Import a source CSV that puts the folder back into PRIME, and check that the genre returns in the saved order. With one enabled but unplugged folder, verify that its genre remains visible for repair. Remove the disposable catalog when finished.

Post-completion user test: mandatory.

## Completion log

- 2026-11-28. Recorded the selector rule, scope fallback, and management commit boundary.

- 2026-11-28. Filtered limiting-tier navigation from enabled folder assignments. Startup uses its loaded inventory. The manager returns the verified saved folders for direct edits and CSV imports. The selected view falls back to Music when its genre disappears. List files can open the combined Folder Tree for a source without a genre.
- 2026-11-28. The solution built without warnings or errors. All 50 focused checks passed. The Folder Tree test uses an isolated WPF dispatcher and completes its pending file selection. The final run passed all 961 non-desktop tests. The updated FlaUI scenario checks removal from PRIME, Music fallback, saved order, and visibility in the second tier. Live desktop verification and owner acceptance are pending. No build or test processes remained.
- 2026-11-28. The desktop CSV-import regression passed with the configured genre removed from PRIME and selection falling back to Music. Read-only comparison found all 43 rows of the edited catalog CSV in the enabled SQL bindings. The current checkout build showed Heavy Metal in PRIME, where its configured folder contains 438 FLACs, and hid it in NEW after that source was omitted. Restored the original PRIME view after verification.
