# Folder Tree Filesystem Integration

**Status:** Completed 2026-07-15
**Created:** 2026-07-12  
**Last updated:** 2026-07-15
**Owner/context:** MusicLibrary 1.4.0 gradual audio-folder discovery and naming migration

## Goal

Add a `Folder Tree` view inside the `Music: Neoclassical` navigation list as the first implementation slice. It reconciles catalog discs with three explicit workstation roots, persists recognized disc folders and every physical FLAC beneath them in SQL, represents unscanned catalog discs truthfully as `Unknown`, and safely converts selected catalog-bearing folder names between the legacy and new conventions. Physical CD/audio files belong only to their recognized disc; MusicLibrary catalog tracks are compositions/catalog entries and are never inferred to correspond to physical files.

Approved new folder convention:

```text
<title> #<four-digit DiscIndex><optional lowercase segment>
```

Examples:

```text
'1492' Conquest of Paradise - Vangelis #0734
Beethoven - Symphonies #1777c
```

Supported coexistence during the gradual migration:

```text
0734 '1492' Conquest of Paradise - Vangelis     legacy leading format
'1492' Conquest of Paradise - Vangelis #0734    new trailing hash format
```

The feature must be usable while both formats exist indefinitely. It is not a one-time migration wizard.

## Confirmed Product Decisions

- The new identity token is a space, `#`, four zero-padded digits, and an optional lowercase segment letter: ` #dddd[a]`.
- Existing leading names remain supported: `dddd[a] <title>`.
- The only automatic name transformation moves the identity token. It does not rewrite the descriptive title.
- Both `F:\MUSIC` and `F:\MUSIC - LESS GOOD` contain processed material.
- Processed content under `F:\CD-RIP` is eligible and may overlap partially with curated roots.
- `F:\CD-RIP\-incoming-` and all descendants are always excluded from catalog matching and transformation.
- A DiscIndex may intentionally occur in more than one location because of split discs and staging overlap.
- Segment suffixes such as `a`, `b`, and `c` are location qualifiers and must be preserved; they are not part of `Disc.DiscIndex`.
- Quoted numbers and other numbers inside descriptive titles are not DiscIndex tokens.
- No automated filesystem task is assumed to be running.
- `Folder Tree` is a new user-visible view key. Once shipped, treat its name as persisted UI state.
- The first Folder Tree implementation belongs inside the `Music: Neoclassical` view list rather than as a top-level application navigation item.
- The Neoclassical scan boundary is exactly `F:\CD-RIP\NEOCLASSICAL`, `F:\MUSIC\NEOCLASSICAL`, and `F:\MUSIC - LESS GOOD\NEOCLASSICAL`.
- Disc-folder and physical audio-file observations are durable SQL data, including support for several folder occurrences per disc.
- Paths are stored in separate normalized location tables rather than single path columns on `Disc` or `Track`.
- Every FLAC beneath the nearest recognized disc folder, including FLAC files in subfolders, is associated with that disc-folder occurrence through the parsed unique DiscIndex.
- Physical filename track numbers are ordering/display information only. They are never compared with `Track.TrackIndex`, titles, composers, tags, or other catalog-track data.
- A filesystem observation displaced by a Disc ID change, catalog deletion, or replacement is retained as `stale` rather than silently deleted.
- Native incremental import treats filesystem inventory as one complete disc-level value. If any added or updated catalog entry causes a disc to participate in the import, that disc's complete folder/file observation payload is applied once in the same transaction; unaffected discs remain untouched.
- For backup versions that predate filepath support, the absent filepath payload is an explicit empty filepath state during both replacement and incremental import; it is not interpreted as “preserve local filepath data.”
- Backup import writes catalog and filepath state to SQL only. It never scans, verifies, moves, renames, creates, overwrites, or deletes any audio folder or file.
- The detached editor displays all known disc folder paths in a read-only disc-level section above the notes. It never displays or implies a physical-file path for the selected MusicLibrary catalog track.
- The incorrect pre-release version 6 backup shape is disposable and unsupported. Corrected version 6 is the first disc-owned filesystem backup contract; versions 3-5 remain accepted with empty filesystem information.
- The corrective migration resets only provisional filesystem observations and preserves the catalog, configured roots, and all on-disk audio files.
- The existing 1.4.0 catalog editor, Disc ID editing, selection moves, and deletion behavior remain unchanged.
- Ordinary startup displays the selected catalog view before loading filepath tables and building Folder Tree. If Folder Tree is the persisted startup view, its filepath snapshot and minimal catalog projection load first instead. In both cases Folder Tree preparation begins proactively and never waits for the user to select the view.

## Non-Goals

- Do not change `Disc.Id`, `Disc.DiscIndex`, `Track.DiscId`, or `Track.TrackIndex` semantics.
- Do not store filesystem paths on the `Disc` or `Track` domain entities.
- Do not make SQL Server cease to be the authoritative music catalog.
- Do not rename FLAC files, structural genre folders, `disk N` folders, or descriptive folder text.
- Do not infer catalog IDs from quoted, embedded, bracketed, or arbitrary parenthetical numbers.
- Do not apply a whole-drive or whole-library rename.
- Do not add Folder Tree to other genre view lists in the first accepted slice; generalization follows only after Neoclassical behavior is proven.
- Do not invoke FreeFileSync automatically.
- Do not access or mutate the audio filesystem while importing any native or legacy backup. Import may persist path strings and statuses in SQL, but only an explicit later Folder Tree/editor refresh may inspect the corresponding disk locations.
- Do not launch Resonic, open Explorer, or write disc/track note files in this plan; the filesystem boundary and editor location-row model should leave those as later, small additions.
- Do not use the superseded PowerShell manifest to apply the abandoned ` -dddd[a]` convention.

## Current Evidence

- The repository is clean on version 1.4.0 before this planning change.
- The converted `F:\MUSIC\MUSICAL & PLAYS` sample uses names such as `Braveheart - James Horner #0725` and nested names such as `Chess #0708`.
- Sample FLAC names use a two-digit leading track number such as `01 - Opening.flac` and `12 - Falkirk.flac`.
- The previous read-only inventory found approximately 1,800 catalog-bearing folders, expected overlap across roots, split suffixes, nested candidates, multi-ID containers, long paths, and a small number of ambiguous/manual-review cases.
- The superseded utility already contains tested ideas for anchored parsing, collision checks, reparse-point rejection, inventory fingerprints, manifest hashing, journaling, rollback, interruption handling, and long-path operation. These are evidence and test cases, not a runtime dependency.

## Architectural Direction

### Domain

No change to `Disc` or `Track`. A filesystem observation is durable catalog-adjacent state, but it is not the identity or intrinsic metadata of the musical disc/track. Keeping it in separate location records prevents a false one-path-per-entity model.

### Application

Own pure policies and use cases:

- accepted folder-name formats and lossless token transformation;
- reconciliation models keyed by unique `DiscIndex` plus physical root/path identity;
- one-to-many disc-location semantics for split discs and staging overlap;
- `known`, `unknown`, `stale`, `missing`, `ambiguous`, `excluded`, and `unavailable-root` status rules;
- scan-selected and transformation-plan use cases;
- safety validation before a mutation is authorized.

Application contracts may describe roots, directory/file observations, operation plans, and journals, but must not depend on WPF, EF, PowerShell, or concrete `System.IO` traversal implementations.

### Infrastructure

Own external implementation details:

- Windows directory and FLAC-file enumeration;
- same-volume directory rename mechanics;
- reparse-point, collision, component-length, and path-boundary checks;
- EF Core persistence for storage roots, disc-folder locations, disc-owned audio-file observations, and operation journals;
- migrations, SQL indexes/constraints, native-backup mapping, and post-operation verification.

Do not place this work in `DiscRepository`; use a dedicated filesystem-location repository/service so catalog editing persistence and filesystem reconciliation remain separate responsibilities.

### Presentation

Own:

- the new navigation target and its stable persisted key;
- a dedicated `FolderTreeViewModel` and `FolderTreeRowViewModel`;
- grouping, filtering, selection, command availability, progress, and truthful result summaries;
- preview/confirmation UI for transformations;
- mapping a folder row's catalog identity into the existing editor selection workflow where appropriate.
- read-only editor location presentation that is independent of editor save/dirty-state logic.

Use a dedicated Folder Tree result surface rather than adding path state and filesystem commands to `LibraryViewProjector`, `LibraryRowsLoader`, or ordinary `LibraryViewRow` records. The existing catalog grid remains the catalog browser; the new surface may reuse small WPF mechanics but must not duplicate catalog loading policy.

### WPF Executable

Own composition and WPF-only mechanics:

- register the filesystem services;
- switch the result content between the existing catalog grid and Folder Tree surface;
- file/folder picker mechanics and grid focus/scroll mechanics;
- keep business rules, scanning, matching, and rename planning out of `MainWindow.xaml.cs`.

## SQL Location Model

Persist the last-known filesystem state in normalized SQL tables. Do not add `FolderPath` or `FilePath` directly to `Discs` or `Tracks`: staging overlap and split discs make both relationships one-to-many.

Recommended schema:

### `AudioStorageRoots`

- `Id` internal primary key;
- stable `Name` of `NeoclassicalCdRip`, `NeoclassicalMusic`, or `NeoclassicalMusicLessGood` for the first slice;
- absolute `RootPath` of `F:\CD-RIP\NEOCLASSICAL`, `F:\MUSIC\NEOCLASSICAL`, or `F:\MUSIC - LESS GOOD\NEOCLASSICAL`;
- `Role` (`Curated`, `Secondary`, or `Staging`);
- enabled state and last successful/failed scan timestamps.

The absolute root path is intentionally captured in SQL. A path that is unavailable on another computer remains durable but displays as `unavailable-root` until the root record is changed or the drive becomes available.

### `DiscFolderLocations`

- internal primary key;
- nullable `DiscId` foreign key to `Discs.Id` so an observation can survive catalog deletion/replacement as stale evidence;
- observed numeric DiscIndex parsed from the folder name, independent of the current catalog association;
- required `AudioStorageRootId` foreign key;
- normalized relative folder path;
- optional lowercase segment suffix;
- observed naming format (`Leading` or `TrailingHash`);
- last-seen and last-verified UTC timestamps;
- verification/status information sufficient to distinguish known, stale, and missing.

Allow many rows per disc and allow stale/unmatched observations with no current disc association. Enforce a case-insensitive unique root-plus-relative-path constraint so one physical directory cannot silently become two SQL locations.

### `AudioFileLocations`

- internal primary key;
- required `DiscFolderLocationId` foreign key;
- optional physical track number parsed from the filename for display and ordering only;
- normalized path relative to the disc folder, including any `disk N` subdirectory;
- last-seen and last-verified UTC timestamps;
- verification/status information.

Every audio-file row belongs only to its `DiscFolderLocation`; there is no `TrackId`, catalog `TrackIndex`, preferred-file flag, or catalog-track conflict state. Enforce a case-insensitive unique disc-folder-location-plus-relative-file-path constraint. Several files under one disc folder and several folder occurrences for one catalog disc are normal.

### `AudioFolderOperations` And Entries

Persist transformation run identity, planned source/target paths, inventory fingerprint, state transitions, errors, and verification outcome. This is required because a filesystem rename and a SQL transaction cannot be one atomic transaction.

Persistence rules:

- SQL records are the durable path index used by Folder Tree; the filesystem remains the authority for whether a path currently exists.
- `Unknown` is derived once per catalog disc when that disc has no scanned/retained location in any configured root; it is not projected once per catalog track and is not represented by a fabricated path row.
- `stale` preserves a prior filesystem observation whose catalog association or observed identity no longer matches current catalog truth; it is evidence to reconcile, not an active location candidate.
- A missing/unmounted root is `unavailable-root`, not evidence that every stored location was deleted.
- A successful selected scan upserts observations for the selected identities and must not erase unrelated locations.
- A completed root scan may mark previously known locations missing only after that root was enumerated successfully.
- Deleting a catalog track does not change filesystem observations because no physical file is associated with that catalog track.
- Deleting a disc disassociates its disc folders and files and marks the folder observations stale; it does not erase the evidence or touch disk.
- Moving a catalog track to another Disc ID does not change filesystem observations for either disc.
- Changing a DiscIndex must never rewrite a folder name implicitly. Observations carrying the prior token become stale until scanning or a separately previewed Folder Tree transformation reconciles them.
- Full catalog replacement must import/remap locations by `DiscIndex` and root/path identity, never by database primary keys from the source database.

### Session location snapshot

Load the SQL storage roots and location rows once during application startup into a shared, immutable/session-safe in-memory snapshot keyed by disc and physical location identity.

- For an ordinary persisted catalog view, await and display that view's initial rows first, then start the location snapshot load and Folder Tree projection as observed background work.
- For a persisted Folder Tree startup, load its location snapshot and minimal catalog projection first, then start the ordinary catalog preload.
- Build Folder Tree proactively after the initial visible surface is ready. If the user selects it before preparation completes, show the existing preparation task and progress state rather than starting duplicate work or deferring preparation until selection.
- Do not force the one-to-many location tables into the existing `Disc`/`Track` object graph or a row-producing join that duplicates catalog rows. A focused location query may populate the shared snapshot during the same startup phase.
- `Folder Tree` and editor disc-location display read the same snapshot rather than maintaining separate caches.
- Editor open must never initiate or await a new SQL query for locations.
- Project location rows with pre-indexed catalog/location lookups off the UI thread, then publish each pane through one bulk collection reset rather than row-by-row collection changes.
- A successful scan, transformation, DiscIndex change/delete, or catalog replacement updates SQL first and then atomically refreshes or invalidates the affected snapshot entries.
- Failed SQL writes leave the existing snapshot unchanged and must not display uncommitted location state.
- Application shutdown discards the snapshot; SQL remains the durable source loaded at the next startup.
- Loading the snapshot does not verify the filesystem or change last-seen/verification state.

Corrected native JSON version 6 includes storage roots, disc-folder rows, and audio-file rows keyed by `DiscIndex` and stable root/path identity, never source-database primary keys. Replacement import restores filepath observations as last-known/unverified. Incremental import derives the set of affected DiscIndexes from catalog entries selected by the existing `LastModified` planning rules and applies each participating disc's complete filesystem payload once in the same SQL transaction. Imported observations are remapped/upserted by stable root/path and catalog-disc identity; previously active observations omitted from an affected disc become `stale` rather than being deleted. Discs that do not participate remain untouched.

For backup versions that predate filepath support, the missing payload is normalized to an explicit empty disc-level filesystem inventory for each participating disc. Existing active observations for those affected discs become `stale`; unaffected discs remain wholly untouched.

Every replacement or incremental backup import is SQL-only. It may store imported path text, create or change SQL associations/statuses, and refresh the in-memory SQL snapshot after commit, but it must not call the filesystem enumeration, probing, rename, or mutation adapters. Imported current-format paths begin as last-known/unverified; legacy empty paths are easily corrected later through the explicit Folder Tree/editor refresh commands.

## Recognition And Matching Rules

### Folder identity

Recognize only anchored leaf-folder tokens:

```text
New:             ^<non-empty title> #dddd[a]$
Legacy leading:  ^dddd[a] <non-empty title>$
```

The implementation should express these as tested parsers, not a single permissive regular expression. Exact details:

- `dddd` is exactly four digits and preserves leading zeroes for display.
- The numeric value must match an existing positive `Disc.DiscIndex` before association.
- The optional segment is one lowercase ASCII letter in the initial release.
- New and leading formats are valid under every configured processed root.
- Parenthetical numbers are descriptive title text and are never a supported Disc ID form.
- If a name exposes multiple conflicting recognized tokens, mark it ambiguous and do not transform it.
- An unrecognized directory is not automatically an error; only catalog association candidates and relevant selected results need reporting.

### Disc locations

- One DiscIndex may map to zero, one, or many locations.
- Multiple roots are not a duplicate error by themselves.
- Distinct suffixes for one DiscIndex are intentional segments unless another validation fails.
- The same unsuffixed DiscIndex in staging and curated roots is expected overlap and should be labeled by root role.
- The same unsuffixed DiscIndex in two curated locations is reviewable, not silently collapsed.
- Multi-ID container folders are ambiguous until an explicit syntax or manual association design is approved.

### Track files

Disc-owned inventory rule:

- Every `.flac` beneath the nearest recognized disc location belongs to that disc-folder occurrence, including files in structural subfolders such as `disk N`.
- A leading integer may be parsed as the physical CD/file track number for display and ordering. Failure to parse a number does not exclude an otherwise valid FLAC observation.
- Never compare a physical filename number with `Track.TrackIndex` and never infer a catalog-track association from title text, composer text, FLAC tags, ordering, or filename similarity.
- The disc folder's parsed unique DiscIndex is the only catalog association for its physical files.

## Folder Tree Behavior

Add `folder tree` as a persisted leaf within `Music: Neoclassical`, recommended immediately after `index` because both are primary discovery views.

Recommended result layout:

- Use a tab strip for root selection.
- Show three root tabs with short labels and full-path tooltips: `CD-RIP`, `MUSIC`, and `LESS GOOD`.
- Use one reusable Folder Tree pane component and pane ViewModel type. Each root tab owns its own view state, while all panes read the same session location snapshot. Do not duplicate XAML, loading policy, or command logic per root.
- Persist the selected root tab under the Folder Tree view state.
- Selecting a tab reads the shared startup snapshot only; it does not scan or verify the corresponding root.
- Keep root tabs visible when a drive/root is unavailable and show an explicit unavailable status rather than an indistinguishable empty grid.
- Treat a missing configured genre directory as an empty successful category when its parent storage location is reachable; do not create it. Keep genuine storage/enumeration failures on their affected physical root pane rather than duplicating them into `Unknown`.
- Optionally show lightweight row counts in tab headers after data is loaded, provided the accessible tab names remain stable.

Confirmed fourth tab: `Unknown`. A catalog disc with no scanned/retained location cannot truthfully be placed under any physical root. Unknown contains one disc-level entry per such Neoclassical disc, never one entry per catalog track.

An `All roots` tab is a useful later enhancement for cross-root duplicate comparison, but it is not required for the first slice. A literal WPF TreeView with checkboxes is an alternative, but the reusable DataGrid pane remains the recommendation because scanning and transformations require reliable multi-selection, sorting, search, virtualization, and familiar keyboard behavior.

### Detachable root tabs

Provide EmEditor-style detach and reattach behavior for all four tabs: `CD-RIP`, `MUSIC`, `LESS GOOD`, and `Unknown`.

- Double-clicking a docked tab header detaches that tab from the main Folder Tree tab strip and opens it as a separate normal window.
- The detached window contains the same reusable pane—root identity, toolbar, search, grid, commands, status, and current rows—not a reduced preview.
- A tab has exactly one live visual host. Detaching removes it from the docked strip; it must never appear simultaneously in both places.
- Multiple tabs may be detached at once so two or more roots can be compared side by side.
- Each tab keeps independent selection, search, sort, grouping, scroll position, and command state while detached and after reattachment.
- All panes continue to observe the same committed session snapshot, so a successful refresh or transformation updates every relevant visible pane without rerunning startup loading.
- Moving or detaching a window never scans the filesystem, verifies paths, or writes SQL.

Reattachment:

- Dragging the detached window over the main Folder Tree tab strip displays a clear insertion/drop highlight.
- Releasing it on the strip closes the detached host and reattaches the same pane state into the canonical tab order.
- Dropping anywhere else leaves the window detached.
- Closing a detached tab window manually reattaches it rather than removing the root tab or losing its state.
- Provide an explicit `Reattach` command in the detached window and a `Detach` tab context-menu command as keyboard/accessibility alternatives to double-click and drag.
- Escape cancels an in-progress reattach gesture where the chosen WPF mechanics permit it; failed/invalid drops leave the window and state unchanged.

Window behavior:

- Detached panes are ordinary non-modal MusicLibrary windows suitable for separate monitors; they must not be always-on-top.
- Main application shutdown closes detached pane windows through one workspace coordinator without prompting or briefly reattaching them.
- Detachment is session state in the first release. Application restart begins with all tabs docked; do not add durable window-layout persistence yet.
- Reattachment must work across monitors, mixed DPI, negative virtual-screen coordinates, main-window resize/move, and a temporarily obscured tab strip.

WPF/MVVM ownership:

- Presentation owns `FolderTreeWorkspaceViewModel`, one `FolderTreePaneViewModel` per tab, docked/detached state, commands, and canonical tab order.
- Use one reusable `FolderTreePane` UserControl for docked and detached content.
- The WPF executable owns `DetachedFolderTreeWindow`, screen-coordinate conversion, window dragging, tab-strip hit testing, drop highlighting, focus restoration, and window lifecycle mechanics.
- Keep scan, SQL, path parsing, transformation, and root meaning out of code-behind.
- Prefer this focused host/coordinator over introducing a general-purpose docking dependency for four known tabs.

Stable columns:

- `CD track`
- `File path`
- `Status`

`Disc ID` is intentionally carried by the disc category heading, genre is carried by the selected genre view, and root/folder context is carried by pane scope and grouping; none is repeated as a row column. Naming format remains internal scan/transformation state because it is already evident from the visible relative folder group.

Grouping and row rules:

- Show the pane-wide filesystem scope once beneath the refresh toolbar as `Root: <root path>    Category: <genre folder>`; the `Unknown` pane truthfully displays `Root: unknown`.
- Reuse the selected genre's `index` disc category projection for `<DiscIndex>: <DiscTitle>`, then add filesystem context: group physical observations by the folder path relative to the configured genre root. Composer/performer information may be shown only as disc summary metadata; physical files must not be nested under a composer/category in a way that implies a catalog-track association.
- Apply the same disc and relative-folder grouping to known and stale physical observations. Preserve the absolute folder path in the row model for search, selection identity, scanning, and future commands, but do not repeat it on every file row.
- Keep disc categories ordered by numeric DiscIndex and relative-folder groups ordered beneath each disc. Visible-column sorting may order rows within those stable groups, but must not replace or reverse the group ordering.
- In this Neoclassical-only slice, place catalog discs with no retained/scanned folder occurrence in the `Unknown` tab rather than fabricating membership in a physical-root tab.
- Disc rows remain selectable even when unknown so `Refresh selected` has a target.
- Physical file rows remain selectable, but `Refresh selected` always refreshes their complete owning disc folder so renamed, added, removed, or moved sibling files are discovered truthfully.
- Multiple known locations produce multiple location rows; do not hide staging or split-segment occurrences.
- Retained observations that no longer agree with a current catalog association remain visible under their physical root with `stale` status; they do not become active candidates merely because the files still exist.
- Ambiguous and unavailable-root states remain visible and distinguishable from unknown.
- Search filters Disc ID, disc title/summary metadata, physical track number, root, path, and status without mutating scan state.
- Selecting a row may feed its `DiscId` into the existing editor workflow, but never supplies or implies a catalog `TrackId` for a physical file.

Commands:

- `Refresh selected`
- `Refresh current tab`
- `Convert selected to #dddd format...`
- `Convert selected to leading dddd format...`
- `Open folder` (read-only convenience, optional after core acceptance)

Command availability must be truthful. Conversion is disabled for unknown, unavailable, ambiguous, excluded, already-target-format, or non-folder rows.

## Editor File-Location Behavior

Add one compact, full-width `File locations` section to the existing detached editor immediately above the notes. It contains a read-only selectable list of all known absolute disc folder paths. Several roots, staging overlap, and split suffix folders are all shown rather than hidden behind a preferred scalar path.

The section is informational and must not participate in save, validation, dirty-state, or unsaved-change prompts.

Place one small icon-only refresh button beside the filepath list, with the tooltip and accessible name `Refresh filepaths`. This is a scan/reconcile command, not an editor for the text value.

Presentation rules:

- Resolve editor filesystem information solely by the displayed saved `Disc.Id`; the selected MusicLibrary catalog track is irrelevant to the lookup.
- Show every retained disc folder occurrence with its root/path and status. Do not show a `Track subpath`, preferred physical file, track-file conflict warning, or chooser.
- When the editor is opened from a Folder Tree row, the owning disc remains the editor identity, but the complete disc-level location list remains visible.
- Editor open must never access the audio filesystem: no root enumeration, path probing, `Directory.Exists`, file metadata read, or automatic scan/verification.
- Editor open must not issue a SQL location query; the disc-folder list is resolved from the already-loaded in-memory snapshot.
- Opening, selecting, saving, or reopening an editor must not change location verification timestamps or persisted path status.
- If no SQL disc-folder observation exists, show the literal value `unknown` rather than a blank or guessed path.
- If a last-known occurrence is stale, missing, or its root is unavailable, retain the path and show that status beside it.
- New unsaved discs/tracks show `unknown` because the disc does not yet have persistent catalog identity or filesystem association.
- Multi-track selection editing shows the union of disc locations when all selected rows belong to one disc; selections spanning several discs show `multiple`.
- Use read-only selectable text with horizontal scrolling or a full-path tooltip so long paths can be inspected and copied. Do not make the values look editable or disabled.
- Path lookup is an in-memory snapshot read and must use the editor's existing generation/version protection so rapid selection changes cannot apply locations from a previously displayed disc.
- An open editor refreshes its disc-location list after a successful Folder Tree scan or transformation affecting the displayed disc.
- The refresh icon is the only editor action that initiates filesystem verification. The editor may otherwise continue showing temporarily stale last-known disc locations until the user explicitly refreshes them or Folder Tree updates them.
- `Refresh filepaths` invokes the same Application disc-scan/reconciliation use case as Folder Tree for the currently displayed saved disc across configured roots; do not duplicate parsing rules in the editor ViewModel.
- If no folder is found, keep any last-known occurrence as stale/missing, report `not found`, and do not fabricate or clear evidence without an explicit persistence rule.
- Disable the button for a new unsaved disc, a multi-disc selection edit, or while an unsaved Disc ID change would make the scan identity ambiguous. The tooltip/status should explain that the record must be saved first where appropriate.
- Running the command must not save, discard, or incorporate unsaved catalog field edits. Its only write is the independently committed SQL location reconciliation.
- Use the normal busy/cancellation and error-reporting path so the editor remains truthful during a slow scan or unavailable root.

Application/Presentation seam:

- Add a focused Application snapshot/query contract returning the editor's disc-location collection for one or more `DiscId` values.
- Infrastructure loads the normalized SQL location tables into the shared snapshot during startup; the editor-facing lookup returns absolute disc folders, persisted statuses, and stable location identities from memory.
- `DiscEditorWorkspaceViewModel` owns loading and displaying the read-only disc-location collection; `DiscEditorModel` and `TrackEditorModel` remain editable catalog models and do not gain path properties.
- `DiscEditorWorkspaceViewModel` exposes `RefreshFilepathsCommand`, while the Application use case owns disc scanning and SQL reconciliation policy.
- `EditorWindow.xaml.cs` remains limited to WPF display/focus mechanics. No SQL or filesystem query belongs in code-behind.
- Preserve the canonical disc path and location identity in the read model so a later explicit `Open in Explorer` command can target the disc folder without changing the persistence contract. Do not expose that command yet.

## Transformation Contract

Transform only the selected unique catalog-bearing directories. Selecting several physical-file rows in one directory produces one proposed folder rename and a preview that shows every physical file beneath it, whether or not every row was selected.

Forward:

```text
0734 '1492' Conquest of Paradise - Vangelis
    -> '1492' Conquest of Paradise - Vangelis #0734
```

Compatibility forward:

```text
'1492' Conquest of Paradise - Vangelis (0734)
    -> '1492' Conquest of Paradise - Vangelis #0734
```

Reverse:

```text
'1492' Conquest of Paradise - Vangelis #0734
    -> 0734 '1492' Conquest of Paradise - Vangelis
```

Preserve the exact descriptive title and optional suffix. Reject rather than improvise when transformation is not lossless.

Every preview entry must contain:

- stable operation entry ID;
- source and target paths;
- parsed DiscIndex and suffix;
- root role;
- affected catalog-disc identity and physical-file paths;
- source inventory fingerprint;
- old/new component and longest-descendant path lengths;
- warnings and rejection reasons.

Before mutation:

- require explicit selected entry IDs and confirmation;
- revalidate that source state and inventory still match the preview;
- reject existing/case-insensitive duplicate targets;
- reject reparse points or paths escaping configured roots;
- reject invalid names and filesystem component overflow;
- never overwrite, merge, copy, or delete a target.

During and after mutation:

- journal `Started`, `Completed`, and `Failed` per directory with a unique run ID;
- use same-parent/same-volume rename mechanics;
- continue or stop according to an explicit batch policy, but always report partial truthfully;
- verify source absence, target presence, and inventory equivalence;
- update/reconcile SQL location rows only after verified filesystem success;
- retain enough journal data to offer a separately confirmed reverse operation;
- do not invoke FreeFileSync; the user remains responsible for previewing synchronization after local acceptance.

## Stages

### 1. Establish Filesystem Contracts And Fixtures

**Status:** Completed 2026-07-13

Deliverables:

- Application models for roots, parsed identities, locations, statuses, scan requests/results, and transformation plans.
- Pure format parser/formatter supporting trailing-hash and leading forms.
- Representative test fixtures from `F:\tree.txt` and safe synthetic files, including Unicode, quoted numbers, suffixes, nested folders, staging overlap, unknown IDs, ambiguity, long paths, and multi-ID containers.
- Explicit SQL schema, relationship, migration, and backup-version behavior.
- Quarantine or retire the superseded script's Apply path so it cannot apply ` -dddd[a]`; preserve reusable tests/logic as reference.

Verification gate:

- Unit tests prove exact round trips and rejection behavior.
- Architecture test/review confirms Domain remains unchanged and Application has no Infrastructure/Presentation/WPF dependency.
- No live audio path is changed.

Implementation result:

- Added persistence-independent Application contracts under `Application/Filesystem/` for roots, identities, observations, statuses, scan requests/results, and transformation plans.
- Added an anchored parser and formatter for the approved leading and trailing-hash identities. The provisional parenthetical compatibility branch was removed on 2026-07-15 after the owner confirmed those folders had all been renamed.
- Added focused fixtures/tests covering real `F:\tree.txt` names, Unicode, quoted and parenthetical title numbers, suffixes, structural folders, zero/invalid tokens, multiple-token ambiguity, staging/curated overlap, and long descriptive names.
- Kept the SQL schema, relationships, migration behavior, and backup-version rules explicit in this plan for Stage 2 implementation; no EF or Domain type was introduced in Stage 1.
- Quarantined the superseded PowerShell utility: `Apply` and `Rollback` fail immediately with the abandoned-convention warning, while the historical fixture logic remains as reference evidence.

Verification completed:

- `dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName~AudioFolderNameParserTests" /nodeReuse:false -p:UseSharedCompilation=false` — passed, 28 tests.
- `.\scripts\Test-AudioFolderNamingMigration.ps1` — passed; both retired mutation modes are blocked.
- `dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false` — passed with 0 warnings and 0 errors.
- `dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests" /nodeReuse:false -p:UseSharedCompilation=false` — passed, 273 tests.
- `dotnet list Application\MusicLibrary.Application.csproj reference` confirms Application still references only Domain; `Domain/` is unchanged.
- No `dotnet`, `MusicLibrary`, or `VBCSCompiler` process remained after verification, and no live audio path was accessed for mutation.

**User action:** No blocking user action. Plan-runner may continue automatically to Stage 2.

### 2. Implement SQL Location Persistence, Neoclassical Roots, And Scan

**Status:** Historical implementation completed 2026-07-13; track-level association rejected 2026-07-14 and corrected by Stage 3A

Deliverables:

- EF Core entities/configuration, repository, and migration for storage roots, disc locations, track locations, and scan/verification state.
- Native backup format update, validation, export, replacement mapping, and complete-track incremental mapping for SQL path records. Preserve older replacement and incremental compatibility by treating their absent filepath payload as an explicit empty set.
- Infrastructure filesystem reader and SQL-backed reconciliation service.
- Shared session location snapshot loaded during startup alongside the existing browser/catalog initialization, with atomic affected-entry refresh after committed writes.
- Exact first-slice root configuration for `F:\CD-RIP\NEOCLASSICAL`, `F:\MUSIC\NEOCLASSICAL`, and `F:\MUSIC - LESS GOOD\NEOCLASSICAL`; the broader `F:\CD-RIP\-incoming-` exclusion remains enforced.
- Targeted disc and track scanning with cancellation, progress, and root-unavailable handling.
- Deterministic track-index filename matching.
- Transactional upsert/invalidation rules that reconcile observations against current SQL catalog identities without changing catalog metadata.
- Explicit integration with Disc ID/track-move and delete workflows so stored paths cannot remain falsely attached to a changed catalog identity.

Verification gate:

- Migration and SQL integration tests cover constraints, catalog disassociation without observation loss, several locations per disc/track, conflict derivation, preference precedence, partial staging copies, split suffixes, missing roots, stale locations, track moves, deletes, catalog replacement, legacy/current native backups, legacy empty-filepath semantics, and atomic incremental catalog-plus-filepath updates.
- Contract tests inject filesystem adapters that fail on any call and prove native/legacy replacement and incremental imports perform SQL and snapshot work only.
- Snapshot tests cover one startup load, editor/Folder Tree shared reads, committed refresh, failed-write isolation, catalog invalidation/reload, and thread-safe replacement.
- A read-only live pilot scans a small selected set and produces no filesystem writes.

Implementation result:

- Added normalized EF Core entities/configuration and migration `AddAudioFileLocations` for seeded storage roots, nullable catalog associations, one-to-many disc/track observations, fixed SHA-256 path keys, statuses, verification timestamps, and the filtered single-preferred constraint.
- Added the read-only Windows filesystem adapter, deterministic FLAC track-index parser, cancellable selected/root scan contracts with progress and explicit unavailable-root/excluded handling, SQL reconciliation, conflict derivation, and confirmed root precedence.
- Added one immutable shared SQL snapshot loaded during application initialization. Scans, backup imports, DiscIndex changes, track moves, and deletes refresh it only after their SQL commit; failed refreshes leave the prior committed snapshot visible.
- Integrated catalog renumber/move/delete invalidation without moving audio: affected observations remain durable `stale` evidence, and deleted catalog foreign keys become null through `SetNull` relationships.
- Bumped native backup to version 6 with stable root/path and `DiscIndex`/`TrackIndex` identities. Replacement restores observations as unverified, incremental import replaces the complete filepath set only for added/updated tracks in the same transaction, skipped tracks remain untouched, and versions 3-5 supply an empty filepath set.
- Kept backup import SQL-only: the backup service has no filesystem-reader dependency and does not enumerate, verify, or mutate audio paths.

Verification completed:

- Migration and repository integration tests cover seeded roots, several verified locations, conflict/preference precedence, unavailable-root preservation, current/legacy replacement, atomic current incremental import, stale legacy empty payloads, DiscIndex invalidation, track moves, and catalog deletion without observation loss.
- Filesystem/snapshot tests cover anchored track names, mixed folder formats, split/nested nearest-disc association, selected scans, ambiguous duplicate indexes, missing roots, one startup load, committed refresh, and failed-refresh isolation.
- `dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false` — passed with 0 warnings and 0 errors.
- `dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests" /nodeReuse:false -p:UseSharedCompilation=false` — passed, 295 tests.
- Read-only live pilot through `WindowsAudioFilesystemReader` selected `F:\MUSIC\NEOCLASSICAL` DiscIndex `0006`, track `01`: one disc and one track matched with no issues; filename, length, and last-write timestamp were unchanged.
- No `dotnet`, `MusicLibrary`, or `VBCSCompiler` process remained after the completed verification run.

**User action:** No blocking user action. Plan-runner may continue automatically to Stage 3.

### 3. Add Folder Tree Navigation And Read-Only View

**Status:** Historical UI implementation complete; track-level projection/editor behavior rejected 2026-07-14 and corrected by Stage 3A

Deliverables:

- Stable `folder tree` navigation target inside `Music: Neoclassical`, recommended immediately after `index`; no other genre receives it in this stage.
- Root tab state for `CD-RIP`, `MUSIC`, `LESS GOOD`, and confirmed `Unknown`.
- One reusable Folder Tree pane/grid type with independent per-tab filtering, grouping, selection, search, scroll state, and column-width persistence.
- The same disc category and composer/performer subcategory headings as the adjacent Neoclassical `index` view.
- Double-click detach, multi-window comparison, drag-to-tab-strip reattach, explicit accessible Detach/Reattach commands, and close-to-reattach behavior.
- A focused detached-window workspace coordinator; no general docking framework or duplicated per-root view implementation.
- Known, `unknown`, ambiguous, excluded, and unavailable-root presentation.
- `Refresh selected` and `Refresh current tab` with cancel/progress/result summary; neither runs automatically when a view, tab, or editor opens.
- Selection-to-existing-editor mapping where safe; no change to editor save/delete semantics.
- Full-width read-only editor `File locations` section above notes with one `Disc filepath` and one relative `Track subpath`, or `unknown`.
- Context-preserving/preferred-pair resolution, generation-safe loading, and refresh after successful scans/transformations.
- Zero filesystem or SQL location access during editor open; load last-known values/status from the shared startup snapshot only.
- Compact icon-only `Refresh filepaths` button that reuses selected-track scanning, marks several verified pairs as a conflict, selects by the confirmed preference precedence, and asks the user only for equal-precedence ambiguity.

Verification gate:

- View/category state restoration does not change existing persisted keys; the new `Music: Neoclassical\folder tree` key and selected-tab key remain stable after release.
- Switching, detaching, moving, and reattaching tabs never trigger filesystem or SQL I/O and preserve each pane's sort, search, selection, scroll, and column state.
- A pane has exactly one live host; repeated double-clicks, reattach races, and detached-window close cannot duplicate or lose a tab.
- Drag-to-reattach is manually verified on the primary monitor, a secondary monitor, mixed DPI where available, and negative virtual-screen coordinates where available.
- Closing the main application shuts down all detached Folder Tree windows cleanly; closing one detached pane reattaches it.
- Keyboard/context-menu Detach and Reattach alternatives work without mouse dragging and expose stable accessibility names.
- Existing navigation, typed jump, search, grid sorting/grouping, editor selection, and column layouts remain intact.
- Folder Tree category/subcategory headings match Neoclassical `index` for the same catalog tracks, including composer-name formatting and performer fallback.
- Editor path rows do not affect `HasUnsavedChanges`, validation, save payloads, keyboard shortcuts, or editor-close prompts.
- Tests cover a single resolved pair, Folder Tree occurrence context, preferred catalog-view resolution, multi-location conflict warnings, precedence and equal-precedence choice, unknown, stale/unavailable, new unsaved rows, rapid selection changes, and multi-selection common/`multiple` display.
- Tests prove editor open/selection/save never calls the filesystem scanner, path-probing adapter, or SQL location repository and never advances verification timestamps.
- Tests cover refresh-button availability, single-candidate reconciliation, multiple-candidate conflict persistence, precedence selection, equal-precedence choice, no-result stale handling, cancellation/error state, unsaved Disc ID protection, and isolation from editor save/dirty state.
- Folder Tree selected-scan behavior is manually accepted before mutation commands are implemented.

Implementation result:

- Added the stable `Music: Neoclassical\folder tree` navigation leaf immediately after `index`, with `CD-RIP`, `MUSIC`, `LESS GOOD`, and `Unknown` panes projected from the shared startup snapshot. Selecting the view or switching tabs performs no scan or extra SQL read.
- Added one reusable grouped/searchable Folder Tree pane with independent selection, vertical/horizontal scroll offsets, and persisted per-pane column widths. Root panes include matched tracks, disc-only observations, transient scan issues, unavailable-root state, and last-known SQL rows; the Unknown pane projects catalog tracks without a verified occurrence.
- Added explicit cancellable `Refresh selected` and `Refresh current tab` commands with progress and result summaries. Successful reconciliation broadcasts the new snapshot to every visible Folder Tree/editor consumer without triggering another filesystem scan.
- Added EmEditor-style peer windows with tab-header double-click detach, explicit accessible Detach/Reattach commands, close-to-reattach, canonical tab ordering, duplicate-host guards, tab-strip drop highlighting, and screen-coordinate hit testing suitable for negative virtual coordinates and mixed-DPI WPF conversion.
- Added safe Folder Tree row-to-editor routing with occurrence context. The editor now shows one read-only disc filepath and relative track subpath above notes, an explicit icon-only refresh action, conflict/status presentation, preferred/context resolution, and no filepath contribution to editable models, save payloads, validation, or dirty state.
- Added equal-precedence preference selection and persistence, startup/test composition support, and SQL-snapshot notifications so editor refreshes immediately update all Folder Tree panes.
- Corrected startup sequencing after the first integrated build exposed a 21-second launch regression: ordinary catalog startup now renders before filepath preparation, persisted Folder Tree startup reverses that priority, and Folder Tree still prepares proactively in observed background work.
- Replaced eager constructor projection and row-by-row `ListCollectionView` churn with one indexed background projection and one bulk reset per pane. An editor already open while the snapshot finishes is refreshed from the same in-memory notification without querying on editor open.
- Corrected the Neoclassical workspace boundary after manual testing exposed all 8,212 catalog tracks in `Unknown`: Unknown projection and root-refresh matching now use only Neoclassical catalog tracks. The current database contains 303 such tracks.
- Enabled grouped row virtualization and recycling on the Folder Tree grid. Repeated tab display no longer realizes the complete grouped result set, and permanent per-tab visual caching remains deliberately unnecessary so detach/reattach stays simple.
- Replaced the temporary genre-only Folder Tree grouping with the same shared Application-layer disc category and composer/performer subcategory projection used by Neoclassical `index`. The filepath snapshot now carries the catalog composer/performer inputs required for that projection without adding editor-time SQL reads.
- Removed the now-redundant `Disc ID` and `Genre` row columns after manual review: Disc ID is visible in every disc category heading and Neoclassical is fixed by the selected view. The values remain in the row model for identity, filtering, and editor routing.
- Moved the remaining repeated root/folder context into the view hierarchy: each pane now shows its root and genre folder once below the toolbar, and each disc groups occurrences by the folder path relative to that genre root before the composer/artist group. Removed the `Root` and `Folder path` columns while retaining their absolute values internally.
- Increased the pane-wide root/category scope line from the inherited 12-unit WPF text size to 13 after manual accessibility review; broader user-configurable font scaling remains a separately scoped settings feature.
- Removed the `Format` column after manual review showed it merely restated the visible folder-name syntax. The parsed naming format remains in the row/location model for validation and transformation safety.
- Retained precise typed naming-format state internally, while replacing developer notation such as `dddd first` in presentation/search text with the approved concise labels `ID first` and `ID last`.

Automated verification completed:

- `dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false` — passed with 0 warnings and 0 errors.
- Focused Folder Tree, WPF-mechanics, editor, and audio-location repository tests — passed, 48 tests.
- Headless suite excluding both FlaUI collections, `Phase2WpfUiAutomationTests` and `Phase3PerformanceSmokeTests` — passed, 302 tests after the startup correction.
- Focused startup-order tests cover both ordinary-view-first and persisted-Folder-Tree-first startup. A deterministic 8,212-track projection test verifies a single collection reset and completes well inside its five-second regression guard; the focused Folder Tree suite completed in about 0.3 seconds.
- Both FlaUI collections passed after the scope/virtualization correction: 34 tests in 2 minutes 13 seconds, including Neoclassical Folder Tree path display, explicit detach/reattach, startup responsiveness, editor open/save/close performance, navigation, keyboard behavior, and repeated display of a synthetic 8,211-row grouped Unknown pane.
- The focused worst-case Folder Tree UI performance test passed in 2 seconds including launch/setup while retaining the three-second tab-action guard. The 8,212-track mixed-genre projection test emits exactly 303 Neoclassical Unknown rows, matching the current database genre count.
- The first post-correction FlaUI run found one editor-open timing assertion at 3.280 seconds against its three-second guard. An isolated rerun reproduced 3.171 seconds and showed that the stopwatch included a full Windows desktop automation-tree traversal. The test now locates MusicLibrary's editor top-level window first and verifies `DiscTitleBox` within that window, retaining the same three-second limit; the focused test passed in one second and the complete 33-test rerun passed.
- Focused automation initially exposed a real WPF `TabControl` crash when the selected pane was removed before selection changed. Detach now transitions selection first, supports the valid all-tabs-detached state, and the lifecycle plus complete desktop suite pass after the correction.
- `git diff --check` reported no whitespace errors; no `dotnet`, `MusicLibrary`, or `VBCSCompiler` process remained after verification.
- The repository's previously documented “non-UI” filter excludes only `Phase2WpfUiAutomationTests` but still includes the FlaUI-based `Phase3PerformanceSmokeTests`; both collections must be excluded from future headless runs.
- After the index-grouping refinement, the solution build again passed with 0 warnings/errors and the complete headless suite again passed all 302 tests. The stricter grouped FlaUI performance check is pending a fresh desktop-free confirmation.
- After removing the shared pane's redundant columns, an isolated app build passed with 0 warnings/errors while the user's running app retained the normal output locks; the focused Folder Tree presentation/mechanics set passed 11/11 and the complete headless suite passed 302/302 from the separate test output. No running user process was stopped.
- After adding pane scope and relative-folder grouping, the isolated app build passed with 0 warnings/errors, the focused Folder Tree presentation/mechanics set passed 11/11, and the complete headless suite passed 302/302. The updated FlaUI assertion for pane scope and relative grouping remains pending a desktop-free run.
- The focused XAML mechanics test now fixes the root/category scope line at 13 units until the proposed global font-size setting replaces hard-coded semantic sizes.
- After removing the visible format column, the isolated app build again passed with 0 warnings/errors and the focused Folder Tree XAML mechanics set passed 4/4.
- After normalizing hidden presentation/search format labels to `ID first`/`ID last`, the isolated build passed with 0 warnings/errors and the combined Folder Tree presentation/mechanics set passed 11/11.

**User action:** Historical acceptance gate superseded by Stage 3A. Stage 4 must not begin until the corrected disc-owned view passes automated and manual acceptance.

### 3A. Correct Filesystem Ownership To Disc-Level Inventory

**Status:** Completed and owner-accepted 2026-07-14

Deliverables:

- Replace `TrackFileLocations` with disc-owned `AudioFileLocations`; remove `TrackId`, preferred-file state, and track-level conflict derivation.
- Add a corrective EF migration that clears only provisional filesystem observations, preserves the catalog and configured roots, and installs the corrected schema. No audio path is accessed or mutated.
- Change scanning and selected refresh to operate on DiscIndexes. Every FLAC beneath the nearest recognized disc folder is retained whether or not its filename has a physical number.
- Change the shared snapshot and backup version 6 payload to disc folders plus disc-owned audio files. Versions 3-5 remain accepted with explicit empty disc-level filesystem inventory; the disposable incorrect draft version 6 shape is unsupported.
- Apply incremental filesystem payload once per participating disc in the same transaction as selected catalog changes; unaffected discs remain untouched and all import paths remain SQL-only.
- Reproject root tabs as disc -> relative folder -> physical files, without composer/track association. Project `Unknown` once per Neoclassical catalog disc with no retained/scanned folder occurrence.
- Make `Refresh selected` refresh complete owning discs even when a physical file row is selected; `Refresh current tab` remains a root scan.
- Replace editor track-subpath/preference/conflict UI with a read-only list of all known disc folder paths and statuses, resolved from the startup snapshot by `DiscId`. Keep explicit disc refresh and no editor-open SQL/filesystem I/O.
- Preserve the accepted startup sequencing, background preparation, bulk publication, virtualization, tab detach/reattach, search, pane scope, relative-folder grouping, hidden naming-format state, and filesystem-mutation boundary.

Verification gate:

- Migration integration proves catalog rows and seeded roots survive while provisional location observations are reset.
- Repository/scanner tests prove physical files 01-13 for Disc 907 all associate with the disc, no file associates with a catalog `TrackId`, unnumbered FLAC files are retained, subfolders use the nearest recognized disc, and selected refresh is disc-scoped.
- Backup tests prove corrected version 6 round-trip, versions 3-5 empty inventory semantics, disc-atomic incremental behavior, unaffected-disc preservation, and zero filesystem calls during import.
- Presentation tests prove one Unknown row/group per disc, root rows grouped only by disc and relative folder, physical files remain distinct, selected refresh deduplicates DiscIndexes, and no composer/category implies file-to-work mapping.
- Editor tests prove all disc locations display, split/root overlap is not a track conflict, no track subpath is shown, editor open remains snapshot-only, and refresh uses the saved disc identity.
- Full build, headless suite, focused FlaUI, and complete desktop suite pass. No live audio path is mutated.

Rollback point:

- Revert Stage 3A source/migration changes. Because the corrective migration resets only reproducible filepath observations, rollback does not restore or require any audio-file operation.

**User action:** No blocking user action. The product owner approved the persistence, backup, editor, refresh, and UI behavior changes and confirmed the desktop is free for FlaUI. Plan-runner may continue automatically through Stage 3A verification.

Stage 3A result:

- Replaced every catalog-track/file association with disc-owned `AudioFileLocations`; scanning retains all descendant FLAC files and optional filename numbers are display/order metadata only.
- Added corrective migration `ReplaceTrackLocationsWithDiscAudioFiles`; integration testing proves catalog rows and configured roots survive while only provisional location observations are reset.
- Corrected backup version 6, disc-atomic incremental import, versions 3-5 empty-inventory semantics, editor disc-folder display, Folder Tree physical projection, and explicit disc-scoped refresh.
- Verification passed: solution build 0 warnings/errors, current complete non-UI suite 307/307, current Phase 2 FlaUI 28/28, and current Phase 3 performance smoke 7/7. Phase 2 supplies three physical groups in deliberately scrambled source order and proves numeric category order from their actual screen positions. Regression coverage also preserves grouping under visible-column sorts, distinguishes an absent category folder beneath reachable storage from an unavailable root, and keeps root failures out of `Unknown`. No live audio path was mutated by automated tests.
- Code, architecture, and UI review found no material remaining defect. Durable rules, UI behavior, architecture, decisions, progress, handoff, installation, and user/project guidance were refreshed to the disc-owned model.

**User action:** Manually accept scanning, tab detach/drag reattach across the available monitor/DPI arrangements, editor disc refresh, and clean shutdown before Stage 4 begins.

### 3B. Rename Disc Folder Persistence Terminology

**Status:** Completed 2026-07-14

Deliverables:

- Rename the current SQL table from `DiscFileLocations` to `DiscFolderLocations` without dropping or recreating it.
- Rename the current EF entity, `DbSet`, audio-file foreign key/navigation, indexes, and constraints from `DiscFileLocation` terminology to `DiscFolderLocation` terminology.
- Preserve existing folder rows, audio-file rows, identities, associations, timestamps, and statuses through an explicit rename migration.
- Keep historical migrations unchanged and retain the corrected version-6 JSON property name `DiscFileLocations` for backup compatibility.
- Refresh durable architecture, decisions, progress, and handoff terminology after verification.

Behavior-preserving boundary:

- No scan, Folder Tree, editor, backup/import, catalog, or filesystem behavior changes.
- No live audio path is read or mutated by the migration.
- Existing corrected version-6 backups remain readable and newly exported version-6 backups retain their established JSON field names.

Verification gate:

- A focused migration integration test seeds a folder and physical-file row under the former schema, migrates to current, and proves both rows and their relationship survive under the renamed table/column.
- Existing repository, backup, presentation, and editor tests remain green.
- Solution build and complete non-UI suite pass with zero warnings/errors.

Rollback point:

- The migration `Down` path reverses the table, foreign-key column, index, and constraint names without transforming data.

Stage 3B result:

- Renamed the current EF entity, `DbSet`, root navigation, audio-file navigation/foreign key, table, indexes, and constraints to `DiscFolderLocation` terminology.
- Added migration `RenameDiscFileLocationsToDiscFolderLocations` with rename-only table/column/index operations plus constraint replacement; it contains no table creation, table deletion, inventory deletion, or filesystem operation.
- Added a LocalDB integration test that seeds the former schema, migrates forward, proves folder/file rows and their relationship survive, migrates backward, and proves both rows still survive.
- Preserved historical migrations and corrected version-6 JSON property names. Stabilized an existing proactive-preload test by awaiting its intentionally background call; no runtime behavior changed.
- Verification passed: isolated application build 0 warnings/errors, focused migration tests 3/3, and complete non-UI suite 308/308. The user's running application process was not stopped or modified.

### 4. Implement Transformation Planning And Preview

**Status:** Completed and owner-accepted 2026-07-15

Deliverables:

- Selected-row aggregation into unique directories.
- Pure forward/reverse plan generation.
- Collision, reparse-point, path-boundary, length, ambiguity, and changed-inventory rejection.
- Preview dialog showing ready/blocked entries, blocked reasons, and every affected physical file.
- No mutation code reachable until the preview model and tests are accepted.

Verification gate:

- Synthetic fixtures cover forward, reverse, compatibility-forward, suffix preservation, no-op, collision, nested selections, repeated locations, multi-ID rejection, and very long descendant paths.
- Code review confirms transformation planning is separate from execution.

Stage 4 result:

- Added pure Application planning for leading and trailing-hash input, including suffix preservation and stable plan/entry evidence.
- Added read-only Windows inspection for sibling collisions, descendant inventory, file size/timestamp fingerprints, reparse points, and root containment. Synthetic and disposable-directory tests never access the live `F:` roots.
- Folder Tree aggregates selected physical rows into unique disc folders and exposes both conversion directions only for eligible typed state. Mixed selections remain truthfully ready/blocked by the plan, with blocked reasons visible.
- Added a modal read-only preview containing source/target paths, suffix-aware Disc ID, root/catalog identity, stable entry ID, inventory fingerprint, path lengths, warnings/rejections, and every affected physical file. Its only action is Close.
- No executor interface, `Directory.Move`, journal writer, confirm action, or filesystem mutation command exists or is registered.
- Verification passed: solution build 0 warnings/errors; focused Stage 4 suite 29/29; complete non-UI suite 324/324; complete Phase 2 FlaUI suite 29/29; Phase 3 performance smoke suite 7/7. Code/UI review found no material remaining defect after typed-status command gating and complete preview evidence were added.

**User action:** Completed 2026-07-15. The owner manually accepted the read-only conversion preview and explicitly authorized Stage 5 implementation.

### 5. Implement Journaled Selected Transformations

**Status:** Completed 2026-07-15

Deliverables:

- Infrastructure directory rename executor with explicit ready entry IDs.
- Unique per-run operation and entry journal in SQL.
- Preflight revalidation, verified post-state, SQL-location reconciliation, crash recovery, and partial-failure reporting.
- Explicit reverse operation generated from verified journal state.

Confirmed Stage 5 safety behavior:

- The ready/blocked preview defines the batch; these are system-validation outcomes, every blocked entry shows its reason, and `Perform rename` submits every ready entry directly without an additional confirmation dialog.
- The complete ready set is revalidated before the first rename. Entries then execute in deterministic order and the batch stops immediately after the first failure; later entries remain journaled as not started.
- Recovery inspects durable journal state plus the actual source/target inventory. It may finalize a rename that verifiably completed before interruption, but it never automatically starts or repeats a filesystem rename.
- Reverse planning uses only verified completed journal entries, swaps their verified source/target identities, and passes through the same preview review, explicit execution, preflight, journaling, and post-verification path.

Verification gate:

- Disposable-filesystem tests cover success, interruption, stale preview, open-handle failure, collision introduced after preview, partial batch, retry, and reverse.
- No test writes to `F:`.

Stage 5 result:

- Added ready/blocked preview review with a labeled reason for blocked entries. Stage 6 testing removed the redundant per-entry checkbox and second confirmation dialog, corrected the former accepted/rejected wording, and moved the full execution guidance into the centered preview footer: `Perform rename` now submits every ready entry directly while blocked entries remain excluded. The unselected multi-folder state hides the per-folder detail form behind neutral guidance; selecting a ready folder explicitly reports passed planning checks and not-yet-performed execution, while a blocked folder shows its reason. An unexpected command failure remains visible in the preview and blocks unsafe immediate retry.
- Added serialized Application execution with whole-batch replanning, stable-evidence comparison, deterministic fail-fast ordering, verified target state, incomplete-journal blocking, startup recovery without rename replay, and separately reviewed reverse planning from completed journals.
- Added the same-parent Windows mutation adapter and durable `AudioFolderOperations`/`AudioFolderOperationEntries` SQL journal. Verified completion transactionally updates `DiscFolderLocations` and their physical files; operation journals are local runtime evidence and are not part of library backup import/export.
- Added migration `AddAudioFolderOperationJournals` and isolated SQL coverage for journal round-trip, recovered completion, transactional path/status reconciliation, and migration-chain creation.
- Disposable-root coverage passes for success, changed preview, introduced collision, actual open handle, partial failure, fresh retry, move-then-interrupt, recovery without replay, incomplete-operation blocking, and reverse. No automated test accesses the live `F:` roots.
- Structured code, architecture, and UI review found and corrected async-command exception escape and concurrent/incomplete-operation execution gaps. Documentation-refresh aligned formal rules, UI behavior, quality requirements, architecture, decisions, progress, and handoff.
- Verification passed: isolated application build 0 warnings/errors; complete non-UI suite 338/338 after the parenthetical cleanup, corrected `Unknown` completion status, simplified preview execution flow, and grouped affected-file projection; complete Phase 2 FlaUI suite 29/29 and Phase 3 performance smoke suite 7/7; `git diff --check` clean apart from existing line-ending notices.

**No blocking user action:** The owner completed and accepted the live round trip, representative playback, and FreeFileSync verification.

### 6. Run A Small Live Pilot

**Status:** Completed 2026-07-15

Pilot order:

1. scan a small set already in new `#dddd` format;
2. scan a small legacy set without renaming;
3. forward-convert one simple legacy folder;
4. verify every descendant and play representative FLAC files externally;
5. reverse it through the app and verify again;
6. forward-convert it once more only after the round trip is accepted;
7. preview FreeFileSync manually before allowing propagation.

Stop on any ambiguity, unexpected sync plan, path failure, content mismatch, or index inconsistency.

Stage 6 result:

- The owner completed the forward conversion, journal-derived reverse, and forward conversion again on the live pilot.
- Representative audio playback was confirmed after the round trip.
- FreeFileSync behavior was reviewed and accepted.
- The owner reported that the completed workflow works well; no path, content, Disc ID, or synchronization inconsistency remained.
- The updated Phase 2 FlaUI collection passed 29/29 after one transient editor-focus miss passed immediately in isolation and the full collection then passed cleanly. Phase 3 performance smoke passed 7/7.

### 7. Complete Documentation And Broader Acceptance

**Status:** Completed 2026-07-15

Deliverables:

- Record the durable naming, root, exclusion, one-to-many, unknown, and SQL-location decisions in `.agents/context/decisions.md` and architecture docs.
- Update `docs/business-rules.md`, `docs/ui-behaviour.md`, `docs/quality-requirements.md`, `docs/PROJECT_GUIDE.md`, README/user guidance, progress, and handoff.
- Explain that old and new formats may coexist indefinitely and that all transformations are selected, previewed, and journaled.
- Explain FreeFileSync remains an external manually previewed step.
- Archive this plan only after automated verification and explicit user acceptance.

Stage 7 result:

- Formal rules, UI behavior, quality requirements, architecture, durable decisions, project/user guidance, progress, and handoff describe the implemented disc-owned filesystem model and journaled transformation workflow.
- Stale Stage 6 approval blockers were removed after explicit owner acceptance of the live round trip, playback, and FreeFileSync verification.
- Final verification is clean: isolated build 0 warnings/errors; complete non-UI suite 338/338; Phase 2 FlaUI 29/29; Phase 3 performance smoke 7/7; `git diff --check` has no whitespace errors.
- The plan has been moved from `active` to `completed`.

## Verification Strategy

After meaningful code changes:

```powershell
dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false
dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false
```

Before any unfiltered or `Phase2WpfUiAutomationTests` run, warn the project owner and wait until the computer is free.

Testing layers:

- pure parser/formatter and reconciliation unit tests;
- EF Core migration, disc-owned observation, disassociation/stale-retention, backup-format, replacement, and recovery integration tests;
- disposable-directory Infrastructure integration tests;
- Presentation view-model tests for navigation, state, command availability, progress, selection, and truthful statuses;
- editor view-model tests for snapshot-backed disc-location collection loading, generation protection, refresh, multi-disc display, and dirty-state isolation;
- editor refresh-command tests and focused WPF automation for icon accessibility, progress, and focus preservation;
- a no-I/O-on-editor-open contract test using scanner/probe and SQL-location-repository fakes that fail immediately if invoked;
- focused WPF automation for the new navigation/view, detachable-window lifecycle, explicit Detach/Reattach commands, and regression-sensitive grid behavior;
- manual verification for tab-header double-click, whole-window drag/drop reattachment, drop highlighting, multi-monitor/DPI behavior, focus, and side-by-side comparison;
- read-only live scan pilot;
- explicitly approved single-folder live round trip;
- manual Resonic playback and FreeFileSync preview acceptance.

Post-completion user test: mandatory.

## Final User Test Instructions

### Prerequisites

- Use the accepted Neoclassical test database and the three configured `NEOCLASSICAL` roots.
- Stop or pause FreeFileSync and other tools that may change the pilot folders before any transformation test.
- Keep the first pass read-only; perform a live rename only after scanning and UI behavior are accepted.

### Required actions

1. Open `Neoclassical > folder tree` and verify the `CD-RIP`, `MUSIC`, `LESS GOOD`, and `Unknown` tabs show startup-snapshot state without touching the filesystem.
2. Confirm every Folder Tree tab shows its root and `NEOCLASSICAL` category once beneath the toolbar, then groups physical rows by red `<DiscIndex>: <DiscTitle>` and relative folder path beneath the configured `NEOCLASSICAL` root. Confirm the only row columns are `CD track`, `File path`, and `Status`; no composer/performer group implies a file-to-work mapping; `Unknown` contains one entry per Neoclassical disc without a scanned/retained folder, switching away and back is immediate, and an unavailable root is labeled rather than shown as an unexplained empty result.
3. Set independent search, sort, selection, and scroll positions in two tabs.
4. Double-click one tab, confirm it becomes a peer window, and compare it beside a still-docked tab.
5. Detach a second tab; confirm both windows remain independent and both reflect committed snapshot updates.
6. Drag a detached window onto the highlighted main tab strip and release; confirm it reattaches once in canonical order with state preserved.
7. Repeat reattachment through the explicit keyboard-accessible command, then close another detached pane and confirm close-to-reattach behavior.
8. Exercise detach/reattach on every available monitor and DPI arrangement, including negative virtual-screen coordinates where present.
9. Open an existing track editor and confirm all known disc folder paths are displayed immediately, read-only, snapshot-backed, and cause no scan. Confirm there is no track subpath or track-file conflict claim; then use the refresh icon and verify its explicit disc-scan/result behavior.
10. Prepare a multi-folder conversion preview. Confirm it initially shows every affected file grouped beneath the correct Disc ID/source folder and only neutral selection guidance—no empty blocked, warning, execution, or fingerprint headings. Select one ready folder and confirm only its evidence remains with `Ready to rename`, passed planning checks, `Warnings: none`, and `Not yet performed`; select a blocked folder if available and confirm its actual reason is shown; click the selected folder again and confirm the neutral complete grouped list returns.
11. After read-only acceptance, execute the approved single-folder forward/reverse pilot, verify SQL and snapshot state, play representative audio, and inspect the FreeFileSync preview before propagation.
12. In disposable source/target test databases, export a corrected version 6 backup containing disc-owned filepath observations, change one participating disc's catalog entry and filesystem inventory in the source, and incrementally import it into the target. Confirm the catalog change and complete disc inventory update together, an omitted former active observation becomes `stale`, and an unaffected control disc remains wholly unchanged.
13. Incrementally import a version 5-or-older backup into a disposable database containing known filepath observations. Confirm a participating disc receives an empty active filesystem inventory and its former observations become `stale`, an unaffected disc remains unchanged, and an explicit later refresh can repopulate the inventory.
14. Before and after both import tests, fingerprint the representative audio folders/files and confirm that backup import caused no filesystem enumeration side effects or on-disk content/name/timestamp changes.

### Expected safety behavior

- Detach, window movement, reattach, tab selection, and editor open cause no filesystem or SQL-location I/O.
- Invalid drops leave the pane detached and unchanged; no tab is duplicated or lost.
- Closing MusicLibrary closes all detached pane windows without orphan processes or reattach flashes.
- Ambiguous folder identities remain visible, unavailable roots remain truthful, and transformations remain previewed and journaled.
- Incremental import never commits participating catalog changes without the same disc's complete filepath-state changes; a failed combined update rolls back both.
- Backup replacement and incremental import never probe or mutate the audio filesystem; only their SQL rows and post-commit in-memory snapshot may change.

### Cleanup

- Reattach all panes or close MusicLibrary; the next startup begins with all tabs docked.
- Retain pilot journals and verification reports until local playback and FreeFileSync results are accepted.
- Reverse the pilot through its verified journal if acceptance fails; never overwrite or merge a conflicting path manually.

Post-completion user test: mandatory.

## Decision Gates Before Implementation

Current decisions:

1. Confirmed: `folder tree` is a selectable leaf inside `Music: Neoclassical`; recommended placement is immediately after `index`.
2. Confirmed direction: four tabs (`CD-RIP`, `MUSIC`, `LESS GOOD`, `Unknown`) use one reusable grouped multi-select pane type with independent per-tab state.
3. Superseded 2026-07-14: storage roots, disc folders, and disc-owned physical audio-file observations are persisted in normalized SQL location tables. No physical file is associated with a MusicLibrary catalog track.
4. Reverse transformation always targets the ordinary leading form `dddd[a] <title>`; only leading and trailing-hash identity forms are supported.
5. Superseded 2026-07-14: filename numbers are optional physical ordering/display data only. Every FLAC beneath the nearest recognized disc folder belongs to that disc, and no catalog-track matching or guessing occurs.
6. Confirmed: double-click detaches any root tab into a peer window; dragging that window back to the tab strip reattaches it for EmEditor-style side-by-side comparison.
7. Recommended implementation boundary: focused in-repository WPF host/coordinator, not a general-purpose docking dependency; detached layout is not persisted in the first release.

Additional decisions:

8. Confirmed: initial population is an explicit user action through `Refresh selected` or `Refresh current tab`. Never enumerate a root merely because Folder Tree, a tab, or an editor was opened. A cross-root `Refresh all` command is deferred until the per-tab workflow is accepted.
9. Superseded 2026-07-14: several physical files beneath one disc folder are ordinary disc inventory, never a catalog-track conflict. The editor lists all known disc folders and has no preferred physical file or track-file chooser.
10. Confirmed with correction: when a Disc ID or disc catalog record changes, retain prior disc-folder/file observations as `stale` rather than silently delete them. Catalog-track moves/deletes do not affect disc-owned filesystem inventory. Physical-root tabs show stale evidence while `Unknown` is one entry per disc lacking any retained/scanned location.
11. Confirmed with correction: full backup/replacement includes roots, disc-folder observations, and disc-owned audio files keyed by DiscIndex/root/path. Incremental import updates each participating disc's complete filepath state once in the transaction; unaffected discs remain wholly untouched.
12. Confirmed with correction: versions 3-5 remain valid and supply explicit empty disc-level filesystem inventory for participating discs. Corrected version 6 is the first supported filepath shape; the single incorrect pre-release version 6 backup will be deleted and is not supported.
13. Confirmed safety invariant: importing any backup affects SQL and the committed in-memory snapshot only. It never accesses or changes actual audio folders/files on disk.
14. Confirmed: the corrective migration preserves the catalog and configured roots, resets only provisional filesystem observations, and requires explicit rescanning. Deleting the whole database is unnecessary.

## Completion Log

- 2026-07-12: Replaced the one-shot ` -dddd[a]` migration direction with a gradual in-app Folder Tree workflow and the approved `<title> #dddd[a]` format.
- 2026-07-12: Verified the converted `MUSICAL & PLAYS` sample uses four-digit trailing hash IDs and sampled FLAC filenames use leading two-digit track indexes.
- 2026-07-12: Moved the previous migration plan to `superseded`; its live manifest has never been applied and is not authorized for use.
- 2026-07-12: User confirmed that disc and track filepaths must also be captured in SQL. Replaced the AppData index design with normalized one-to-many SQL location tables and SQL-backed operation recovery.
- 2026-07-12: User required paths to be visible together above editor notes, without editing or Explorer launch yet. The editor shows one resolved `Disc filepath` plus the displayed track's relative `Track subpath`; alternate occurrences remain in Folder Tree.
- 2026-07-12: User added a small editor action to read/set the displayed path pair again and chose a refresh icon over the longer `Locate file again` wording. Planned an icon-only `Refresh filepaths` action that reuses Folder Tree scanning and persists one preferred pair.
- 2026-07-12: User explicitly prohibited automatic filepath verification when the editor opens to protect response time. Editor open displays last-known persisted state from the session snapshot; the refresh icon is its sole filesystem-verification trigger.
- 2026-07-12: User clarified that filepath rows should be included in application startup loading rather than queried again for the editor. Added one shared session snapshot loaded with initialization; editor open now performs no filepath SQL or filesystem I/O.
- 2026-07-13: User scoped the first Folder Tree view to the `Music: Neoclassical` navigation list with three roots: `F:\CD-RIP\NEOCLASSICAL`, `F:\MUSIC\NEOCLASSICAL`, and `F:\MUSIC - LESS GOOD\NEOCLASSICAL`. Tabs are the leading UI direction; one reusable pane implementation and a fourth `Unknown` tab were recommended.
- 2026-07-13: User accepted the `Unknown` tab and added EmEditor-style tear-off tabs: double-click detaches a tab to a peer window and dragging the window back to the main tab strip reattaches it. Revised the UI to one reusable pane type with independent per-tab state and a focused WPF workspace coordinator.
- 2026-07-13: User confirmed that several verified files for one track are a conflict, not merely alternate locations. Folder Tree marks every occurrence, the Track Editor shows a conflict warning beside the precedence-selected pair, and equal-precedence ambiguity still requires user choice.
- 2026-07-13: User confirmed that observations displaced by catalog identity or association changes remain visible with `stale` status rather than being silently deleted.
- 2026-07-13: User confirmed explicit initial population through `Refresh selected` and `Refresh current tab`, with no automatic scan on view, tab, or editor open and no first-release cross-root refresh.
- 2026-07-13: User modified and confirmed the native-backup contract: incremental import is not catalog-field selective. When a track is added or updated, its complete filepath observations are imported atomically with its other fields; a skipped track is untouched.
- 2026-07-13: User confirmed legacy compatibility and the import safety boundary. Version 5 and older backups remain importable with filepath treated as an empty field, and every backup import is SQL-only with no access to or mutation of actual audio files.
- 2026-07-13: Stage 1 completed. Added Application filesystem contracts, anchored lossless folder parsing/formatting, 28 focused fixtures/tests, and hard quarantine guards for the superseded migration utility. Full build and 273-test non-UI suite passed; no live audio path was changed.
- 2026-07-13: Corrected the integrated startup regression. Ordinary views now display their catalog rows before filepath/Folder Tree background preparation; persisted Folder Tree startup loads its SQL snapshot and projection first. Folder Tree uses indexed background projection plus one bulk collection reset per pane. Build and all 302 non-UI tests pass; post-correction FlaUI and manual Visual Studio timing remain pending.
- 2026-07-13: User confirmed the corrected startup is much better. Post-correction FlaUI verification passed all 33 tests. The editor-open performance check was also made more accurate by scoping automation discovery to MusicLibrary's editor window instead of traversing the entire Windows desktop, without changing its three-second threshold.
- 2026-07-13: Manual tab testing exposed a second responsiveness defect: `Unknown` incorrectly contained the entire 8,212-track catalog and the grouped Folder Tree grid lacked virtualization. Scoped Unknown/root-refresh candidates to Neoclassical (303 current tracks), enabled grouped recycling virtualization, and added a worst-case 8,211-row repeated-tab FlaUI test. All 34 desktop tests pass; permanent tab-content caching is not needed.
- 2026-07-13: During remaining manual acceptance, the user requested that Folder Tree use the same catalog organization as Neoclassical `index`. Extracted the index disc/composer grouping into a shared Application projection and applied it to every Folder Tree pane; build and all 302 headless tests pass, with the stricter grouped FlaUI performance rerun pending desktop availability.
- 2026-07-13: Manual review of the index-style grouping made the `Disc ID` and `Genre` row columns redundant. Removed both from the reusable Folder Tree pane while retaining their underlying row data for behavior and search.
- 2026-07-13: User refined the filesystem hierarchy after reviewing populated root tabs. Root plus genre folder are now pane-wide scope, while the path beneath that genre folder is a group between disc and composer/artist; the repeated `Root` and absolute `Folder path` columns were removed without changing persisted absolute path identity.
- 2026-07-14: User requested one immediate readability adjustment and proposed a future additive base-font setting. Increased Folder Tree root/category scope text from inherited 12 to explicit 13; global semantic font tokens/settings require separate approval and implementation scope.
- 2026-07-14: User removed the Folder Tree `Format` column from the accepted design because the relative folder group already communicates leading/trailing ID syntax more directly. Naming format remains internal state for later conversion logic.
- 2026-07-14: User approved concise human-facing naming labels `ID first` and `ID last`, while leaving internal typed format naming to the implementation. Updated the hidden presentation/search text accordingly; typed parsing and transformation state remain unchanged.
- 2026-07-14: Disc 0907 demonstrated that MusicLibrary catalog tracks are compositions/catalog entries while physical CD tracks may split one composition across several FLAC files. The user rejected every catalog-track/file association. Approved the disc-owned model: unique DiscIndex identifies the disc folder; every descendant FLAC belongs only to that disc occurrence; Folder Tree never infers a work mapping; selected refresh is disc-scoped; Unknown is one entry per unscanned disc; the editor lists all disc folder paths and no track subpath; incremental backup applies complete inventory per participating disc; the single incorrect draft version 6 backup is disposable; and the corrective migration resets only provisional location observations while preserving catalog data and all on-disk files.
- 2026-07-15: Stage 6 manual testing exposed that `Unknown` showed the aggregate physical-file scan count even when its catalog projection was empty. Corrected the completion status to report remaining unknown catalog discs; focused Folder Tree tests and the complete 337-test non-UI suite pass.
- 2026-07-15: Stage 6 manual testing found the second per-entry `Apply` checkbox and subsequent confirmation dialog unnecessarily cumbersome after the source folders had already been selected and reviewed. Removed both friction points and their unused confirmation service; corrected the misleading accepted/rejected terminology to system-determined ready/blocked with an explicit `Blocked because` explanation; `Perform rename` submits every ready entry directly while blocked entries remain excluded; and the full revalidation, fail-fast, collision, journal/reversal, and FreeFileSync guidance is centered in the preview footer. At that checkpoint the lock-safe complete non-UI suite passed 337/337 and the isolated build had zero warnings/errors; updated FlaUI and manual visual acceptance had not yet run.
- 2026-07-15: The first live rename succeeded. Multi-folder review then exposed that the affected-file pane showed only the implicit first folder without identifying that scope. The preview now starts unselected with a comprehensive file list grouped by Disc ID/source folder, filters to a clicked folder, and restores all groups when that selected row is clicked again. The lock-safe complete non-UI suite passes 338/338 and the isolated build has zero warnings/errors; updated FlaUI/manual visual acceptance remains pending.
- 2026-07-15: The new all-folder view exposed empty per-folder labels that looked like blocking warnings and a prior execution outcome. The preview now hides the complete per-folder detail form while nothing is selected and shows neutral guidance instead. Selecting a ready folder reports `Ready to rename`, passed planning checks, `Warnings: none`, and `Not yet performed`; selecting a blocked folder shows its actual reason. At that checkpoint focused preview/presentation coverage passed 17/17, the lock-safe complete non-UI suite passed 338/338, and the isolated build had zero warnings/errors; final manual visual and FlaUI acceptance had not yet run.
- 2026-07-15: The owner accepted the complete live pilot after forward, reverse, and forward conversion, representative playback, and FreeFileSync verification. The updated Phase 2 FlaUI collection passes 29/29 and Phase 3 performance smoke passes 7/7. Stage 7 documentation reconciliation is complete and the plan is archived as completed.
- 2026-07-14: User approved the clearer `DiscFolderLocations` persistence terminology. Stage 3B renames the current table, entity, audio-file foreign key, indexes, and constraints without recreating tables or losing observations; historical migrations and the corrected version-6 JSON property remain compatible with their established names.
- 2026-07-14: Stage 3B completed. The rename-only migration passed forward/rollback data-preservation coverage, the isolated build passed with zero warnings/errors, and the complete non-UI suite passed 308/308.
