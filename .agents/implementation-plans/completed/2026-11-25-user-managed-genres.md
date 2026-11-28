# User-managed genres

- **Status** Completed. Owner acceptance pending
- **Created and last updated** 2026-11-25
- **Baseline** Cadenza 2.5.3 with the indexed Music/index and verified genre move workflows
- **Owner and context** Ruben and Codex agreed on editable genres, their two types, multiple source folders per tier, deletion choices, and per-genre validation.
- **Related guidance** [AGENTS.md](../../../AGENTS.md), [project guide](../../../docs/PROJECT_GUIDE.md), [business rules](../../../docs/business-rules.md), [UI behaviour](../../../docs/ui-behaviour.md), [quality requirements](../../../docs/quality-requirements.md), and [WPF mechanics](../../standards/ui-mechanics.md)

## Goal and scope

Add, edit, and delete genres in Cadenza Settings. Build browse menus, editor choices, physical source scopes, and validation from the same genre definitions. Upgrade existing catalogs in place, retain their settings and audio history, and restore both existing backups and backups that contain custom genres.

### Confirmed behaviour

- A genre has a name, a **Composition** or **Disc** type, a list of source folders, and its own validation policy.
- Each source folder specifies a full path and a tier. The same genre can use several folders in the same tier. **ALL** combines its available sources across tiers.
- Editing a genre can change its name, type, sources, or validation policy. A type change changes the menu and row presentation. Track and work metadata is preserved.
- Deleting a genre offers to reassign its tracks to an active genre or leave them **Unassigned**. Preview the affected tracks, discs, source bindings, and any validation issues. Preserve all catalog records and physical files. Retire the deleted genre and its source bindings from active use while retaining their identities and evidence.
- **Sounds & Other** starts as a **Disc** genre with the same initial credit requirement as the other seeded genres. Its historical creditless entries are repairable and remain visible. A later rule edit goes through the same settings as any other genre.
- Keep general **Music** as the collection-wide browse scope with its current work-level Index and shared Folder Tree. It includes both genre types and Unassigned entries.

### Genre menus

Use this exact display order for each type. Individual menu views are derived from the type.

| Composition | Disc |
| --- | --- |
| index | index |
| folder tree | folder tree |
| composer | performed by |
| conductor | |
| orchestra | |
| performed by | |
| instrument | |
| composer - opus | |
| composer - disc title | |
| composer - work title | |

Composition uses track rows and work detail. Disc uses disc rows and retains the existing performer grouping behaviour. Baroque, Classical, Classical Compilations, Gregorian, and Neoclassical seed as Composition. The remaining built-in genres seed as Disc. Display **composer - work title** using the existing persisted **composer - track title** view identity.

### Working design

- Add a small SQL genre catalog keyed by immutable identifiers. Seed existing genre codes such as `ClassicCompilations` as its keys and reuse the existing `Tracks.Genre` reference where practical. Generate a stable key for each new genre. Keep separate display labels and preserve known historical spellings for import. Treat active display names as unique within the catalog.
- Use an explicit Unassigned state on tracks. Store the user's deliberate choice separately from an unrecognised value recovered from a backup. Show Unassigned tracks in Music/index and offer repair from Music/Folder Tree/ERRORS. Resolve the assignment explicitly in Edit Music. Preserve an intentional unassignment across scans and backup round trips.
- Give each existing `AudioStorageRoots` row its genre association and retain its root key and scan observations. New sources get independent root keys. Resolve genre ownership from that association. Folder names and enum spellings are no longer needed to infer ownership after migration.
- Seed the source lists from the existing verified SQL bindings. Carry forward the tier base settings as bulk setup for sources generated from those bases. Review the concrete path changes when applying a bulk update. A source explicitly edited in Manage Genres uses its own full path. Keep the configured NEW intake path for the shared **Unknown** tab.
- Reuse the existing transactional binding and journal rules. Exact duplicate enabled paths use the existing reviewed handover. An offline path may be saved with a warning and keeps its last-known evidence. Distinguish source folders in FILES and MISSING by full path, retain exact root identity for file actions, and keep the red error panel visible across views.
- For nested enabled sources, use a single scan owner per path. The proposed rule gives the most specific source ownership of its subtree and excludes that subtree from the parent scan. Confirm during Stage 0 that startup, manual refresh, and recovery can apply that rule consistently.
- Start with a named credit policy per genre. Require a composer or performer by default and allow a user to explicitly select the policy that permits both to be blank. Keep structural catalog invariants shared. Preview the effects of stricter rules and replacement genres. Surface affected existing rows in Index and Folder Tree ERRORS. Use the available grouping fields to determine eligibility for grouping views.
- Proposed native format 8 adds genre definitions and source associations, including genres with no tracks. Keep the v3–7 readers and existing CSV inputs. Preview restored source paths against local bindings. Only locally verified observations become eligible for file actions. Use the existing restore evidence path for unknown or invalid genres and other repairable metadata. An unreadable backup or a catalog that cannot be reconstructed safely stops replacement before any writes.
- Key saved navigation, column widths, Folder Tree tabs, and workspace state by stable identities. Read the existing category/view names and source keys on upgrade. Keep source and genre history available under those identities after display edits. A removed selection falls back to the relevant Index or to Music/index.

## Current implementation and ownership

- Domain currently models genre as `TrackGenre`. Application defines the selectable genre list, credit rules, conversion aliases, and browse projection. Infrastructure writes the enum spelling to `Tracks.Genre`, and the native backup reader maps legacy spellings. See [SQL mapping](../../../src/Infrastructure/Persistence/CadenzaDbContext.cs#L139), [genre display mapping](../../../src/Application/Models/EnumDisplay.cs), and [repair rules](../../../src/Application/Services/CatalogRepairRules.cs).
- `AudioGenreStorageCatalog` generates one root per role for each of the 18 genres. Workspace construction and saved-tab handling use that fixed set. SQL holds paths, availability, and histories. Startup, manual refresh, folder transformations, and the isolated worker must agree on the committed mapping. See [source catalog](../../../src/Application/Filesystem/AudioGenreStorageCatalog.cs), [workspace](../../../src/Presentation/ViewModels/FolderTreeWorkspaceViewModel.cs), and [binding synchronizer](../../../src/Infrastructure/Persistence/AudioStorageRootSynchronizer.cs).
- Application owns the genre commands, validation, browse projection, and source ownership policy. Infrastructure owns SQL migrations, consistent reads and writes, and native-format compatibility. Presentation owns editable drafts and derived menus, and WPF owns visual and input mechanics.
- Load the small set of genre definitions and source identities as a coherent snapshot. Publish a new snapshot after a committed change. Use stable identities for editor targets and invalidate affected results by revision. Keep the indexed Music/index SQL path and complete-result publication. Opening views uses catalog snapshots and the existing background scan policy.

## Decisions and risks

| Decision or risk | Recommended handling and verification |
| --- | --- |
| Migration of assignments and historical roots | Adopt the verified pre-upgrade data by exact stable identity. Establish how legacy spellings and inert roots are represented before adding referential constraints. Rehearse on a disposable 2.5.3 database. Protect downgrade if the old schema cannot represent the data. |
| Bulk tier-base changes with explicit source folders | Retain the legacy bulk operation for its generated set. Preview each concrete change and preserve explicit source paths. If a binding cannot be attributed safely, retain it and show it in the review. If keeping the bulk workflow requires changing its public behaviour, settle that choice before Stage 3. |
| Nested paths and tier or genre handovers | Verify the proposed most-specific owner against existing enumeration and journal semantics. Use the existing preview for exact-path transfers. If nested ownership cannot be made consistent across scan entry points, review which overlaps to support before enabling them. |
| Genre deletion and concurrent updates | Recheck the exact affected track set, bindings and destination genre revision before commit. Save assignments, retired state, and repair evidence together. A stale review must be refreshed. Keep prior verified journal bindings recoverable. |
| Restoring configured paths | In the proposed format 8, export source descriptors and retained observations with the catalog. For replacement, show how they map to local effective paths. Keep unmatched or unsafe evidence inert until a user reviews the binding. For incremental import, preview definition, identity and source differences before any changes. |
| Runtime and saved settings | Keep current UI and SQL identities where possible. Compare v2.5.3 menu selection, rows, widths, tabs, and startup timings before and after upgrade. Test a renamed selected genre and late events from an earlier snapshot. |

The confirmed product decisions are listed above. The schema, nested source behaviour, and backup representation are implementation proposals to verify in Stage 0. Reopen a decision with Ruben if evidence changes the agreed behaviour or the safe interpretation of catalog data.

## Verification gates

- Build after meaningful code changes with `dotnet build "Cadenza Music Library.slnx" /nodeReuse:false -p:UseSharedCompilation=false`.
- Use isolated SQL databases, temporary audio paths, and a test profile for migration, backup, and physical-source checks. Rehearse upgrade, fresh creation, and protected downgrade. Check EF for pending model changes.
- Before final review, run `dotnet test tests\Cadenza.Tests\Cadenza.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false`.
- Get the owner's current desktop availability confirmation before running `Phase2WpfUiAutomationTests` or `Phase3PerformanceSmokeTests`. Check for leftover `dotnet`, `Cadenza`, and `VBCSCompiler` processes after verification and stop only processes created by the run.
- Compare full WPF Music/index startup for **ALL** and **PRIME** on the same representative catalog, build configuration, and machine. Capture SQL execution, in-memory work, and WPF display separately. Keep timing outside the correctness gates and investigate an attributable regression before calling the feature ready. The 2.5.2 owner measurements of about 2.15 s and 2.9 s provide context, with a fresh before/after baseline used for comparison.

## Staged implementation

### Stage 0 — Characterize v2.5.3 and confirm migration inputs

**Type** Design and verification. **Areas** Genre code conversion, SQL bindings, local storage settings, v3–7 import, WPF saved state, and Music/index.

- Record the 18 mappings and their aliases, menu and grouping behaviour, effective and disabled roots, and old view/tab keys. Inventory lookup filtering, mixed-genre tracks, editor genre changes, folder actions, and scan destinations that assume a fixed enum or a single source per tier.
- Build or identify fixtures for legacy aliases, historical roots, repair evidence, shared NEW intake, and old column widths. Record baseline row shapes and selected-view behaviour. Assess whether nested source ownership works with every scanner and the existing recovery guards.
- Record the precise schema and backup migration mapping. Review any ambiguity in source attribution before implementing it.

**Exit and rollback** Baseline entry points and fixtures are recorded. Existing implementation is the rollback point. Record any required decision in this plan. Automatic continuation once the applicable contracts are resolved.

### Stage 1 — Seed stable genre and source identities in SQL

**Type** Implementation and migration. **Areas** Domain identities, EF configuration, `Tracks`, `AudioStorageRoots`, migration tests.

- Add genre definitions with stable keys, display names, types, per-genre policy, and retained retired identities. Add explicit source associations while keeping current root keys, roles, paths, enabled states, and evidence. Distinguish deliberate Unassigned from legacy/invalid input.
- Seed the current choices, map valid persisted values, and preserve unresolved original values for repair. Keep existing disc and track IDs, timestamps, numbers, and indexed Music/index positions. Make bootstrap idempotent.
- Run disposable upgrade and fresh-database tests. Check that a repeated start keeps the same identifiers and paths. Assert old catalog row counts and source history, including inactive records. Verify migration failure and protected downgrade leave usable data.

**Exit and rollback** Build, focused migration tests, and EF model checks pass. Revert the additive implementation on the development branch or use the rehearsed pre-upgrade backup and matching build for a database rollback. Stop on lost identity, remapped source evidence, or silent data loss. Record schema and rollback details for the installation guide. Automatic continuation after verification.

### Stage 2 — Add transactional genre editing and validation

**Type** Implementation and test. **Areas** Application commands and validation, editing service, catalog repair projection, and SQL transactions.

- Implement add, edit, and reviewed delete on stable identifiers. On delete, preview reassignment or deliberate Unassigned for the affected tracks only. Handle mixed-genre discs, retiring bindings, invalid replacement metadata, and continuing visibility in Music. Reject stale approval and return the recorded outcome on a verified retry where a commit is uncertain.
- Use the genre's credit policy in saves and repair discovery. Apply the standard seeded rule to Sounds & Other. Preview the effect of type or policy edits and refresh relevant issue projections after commit.
- Test rename with unchanged track IDs, Type edits preserving track fields, both deletion outcomes, rollback and stale previews, mixed-genre assignments, and creditless existing entries. Test reassigning an Unassigned entry and clearing its issue.

**Exit and rollback** Build and focused command, editor, and SQL tests pass. Roll back command wiring as one change set while retaining the additive schema. Stop on partial application or metadata loss. Record editor and validation rules for the final docs. Automatic continuation after verification.

### Stage 3 — Drive scanning and file actions from explicit sources

**Type** Implementation and review. **Areas** Root synchronization, scan worker and manual refresh, genre reconciliation, Folder Tree projection, playback, path actions, and shared intake.

- Read effective bindings by stable source and genre identities. Remove calls that recreate a fixed source set when startup, refresh, or recovery uses the committed definitions. Keep the existing operation lease, journal admission and verified evidence. Backfill legacy bulk provenance and preserve the shared NEW intake.
- Resolve multiple sources in the same tier, source path and tier edits, reviewed transfers, offline sources, and partial refresh scopes. Keep a stable root identity on each row and action. Preserve split-disc and competing-genre evidence, and apply destination validation consistently after physical verification.
- Verify equal relative paths under distinct roots, recognition across two PRIME sources, nested scan ownership if supported, current ALL/tier filtering, refresh of one source, exact file target, unavailable source and recovery, Unassigned intent on refresh, bulk base rebind, and pending journal handling.

**Exit and rollback** Build and focused SQL, scanner, and Folder Tree tests pass. Roll back root readers and scope consumers together. Stop if a path can gain the wrong active owner, if eligible last-known rows disappear during a partial scan, or if recovery uses a different binding. Document any agreed source and intake changes. Automatic continuation after verification and resolution of applicable source decisions.

### Stage 4 — Generate menus and editor choices from the catalog

**Type** Implementation and verification. **Areas** Library view catalog and projector, lookup caches, editor selectors, Folder Tree workspaces, saved UI state, and indexed startup.

- Derive work and disc views from the exact menu lists. Use active genres for picker choices. Keep Music's aggregation and the indexed SQL startup path. Set the new work-title label over the existing view identity.
- Restore setting identities for selected view, column widths, and Folder Tree tabs. Update renamed categories and editor list entries on committed snapshot publication. Keep compatible selection and row targets during a refresh. A type change or deletion that removes the current view uses the planned fallback. Apply current WPF lifecycle and cancellation rules to editor reuse and detached panes.
- Test exact menu ordering, both projection types, old state restoration and same selection after restart, later edits over a stale view, and pending editor changes across settings refresh. Include save/discard/reopen across two tracks with a newly published picker list.

**Exit and rollback** Build and focused projection, state, keyboard, and editor tests pass. Roll back the generated view and picker wiring together. Stop on lost preferences, overwritten draft fields, mismatched work rows, or regression of the indexed default query. Update the UI mechanics references that depend on fixed names. Automatic continuation after verification.

### Stage 5 — Extend backup and import compatibility

**Type** Implementation and verification. **Areas** Native DTO and version handling, export snapshot, replacement planner, incremental review and SQL import.

- Export genre definitions, explicit source associations, track keys, and intentional Unassigned state in the next format, preserving the existing coherent SQL export. Include unused genres. Resolve v3–7 values through compatible aliases. Use the existing catalog definitions for a legacy import, seed definitions on a fresh catalog, and expose deleted or unresolved genre references as repair evidence when needed.
- Prepare replacement and incremental effects before writing. Verify portable identities and existing path handover rules. Apply confirmed catalog effects transactionally. Keep local UI preferences and reviewed effective path bindings. Ensure a recoverable missing credit, unresolved genre, or foreign filepath can be inspected and exported again after restore.
- Test v3–7 compatibility, the legacy Sounds & Other alias, empty custom genres, renamed definitions, multiple-source histories, Unassigned, incremental conflicts, and an unusable backup preserving the prior catalog.

**Exit and rollback** Build and focused export, restore and incremental tests pass. Roll back the reader and writer as a pair before enabling the new format for users. A database that has used custom genres uses the rehearsed recovery path. Stop on irrecoverable loss of supported legacy data, unsafe path activation, or rejection caused solely by a repairable genre issue. Update the backup format and installation guidance. Automatic continuation after verification.

### Stage 6 — Expose Manage Genres in Settings

**Type** UI implementation and review. **Areas** Settings entry point, genre draft and preview view models, WPF dialog, input routing, and application-level warnings.

- Add a list of active genres and Add, Edit, and Delete actions. Edit name, type, validation, and full path plus tier rows. Allow any number of sources supported by catalog storage, including multiple rows in a tier. Show committed state, offline warnings, and material changes before applying a transfer, rule change, or deletion.
- Present both delete choices with affected counts and applicable issues. Keep undo of a draft distinct from a committed operation. Update views once from the committed snapshot. Use existing prompts when other editors have unsaved work.
- Test cancel and confirm through normal entry points, invalid path and duplicate handling, typed and mouse access, new genre availability in navigation and Edit Music, and errors while browsing another view.

**Exit and rollback** Build and focused view model and windowless tests pass. Remove the settings entry point and revert its wiring if the UI needs rollback. Stop on inaccessible inputs, false success, or changes applied before confirmation. Add the user guide workflow and mark desktop checks for Stage 7. Automatic continuation through non-desktop verification.

### Stage 7 — Integration review and acceptance

**Type** Review, documentation and verification. **Areas** Full solution, disposable upgrade, WPF desktop, performance, and user instructions.

- Use code-review, architecture-review, ui-review, and documentation-refresh on the integrated change. Reconcile business rules, UI behaviour, installation and rollback docs, backup format, progress, and handoff. Run the common non-desktop verification and inspect the exact final diff.
- After owner desktop confirmation, run the WPF automation and performance smoke collections. Run the matched Music/index startup measurements and record the SQL, in-memory, and WPF phases.
- Provide the final manual checks below and record implementation, automated verification and user acceptance separately.

**Exit and rollback** Complete the common gates and review. Resolve failures or log the specific blocker without calling the feature verified. Use the pre-feature build and rehearsed database recovery point if release acceptance fails. User action is required for desktop availability and the final user test. Packaging and any installer verification are separate release activities.

## Final User Test Instructions

Use a disposable copy of a 2.5.3 catalog, a separate Windows test profile, and temporary source folders containing copied audio. Select the disposable database in Database Setup under that profile. Keep the original copy and one native v7 backup for comparison. After recording the 2.5.3 baseline, start the current development build from `src/Cadenza/bin/Release/net11.0-windows/Cadenza.exe` under the same test profile. In v2.5.3, save a changed column width in **composer - track title**, select a Folder Tree tab, and record the view and effective tier paths before closing. Use only copied audio for the following checks.

1. Upgrade and reopen the previous view. Check that existing genre rows and paths match the baseline. Open **composer - work title** and check its saved column widths. Confirm **Music** still shows the whole catalog.
2. Open **Settings → Manage Genres**. Add a Composition genre and a Disc genre. Give the Disc genre two PRIME folders and one 2nd SORT folder, each with a distinct recognized disc fixture. Refresh and check FILES in PRIME, 2nd SORT, and ALL. Open a file from each PRIME folder and confirm it resolves to the selected source. Check that the shared NEW Unknown intake retains its current location.
3. Rename the selected genre, then restart. Check that the same records, source bindings, view and saved layout follow the new label. Change Type and confirm the correct menu and row presentation. Reopen Edit Music to check that work and track metadata survived. Try Cancel with a pending edit and confirm the saved values when reopened.
4. Review a source transfer and cancel it, then reopen and apply it on the temporary fixture. Confirm that the before and after binding is clear and that history stays available. Take a test source offline. Check the warning in FILES and beside Settings while another view is active.
5. Open a historical creditless **Sounds & Other** entry. Confirm its Index and Folder Tree visibility and actionable ERRORS entry. Add a credit and confirm that the issue clears. Edit another genre's policy to permit blank credits and verify that the change affects that genre.
6. Delete a used genre with the reassign option and verify the chosen replacement for only its tracks. On a second fixture with two tracks, delete with Unassigned and check **Music → Folder Tree → ERRORS** and Music/index. Refresh and restart, then reassign one track in Edit Music and keep the other Unassigned for the backup test. Inspect the temporary source folders and confirm that the original audio is still present.
7. Export a new backup and restore it into a fresh test catalog. Check genre definitions, a genre with zero tracks, source associations, and Unassigned tracks. Review local bindings before scanning restored paths. Restore the v7 backup and check supported aliases and repairable entries. Select a damaged test backup and confirm that Cadenza stops before changing the previous catalog.
8. Run the matched startup checks for Music/index in **ALL** and **PRIME** when the desktop is available. Keep the validation, WPF, and timing results with the plan completion log.

Clean up only the disposable catalog, profile, source folders and backup artifacts created for these tests. Retain the initial reference copy and the recorded acceptance results.

Post-completion user test: mandatory.

## Completion log

- 2026-11-25. Recorded the confirmed product decisions and prepared the migration, implementation and acceptance stages.
- 2026-11-25. Stage 0 completed. Ruben approved the plan. Source baseline is commit 25dd125. Retain the three pre-existing July acceptance documentation edits. The existing Track genre column stores names as nvarchar(64). Use a typed stable key with the same provider representation, a distinct Unassigned value, and an additive genre table. Keep exact legacy root keys and use the existing repair evidence table for unrecognised track values. The root scanner is shared by manual scans and the worker. Derive nested exclusions from the same effective root set and apply them to folder and FLAC traversal. Verify journal boundaries in Stage 3. The required solution build completed with zero warnings and errors, and the isolated migration, storage, Folder Tree, editing, and Music index baseline passed 105 tests. The .NET build and LocalDB checks require the approved Windows sandbox escalation. No blocking user action. Continue with Stage 1.
- 2026-11-25. Stage 1 completed. Changed the Domain TrackGenre identity and added GenreDefinition, GenreType and GenreCreditPolicy. Added the Genres and GenreSourceBindings SQL tables through AddManagedGenres, retaining AudioStorageRoots IDs and the existing Tracks.Genre provider column. The migration seeds all 18 definitions, adopts legacy roots by exact key, normalises known legacy spellings, preserves unknown genre text as repair evidence, and guards downgrade when the old format would lose genre data. Updated legacy edit and backup alias test parameters to verify their stored text keys and added a LocalDB upgrade, repeat upgrade, and protected downgrade scenario. Solution build passed with zero warnings and errors. EF has no pending model changes. All 104 focused migration, editor, backup, root, and index tests passed. Git whitespace check passed. Keep pre-upgrade backup and matching executable together for rollback. No blocking user action. Continue with Stage 2.
- 2026-11-25. Stage 2 completed. Added GenreCatalog and GenreChangePlanner in Application and the transactional GenreStore and AddGenreChangeReceipts migration in Infrastructure. Genre changes revalidate the reviewed track and source facts under the filepath lock, preserve track and work identities, and retain disabled source history. Active genre definitions drive editor saves and committed repair snapshots. Sounds & Other now uses the standard saved credit rule. The legacy input reader retains admission for historically supported Sound rows and repairable native data. Added a disposable SQL scenario covering rename, both delete choices, stale review, and retry. Updated the folder-move fixture to start with genuinely historical creditless catalog data. The first verification run exposed four regressions in legacy import admission and this fixture. The corrected build and EF model check passed, followed by all 134 focused tests. No blocking user action. Continue with Stage 3.
- 2026-11-25. Stage 3 completed. GenreStore and the explicit-source planner now review and apply multiple full-path tier sources, including releases and confirmed transfers. GenreSourceRows and AudioSourceTopology provide committed genre associations and nested scan boundaries to snapshots, the worker, and manual scans. More specific sources own nested subtrees, and affected parent observations are retained as stale. Bulk tier setup retains explicit paths and the shared NEW intake. Folder Tree combines a tier's sources and displays each explicit path. Folder transformation preview protects nested source boundaries. Added a disposable SQL and physical-folder scenario for two PRIME roots, a nested 2nd SORT root, a handover, an offline source, and bulk-path compatibility. The solution build passed without warnings or errors. The first test run identified four expectations needing the new stable genre metadata, and the corrected run passed all 172 focused tests. No blocking user action. Continue with Stage 4.
- 2026-11-25. Stage 4 completed. Navigation and layout use the saved Composition/Disc type, with the exact requested menu order and the original persisted work-title view key. CadenzaQueryService and LibraryViewProjector read a single saved genre snapshot while keeping Music/index SQL ordering. MainWindow, folder workspaces, editor choices, repair summaries and audio actions use stable IDs and current labels. Rebinding reuses prepared panes and preserves saved layout. Added a navigation lifecycle test for renaming the saved work-title view and falling back to the same genre's Index after a type edit. The solution build passed with zero warnings or errors and all 231 focused navigation, projection, editor, Folder Tree, index and composition tests passed. No blocking user action. Continue with Stage 5.
- 2026-11-25. Stage 5 completed. Native format 8 exports genre definitions, including unused genres, track assignments and SQL source associations under the same snapshot. Replacement previews and rechecks local genres and bindings. Local matches stay governed by SQL. Foreign sources are retained inactive with recoverable observations. Versions 3–7 and historical alias handling remain supported. Incremental imports preview new definitions and conflicts, retain local definitions, preserve inventory when a source cannot be matched and record committed genre counts on the durable receipt. Rebound current menus after committed imports. Added managed-genre replacement and incremental scenarios using independent SQL catalogs. The first verification exposed two inventory attachment failures, corrected by using the existing root foreign key directly. Solution build passed with zero warnings and errors. All 105 focused backup and SQL tests passed, followed by all 54 backup tests after verifying inactive source re-export. EF migration check passed. Updated installation and backup guidance. No blocking user action. Continue with Stage 6.
- 2026-11-25. Stage 6 completed. Settings opens Manage Genres with active definitions, a staged editor, full source paths and tier pickers, and inactive source history. Review displays transfers, nested ownership, credit effects and both explicit delete destinations before write. A failed review or apply stays open, and a confirmed commit updates the existing shell and Edit Music choices. An initial reachability check records an unavailable newly applied path for FILES and the application error box. Added focused tests for invalid and cancelled drafts, exact delete approval and stale preview, plus a disposable SQL test for the unavailable root. Updated the user guide. The solution build passed with zero warnings or errors. All 138 focused windowless and SQL tests passed. No blocking user action. Continue with Stage 7, with desktop availability required before the desktop checks.
- 2026-11-25. Stage 7 non-desktop verification completed. Code, architecture, UI and documentation review covered managed genre transactions, restore and source trust, nested enumeration, startup wiring, and modal/edit state. Fixed unchanged scan result reuse, supplied tooltips required by the WPF contract, scoped inactive restored evidence to the recorded genre, and described folders nested within the same draft. The final Debug and Release builds passed with zero warnings and errors, all 925 non-desktop tests passed, the disposable migration/restore checks passed, and EF reported no pending model changes. The new Manage Genres keyboard and discard lifecycle is ready in Phase 2. A matched startup harness compiled against v2.5.3 and the current Release build under artifacts/validation/managed-genres-startup. Its headless 8,640-track SQL fixture creation and cleanup passed. User action required. Confirm the computer is free before Phase 2 WPF automation, Phase 3 performance smoke tests and the matched ALL/PRIME startup measurements. The plan remains active.
- 2026-11-25. Stage 7 completed after Ruben confirmed desktop availability. The initial WPF run passed 54 of 55 tests. The new Manage Genres test timed out locating the reopened dialog by title. The corrected test uses the dialog automation identifier, waits for the menu command to be enabled, focuses the edited field before Escape, and reopens the manager to verify the committed name. The focused rerun passed, followed by all 55 WPF tests and all 7 performance smoke tests in the combined Release run. The earlier 925 non-desktop tests and the EF model check remain current for the production changes. The final solution build passed without warnings or errors. The quality requirements now record the source reachability check used during Manage Genres review. The disposable timing database and profile were removed. No blocking user action. Mandatory post-completion user acceptance is pending.

## Stage 7 verification evidence

- `dotnet build "Cadenza Music Library.slnx" /nodeReuse:false -p:UseSharedCompilation=false` passed.
- `dotnet test tests/Cadenza.Tests/Cadenza.Tests.csproj -c Release --no-build --filter "FullyQualifiedName~Phase2WpfUiAutomationTests|FullyQualifiedName~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false` passed all 62 tests with zero skips. [WPF and smoke results](../../../artifacts/validation/managed-genres-desktop/phase2-and-phase3-release.trx)
- Matched Music/index startup used five fresh Release launches per build and tier, alternating builds on the same disposable SQL catalog and test profile. The fixture used precomputed index positions and a fixed SQL filepath snapshot. Startup scanning was held for both builds. Row counts were 8,640 in ALL and 5,280 in PRIME in every run. Total time is measured to the first populated WPF frame. [Run measurements](../../../artifacts/validation/managed-genres-startup/measurements.json)

| Tier | Build | SQL read and materialization (ms) | In-memory (ms) | WPF display (ms) | Total (ms) |
| --- | --- | ---: | ---: | ---: | ---: |
| ALL | 2.5.3 | 75.28 | 5.04 | 176.98 | 2,088.95 |
| ALL | Manage Genres | 71.57 | 5.62 | 182.84 | 2,145.61 |
| PRIME | 2.5.3 | 187.73 | 131.31 | 171.57 | 2,330.08 |
| PRIME | Manage Genres | 174.71 | 129.09 | 142.62 | 2,382.49 |

An additional three-launch-per-condition trace located the added elapsed time primarily in catalog initialization before the index query. Median initialization rose from 1,152.76 to 1,220.33 ms in ALL and from 1,149.13 to 1,237.97 ms in PRIME. Schema verification and storage bindings accounted for most of that increase. The remaining initialization work includes the new read of saved genre definitions. The indexed read, projection and display phases were comparable in both runs. These measurements used the isolated fixture. Owner acceptance uses the separate disposable catalog and workflow above. [Initialization trace](../../../artifacts/validation/managed-genres-startup/initialization-trace.json)
