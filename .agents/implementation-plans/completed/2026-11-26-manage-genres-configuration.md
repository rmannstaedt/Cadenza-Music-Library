# Manage Genres configuration, navigation, and CSV

- **Status** Completed
- **Created and last updated** 2026-11-26
- **Owner and context** Ruben reported seven Manage Genres improvements while testing Cadenza 2.6.0. He confirmed that each CSV represents a complete configuration and that Reset always uses the historical F: defaults.
- **Baseline** Cadenza 2.6.0 at commit `a369bf2` and the [completed unified audio source plan](../completed/2026-11-25-unify-audio-sources-and-unknown.md).
- **Related guidance** [AGENTS.md](../../../AGENTS.md), [project guide](../../../docs/PROJECT_GUIDE.md), [business rules](../../../docs/business-rules.md), [UI behaviour](../../../docs/ui-behaviour.md), [quality requirements](../../../docs/quality-requirements.md), [WPF mechanics](../../standards/ui-mechanics.md), and the implementation-plan, plan-runner, code-review, architecture-review, ui-review, and documentation-refresh skills.

## Goal and scope

Make Manage Genres easier to reopen, read, and configure in bulk. Let the owner name the three stored tiers, arrange genres and separators in the view selector, exchange the complete configuration as CSV, and restore the original layout and paths through one reviewed operation.

This work covers genre and source configuration, navigation presentation, and dialog geometry. SQL remains authoritative for the configuration. The local UI profile stores the dialog size. Catalog tracks, physical audio, and observation history remain available through reviewed changes. The current catalog CSV importer, tier membership rules, scan and folder recovery flows, and saved view keys are compatibility boundaries. Packaging follows the separate release workflow.

## Current behavior

- `ManageGenresWindow` starts at 920 × 550 each time and is centered on its owner. `StoredUiState` and `WindowBoundsPlacement` already remember geometry for the main window and detached editor. Manage Genres has no entry.
- `ManageGenresViewModel.SavedDetails` concatenates the genre type, credit requirement, tier labels, and paths into one text block. The selected genre and inactive history already come from committed state.
- The tier selector and source picker use literal labels. Folder Tree, source review, and the persistent error box also resolve tier names separately. Source identity and saved scope use role keys.
- `LibraryViewCatalog` derives the selector from genre types and its built-in order. It inserts one separator before the first Disc genre. Manage Genres sorts its own list by name.
- `GenreCatalog`, `GenreChangePlanner`, and `GenreStore` already support reviewed edits and retirement one genre at a time. They check source conflicts, retain inactive observations, confirm committed changes with receipts, and publish a shared snapshot. Applying a complete list requires one review and one transaction for the whole configuration.
- Commit `25dd125` records the 2.5.3 menu order and the historical bases. The current `AudioStorageRootSeeds` retains the original IDs and physical paths for compatibility. The current startup migration keeps the adopted intake as a normal NEW source and leaves fresh catalogs without enabled placeholder folders.

## Proposed behavior

| Request | Planned behavior |
| --- | --- |
| Remember the window size | Save and restore the normal Manage Genres width and height in the workstation UI profile. Keep owner centering and fit the size to the current work area. |
| Separate the credit rule from the paths | Give the genre type and credit line their own block with a visible gap above the folders. |
| Align the tier paths | Show a compact read-only table with **Tier** and **Source folder** columns. Give each active path its own row and preserve unavailable indicators and access to inactive history. |
| Edit the tier names globally | Provide one **Tier names** editor inside Manage Genres. **PRIME**, **NEW**, and **2nd SORT** start with their current labels. A rename applies throughout the open SQL catalog. **ALL** remains the label for the aggregate scope. |
| Export and import the whole configuration | Export a sortable CSV with genres, folders, tier labels, navigation order, and spacers. Import treats the file as complete and reviews every addition, edit, retirement, and folder removal before applying. |
| Arrange genres and spacers | Use the Manage Genres list to drag genres and `*` spacers into the desired order. Provide keyboard movement and spacer insertion and removal. Apply the draft to the view selector in one update. |
| Reset to original settings | Offer **Reset to original configuration** in Manage Genres. Review the original labels, built-in genres, menu order, source paths, and any required track reassignment before applying. |

## Confirmed decisions

1. **A CSV always describes the whole configuration.** An omitted active genre is proposed for retirement. An omitted active source is proposed for deactivation. Every removal appears in the review. For each genre with tracks, the review requires a surviving destination genre or **Unassigned**.
2. **Reset always uses the historical F: defaults.** Current paths, earlier catalog paths, and drive changes have no effect on the preset. The preview shows the exact paths and any unavailable folders before confirmation.
3. **A tier name applies to all genres.** Store one label for each stable role in the SQL catalog. Use that label for every user-facing reference to that role in the catalog. The actual role controls storage, scan ownership, and selection.

## Configuration and CSV contract for review

- Keep `Curated`, `Staging`, and `Secondary` as stable tier keys. Validate display labels as nonempty and distinct after trimming, with **ALL** reserved. Keep genre keys, source keys, view names, and saved scope values stable even when their labels or positions change.
- Persist the ordered layout by stable genre and spacer identities. Pin the aggregate **Music** node at the top. Each active genre appears once. A spacer displays as `*` and has an accessible description. Genres retain the views supplied by their selected type. The existing default menu order applies until a custom layout is committed.
- Use a separate Manage Genres configuration CSV. The proposed version 1 header identifies the record kind, stable keys, readable labels, genre type and credit rule, position, full path, and active or historical state. Tier rows define labels. Genre rows define metadata and a position even when they have zero folders. Source rows identify their genre key or a blank key for folders without a genre. Spacer rows carry their own position. Each source row includes readable genre and tier labels to make the export sortable. The editor and guide identify the authoritative fields for changes.
- Use explicit numeric positions for genres and spacers so sorting the CSV keeps the intended menu order. Use quoted semicolon-delimited fields. Use UTF-8 with a BOM for the configuration exchange so it can carry Unicode names and paths. The existing catalog CSV keeps its Windows-1252 rules. Verify sorting, saving, and re-importing the file in a spreadsheet.
- Include retired genres and inactive source paths as identifying history rows. They appear in the overview and export. Only rows explicitly marked active describe the replacement configuration. Apply reviews any reactivation and verifies current folder ownership. Retain historical records in SQL.
- Parse and validate the complete file before presenting a review. Require a supported version, exactly one active label for each tier, unique layout positions and active keys, valid genre references, and normalized fully qualified paths. Reject exact path duplicates across the desired configuration. Diagnose nested ownership and unavailable paths through the existing source rules. Report invalid fields with CSV row numbers. An empty or header-only file is invalid. Protect spreadsheet text fields from formula interpretation and test round-trip behavior for those values.
- Open and save the CSV only through explicit actions. Stage a complete export before replacing the chosen destination. Review the full imported changes together, with counts and details for displaced roots and affected tracks. Recheck the approved file and relevant catalog state under the existing admission and SQL lock. Commit the changes and their receipt once, then publish the resulting configuration. A stale review requires a fresh preview.
- Include optional tier labels and navigation layout in new native format 8 backups if the existing older reader accepts the optional fields. Backups carrying only the current fields continue to restore. A full restore with valid presentation settings restores them. With an older or malformed settings section, keep usable local presentation choices and fit them to the restored genres. Put recoverable issues in the existing repair flow. Incremental catalog import keeps the receiving catalog's labels and layout and places any added genres under the usual new-genre rule. Preserve the existing review and inactive handling for foreign roots. Keep the dialog size in local UI settings.

### Historical reset preset

| Tier label | Base folder | Binding |
| --- | --- | --- |
| PRIME | `F:\MUSIC` | The original genre subfolders |
| NEW | `F:\CD-RIP` | The original genre subfolders and `F:\CD-RIP\-incoming-` as a source without a genre |
| 2nd SORT | `F:\MUSIC - LESS GOOD` | The original genre subfolders |

The preset uses the original 18 built-in genre keys, their initial names and types, and their recorded folder names. Use the 2.5.3 selector order, with **Music** at the top and one `*` after Neoclassical. Keep the current standard Disc treatment for Sounds & Other. Reset restores these labels, settings, and source assignments together. Before applying, show any custom or removed genre, path handover, affected track count, and missing or offline folder. Let the owner export the current configuration from the review. Retain every catalog track and disc, each displaced binding's history, and all physical files.

## Implementation stages

### Stage 0 — Approve the plan and record the baseline

- **Decision and verification.** Record the confirmed CSV and reset choices. Review the proposed CSV fields, backup handling, and scope with the owner.
- Use the 2.5.3 source and the published 2.6.0 baseline. Capture disposable catalogs with the original roots, a custom genre with tracks, a source without a genre, retained source history, an offline folder, and a saved view. Retain a SQL recovery copy and native format 7 and 8 backups.
- Run the standard build and focused existing Manage Genres, navigation, source adoption, backup, and settings tests for a reproducible baseline.
- **Exit.** Verify the exact legacy order and paths and record the approved exchange and reset behavior before writes. Keep the captured copies for rollback. Continue automatically after the plan is approved.

### Stage 1 — Remember the dialog size and align the path summary

- **WPF and local settings.** Update `ManageGenresWindow`, `WpfGenreManagementActions`, `ManageGenresViewModel`, and the shared UI settings model. Restore valid dimensions before showing the modal window. Save the normal dimensions on actual close, including a close after discarding a draft. Keep the owner as the centering reference and handle a smaller work area or an older or malformed settings file.
- Replace the concatenated details text with a genre and credit block, spacing, and aligned tier and source columns using structured rows. Preserve long-path wrapping, the inactive history expander, keyboard focus, and current add, edit, delete, review, and cancel behavior.
- Test the resize → close → reopen lifecycle, including another dialog instance and a profile restart. Test a reduced work area, preserved unrelated settings, and paths under all three differently sized labels.
- **Exit.** The solution builds and the focused settings and view-model tests pass. Stop for lost settings, unusable bounds, or a draft persisted during cancel. Roll back the local UI field and bindings together. Continue automatically.

### Stage 2 — Apply global tier labels

- **Catalog settings and UI.** Extend the committed genre configuration snapshot and SQL persistence with a small role-keyed label table or equivalent additive storage. Default older catalogs to the current labels. Review and apply the three labels as one draft. Preserve reachability checks and use the existing operation and publication boundaries.
- Bind labels in the main tier selector, Manage Genres, Folder Tree headings and scope text, and storage and repair alerts. Audit `GetTierName`, persisted root display strings used by Presentation, and hardcoded XAML tier captions. Use stable automation IDs and give longer labels usable space and accessible names.
- Test a rename with two genres, a source without a genre, Folder Tree and the error panel open, a draft discarded, and a restart. Compare role membership and saved selection before and after. Verify the label change requires no filesystem enumeration.
- **Exit.** Label, scope, and compatibility tests pass. Stop if any consumer changes a role or active source or displays a stale label. Keep the migration additive and use the disposable pre-upgrade copy for schema rollback. Continue automatically.

### Stage 3 — Arrange genres and add spacers

- **Catalog settings and WPF mechanics.** Extend the committed configuration with an ordered set of genre and spacer entries. Use `LibraryViewCatalog`, `LibraryBrowserViewModel`, and the existing modal draft flow to build the navigation tree from that order. Keep stable category keys, selection, expansion, and saved widths across reorder. Keep Music at the top and use the current type-derived views.
- In Manage Genres, support a clear drag destination, keyboard Move up and Move down actions, Add spacer, and Remove spacer. Give each spacer a distinct persisted identity and keep it non-selectable in the view selector. Apply or discard the complete order. With a custom order, append a newly created genre for the owner to position.
- Exercise cross-type moves, multiple spacers, removal, order-only changes, restart, stale drafts, tree navigation, and a selected Folder Tree view while its category moves. Verify that a presentation-only change can retain already loaded catalog rows and that old saved views still resolve.
- **Exit.** Layout and windowless WPF tests pass. Stop for lost selection, a selectable spacer, or an accidental draft commit. Roll back the layout projection and its migration with the paired test catalog. Continue automatically.

### Stage 4 — Exchange a complete configuration as CSV

- **Artifact and transactional configuration workflow.** Create the configuration CSV reader and writer in Infrastructure. Keep semantic planning in Application. Reuse path normalization, nested ownership, approval signatures, and receipts around a single configuration change. Prepare one desired configuration and one transaction for labels, layout, definitions, and source assignments. Reuse the per-genre validation and history rules within that transaction.
- Export the committed configuration and round-trip every requested field. Show row-level diagnostics before review. In the review, show exact additions and changes, every omitted genre or source, all handovers, and unavailable folders. Require a disposition for tracks affected by genre retirement. Apply the reviewed payload once and publish one committed state.
- Test a sorted export, Unicode and quoted text, multiple paths in the same tier, a genre without paths, a source without a genre, label and spacer round-trips, a row omission with affected tracks, and a cross-genre path swap. Test malformed and header-only files, duplicate paths, unsafe spreadsheet cells, cancel, stale approval, write failure, and an idempotent retry.
- **Exit.** The importer round-trips the intended configuration and failures preserve the previous SQL state. Stop if an omission can bypass review, an untrusted path activates early, or a batch can commit partly. Rollback uses the pre-change SQL or native backup when track assignments are involved. Continue automatically.

### Stage 5 — Restore the original F: configuration

- **Reviewed reset.** Build the fixed preset from the legacy menu order and root definitions and run it through the same configuration review and apply boundary. Show the exact folder list, label and layout changes, inactive source effects, and reassignments for custom genres. Preserve stable identities for exact existing bindings where the current recovery rules allow reuse. Retain the previous binding evidence and use the regular scan to validate active paths.
- Test from a catalog on a different drive, with edited tier labels, renamed or retired built-ins, custom genres with tracks, custom spacers, and unavailable F: paths. Compare the resulting preset to the 2.5.3 baseline and the approved ordinary NEW intake. Test discard, a stale reset preview, a pending journal, and a repeat reset. Verify a fresh catalog still begins with sources deliberately configured or applied through review.
- **Exit.** Reset produces the fixed preset after confirmation and supports safe cancellation. Stop on unexpected catalog data loss or source activation outside the review. Retain and verify the pre-reset recovery copy. Continue automatically.

### Stage 6 — Verify restore, compatibility, and acceptance

- **Integration and documentation.** Complete the optional native backup settings round-trip and test v7, existing v8, and new v8 native input. Test a 2.6.0 catalog upgrade with preset and nonpreset roots, a new catalog, import and reset review against concurrency, and layout persistence across restore. Verify the old reader can read the additive v8 file before shipping it.
- Apply code-review, architecture-review, ui-review, and documentation-refresh. Update the user guide, project guide, business and UI rules, and project context to reflect the verified behavior and artifact formats.
- Run the standard solution build, complete non-desktop test filter, EF model check, and whitespace check. After the owner confirms the desktop is free, run the WPF and performance suites. Verify the resize lifecycle, drag and keyboard order, import review, and matched Music/index startup where changed startup data or view publication can affect timing.
- **Exit.** Record automated checks, retained recovery artifacts, and remaining owner acceptance. Stop for an unsafe restore, a broken upgrade, or a repeatable startup regression attributable to the change. Owner testing follows implementation completion.

## Verification commands

Run focused suites for each stage. Start with `WindowBoundsPlacementTests`, `JsonUserSettingsStoreTests`, and `ManageGenresViewModelTests` for the dialog. Add `Phase1CNavigationSettingsColumnTests` for selector state, `GenreStoreTests` for configuration transactions, and `PortableCatalogBackupTests` for restore compatibility.

```powershell
dotnet build "Cadenza Music Library.slnx" /nodeReuse:false -p:UseSharedCompilation=false
dotnet test tests\Cadenza.Tests\Cadenza.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false
dotnet ef migrations has-pending-model-changes --project src/Infrastructure/Cadenza.Infrastructure.csproj --startup-project src/Infrastructure/Cadenza.Infrastructure.csproj --no-build
git diff --check
```

Use `Phase2WpfUiAutomationTests` and `Phase3PerformanceSmokeTests` after the owner confirms desktop availability. Store disposable baseline, rollback, and timing evidence under `artifacts/validation/manage-genres-configuration`.


## Final User Test Instructions

Run the updated build against a disposable SQL catalog using a separate Windows test profile and copied audio sources. Keep a native backup and SQL recovery copy before the test. Use a fixture with a custom genre that has catalog tracks, a folder without a genre, history, and an offline path.

1. Open **Settings → Manage Genres**, resize it, close it after discarding a draft, and reopen it. Restart Cadenza and reopen it again. Verify the size and the space above the aligned tier and path columns. Verify a long folder wraps and all paths remain readable.
2. Rename **2nd SORT** to **SECONDARY**. Check the selector, two genres' source summaries, a source without a genre, and an offline-folder message. Restart and verify the label and previously selected tier persist.
3. Open **Arrange genres**. Drag a genre above another type, insert two `*` spacers, and use **Alt+Up** or **Alt+Down** to move an item. Save and restart. Verify the selector matches Manage Genres, the spacers cannot open a view, and the saved view still opens.
4. Export the complete configuration. Sort the CSV, change a label or path, and omit one active genre and source. Retry with a duplicate path first and verify the row-level diagnostic. Correct it, review every removal and track disposition, cancel once, and verify the saved catalog. Import again, review and apply, and verify by reopening Manage Genres and the selector.
5. Choose **Reset to original configuration** from a test catalog configured on a different drive. Confirm that the preview lists the historical F: bases and the former intake, shows any offline folders, and requires a destination for tracks of retired custom genres. Cancel once, then apply. Confirm the original menu order, tier labels, and paths. Check that the affected tracks remain accessible and the files remain in place.
6. Export and restore a native backup in a second disposable catalog. Verify the labels and layout and review any inactive foreign source. Verify an older native backup restores and the selected view remains usable. Record the result and restore the normal profile. Clean up the disposable catalogs and copied fixtures after retaining the agreed recovery evidence.

Post-completion user test: mandatory.

## Completion log

- 2026-11-26. Reproduced the reported dialog size and path-summary behavior by inspecting the window lifecycle and bindings. Verified the original menu and root paths from 2.5.3. Ruben confirmed complete CSV replacement with reviewed removals and a reset to the three fixed historical F: paths. Captured the seven requests in this draft. Implementation awaits plan approval.
- 2026-11-26. Ruben approved the plan and requested plan-runner execution. Stage 0 is active.
- 2026-11-26. Stage 0 completed. The approved CSV replacement and fixed F: reset rules match the plan. The disposable 2.6.0 fixture retained 57 bindings, a custom genre and its track, offline and inactive sources, the genre-less NEW source, and saved selector state. Captured format 8 native and SQL backups and copied and verified the earlier format 7 recovery artifacts. The solution build passed without warnings and all 70 focused non-desktop tests passed. No blocking user action.
- 2026-11-26. Stage 1 implemented and verified headlessly. Manage Genres remembers its normal size in the workstation profile and fits the owner monitor. The committed paths use aligned tier and folder columns with space below the credit rule. The solution build passed without warnings and all 106 focused tests passed. The resize and reopen automation is staged for the desktop gate. No blocking user action.
- 2026-11-26. Stage 2 completed. Catalog-wide names are stored separately from role identities, including when old catalogs have no preferences. The reviewed editor, selector, source picker and summaries, Folder Tree, and application error box use the saved names. Tier-only changes retain the displayed catalog rows. All 97 focused tests passed, including isolated SQL persistence and stale approval. No blocking user action.
- 2026-11-26. Stage 3 completed. The catalog stores stable genre and spacer positions. The Arrange Genres draft supports drag with an insertion line, keyboard moves, spacer insertion/removal and discard. Layout moves keep Music pinned, retain the chosen view and expanded categories, and can reuse loaded rows. All 100 focused tests passed, including SQL reload, stale drafts and appending a newly created genre. Ruben confirmed the desktop is available for Stage 6. No blocking user action.
- 2026-11-26. Stage 4 completed. A sorted Unicode configuration CSV round-trips the full desired configuration, with stable keys, positions, historical rows and protected spreadsheet cells. All 89 focused tests passed. They cover malformed input, duplicate paths, a locked export destination, stale file and track revisions, name and root swaps, transaction rollback, and a replayed receipt preserving the state. The review presents every retirement and folder removal, and requires explicit dispositions. No blocking user action.
- 2026-11-26. Stage 5 completed. The reset review lists the restored labels, navigation, all 55 paths, unavailable folders, and affected track dispositions. It can export the committed configuration before approval. The disposable SQL test compared all 54 genre paths against the original seeds, retained the exact installed Baroque root, restored the NEW intake, rejected a stale preview and incomplete journal, and confirmed that repeat reset has no changes. All 84 focused tests passed. The Stage 0 SQL and native recovery copies are retained for Stage 6. No blocking user action.
- 2026-11-26. Stage 6 completed. The 2.6.0 SQL upgrade preserved all 57 bindings and both tracks. Captured native format 7, existing format 8, and the current additive format 8 restored on disposable LocalDB catalogs. The unmodified 2.6.0 reader accepted the new backup. A foreign source remained inactive and malformed optional settings let catalog restore complete. LibreOffice Calc sorted and saved the CSV and Cadenza re-imported all 19 genres, 56 active paths, labels, and positions.
- 2026-11-26. Code, architecture, UI, and documentation review confirmed layer ownership and durable approval boundaries. Corrected concurrent writes to the shared Folder Tree tab settings. Reopening Manage Genres now fetches the committed configuration after a stale review. Standard Debug and Release builds were clean. The EF model check and git diff whitespace check passed.
- 2026-11-26. Final verification passed 949 non-desktop tests, 57 WPF automation tests, and 7 Release performance smoke tests. The three Manage Genres WPF scenarios also passed against the final Release build. Five matched Music/index launches per build and tier showed 8,640 ALL rows in both builds (2,164.27 to 2,124.46 ms median) and 5,280 PRIME rows (2,338.56 to 2,361.68 ms median). No repeatable startup regression was isolated. Test processes and the timing database were cleaned up. The test reports, compatibility proof, saved CSVs and raw startup samples are under [validation artifacts](../../../artifacts/validation/manage-genres-configuration). Mandatory owner acceptance is pending. No blocking user action.
