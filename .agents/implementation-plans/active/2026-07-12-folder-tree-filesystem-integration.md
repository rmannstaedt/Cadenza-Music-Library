# Folder Tree Filesystem Integration

**Status:** Active — Stages 1-2 completed; Stage 3 implemented and awaiting manual acceptance
**Created:** 2026-07-12  
**Last updated:** 2026-07-13  
**Owner/context:** MusicLibrary 1.4.0 gradual audio-folder discovery and naming migration

## Goal

Add a `Folder Tree` view inside the `Music: Neoclassical` navigation list as the first implementation slice. It reconciles the Neoclassical SQL catalog with three explicit workstation roots, persists known folder and FLAC locations in SQL, shows the known path for every disc and track, represents missing associations truthfully as `unknown`, and safely converts selected catalog-bearing folder names between the legacy and new conventions.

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
- Disc and track filesystem locations are durable SQL data, including support for several locations per disc or track.
- Paths are stored in separate normalized location tables rather than single path columns on `Disc` or `Track`.
- More than one verified file for the same catalog track is always a `conflict`, even when precedence supplies the single path displayed in the Track Editor.
- Preferred track-path precedence is an existing verified manual preference first, then `MUSIC`, `MUSIC - LESS GOOD`, and `CD-RIP`; equal-precedence ambiguity requires an explicit choice.
- A filesystem observation displaced by a Disc ID change, track move, catalog deletion, or replacement is retained as `stale` rather than silently deleted.
- Native incremental import treats an added or updated track as one complete record: its filepath observations are imported in the same transaction as its catalog fields. A skipped track's catalog fields and filepath observations both remain untouched.
- For backup versions that predate filepath support, the absent filepath payload is an explicit empty filepath state during both replacement and incremental import; it is not interpreted as “preserve local filepath data.”
- Backup import writes catalog and filepath state to SQL only. It never scans, verifies, moves, renames, creates, overwrites, or deletes any audio folder or file.
- The detached editor displays one resolved disc filepath and one relative track subpath together above the notes. It does not edit paths in the initial release.
- The existing 1.4.0 catalog editor, Disc ID editing, selection moves, and deletion behavior remain unchanged.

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
- reconciliation models keyed by `DiscIndex` and `TrackIndex`;
- one-to-many location semantics for split discs and staging overlap;
- `known`, `unknown`, `conflict`, `stale`, `ambiguous`, `excluded`, and `unavailable-root` status rules;
- scan-selected and transformation-plan use cases;
- safety validation before a mutation is authorized.

Application contracts may describe roots, directory/file observations, operation plans, and journals, but must not depend on WPF, EF, PowerShell, or concrete `System.IO` traversal implementations.

### Infrastructure

Own external implementation details:

- Windows directory and FLAC-file enumeration;
- same-volume directory rename mechanics;
- reparse-point, collision, component-length, and path-boundary checks;
- EF Core persistence for storage roots, disc-folder locations, track-file locations, and operation journals;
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

### `DiscFileLocations`

- internal primary key;
- nullable `DiscId` foreign key to `Discs.Id` so an observation can survive catalog deletion/replacement as stale evidence;
- observed numeric DiscIndex parsed from the folder name, independent of the current catalog association;
- required `AudioStorageRootId` foreign key;
- normalized relative folder path;
- optional lowercase segment suffix;
- observed naming format (`Leading`, `TrailingHash`, or `LegacyParenthetical`);
- last-seen and last-verified UTC timestamps;
- verification/status information sufficient to distinguish known, stale, and missing.

Allow many rows per disc and allow stale/unmatched observations with no current disc association. Enforce a case-insensitive unique root-plus-relative-path constraint so one physical directory cannot silently become two SQL locations.

### `TrackFileLocations`

- internal primary key;
- nullable `TrackId` foreign key to `Tracks.Id` so an observation can survive a track move, deletion, or catalog replacement as stale evidence;
- observed numeric track index parsed from the filename;
- required `DiscFileLocationId` foreign key;
- normalized path relative to the disc folder, including any `disk N` subdirectory;
- preferred flag for ordinary catalog/editor resolution;
- last-seen and last-verified UTC timestamps;
- verification/status information.

Allow many rows per track so curated and staging copies remain visible, and allow stale/unmatched observations with no current track association. Enforce a case-insensitive unique disc-location-plus-relative-file-path constraint and at most one preferred non-stale location per track. A preferred `TrackFileLocation` selects both the editor's disc folder through `DiscFileLocationId` and its relative track subpath, keeping the displayed pair coherent. More than one verified location associated with one catalog track sets the track-level `conflict` condition regardless of which row is preferred.

### `AudioFolderOperations` And Entries

Persist transformation run identity, approved source/target paths, inventory fingerprint, state transitions, errors, and verification outcome. This is required because a filesystem rename and a SQL transaction cannot be one atomic transaction.

Persistence rules:

- SQL records are the durable path index used by Folder Tree; the filesystem remains the authority for whether a path currently exists.
- `unknown` is normally derived from a catalog disc/track having no currently verified location, not represented by a fabricated path row.
- `conflict` is derived when one catalog track has more than one verified file observation. All occurrences remain visible in Folder Tree and the Track Editor retains a conflict warning beside its preferred pair.
- `stale` preserves a prior filesystem observation whose catalog association or observed identity no longer matches current catalog truth; it is evidence to reconcile, not an active location candidate.
- A missing/unmounted root is `unavailable-root`, not evidence that every stored location was deleted.
- A successful selected scan upserts observations for the selected identities and must not erase unrelated locations.
- A completed root scan may mark previously known locations missing only after that root was enumerated successfully.
- Deleting a track or disc disassociates its observations and marks them stale; it does not erase the evidence merely because the catalog row disappeared.
- Moving a track to another Disc ID through the 1.4.0 catalog workflow does not claim that its FLAC moved. Its prior observation remains stale, and the moved track is `unknown` until a scan or filesystem operation establishes a valid new association.
- Changing a DiscIndex must never rewrite a folder name implicitly. Observations carrying the prior token become stale until scanning or a separately previewed Folder Tree transformation reconciles them.
- Full catalog replacement must import/remap locations by `DiscIndex` and `TrackIndex`, never by database primary keys from the source database.

### Session location snapshot

Load the SQL storage roots and location rows once during application initialization into a shared, immutable/session-safe in-memory snapshot keyed by Disc/Track and location identity.

- Start the location snapshot load alongside the existing initial browser/catalog work rather than after the user opens an editor.
- Do not force the one-to-many location tables into the existing `Disc`/`Track` object graph or a row-producing join that duplicates catalog rows. A focused location query may populate the shared snapshot during the same startup phase.
- `Folder Tree`, editor path display, and candidate selection read the same snapshot rather than maintaining separate caches.
- Editor open must never initiate or await a new SQL query for locations.
- A successful scan, preferred-location choice, transformation, catalog track move/delete, or catalog replacement updates SQL first and then atomically refreshes or invalidates the affected snapshot entries.
- Failed SQL writes leave the existing snapshot unchanged and must not display uncommitted location state.
- Application shutdown discards the snapshot; SQL remains the durable source loaded at the next startup.
- Loading the snapshot does not verify the filesystem or change last-seen/verification state.

The native JSON format must be bumped and include storage roots and location rows keyed by `DiscIndex`/`TrackIndex`, never source-database primary keys. Replacement import restores filepath observations as last-known/unverified. Incremental import applies the complete filepath-observation set for every track selected by the existing `LastModified` planning rules in the same SQL transaction as that track's other imported fields. Imported observations are remapped/upserted by stable root/path and catalog identities; previously active observations omitted from the imported track become `stale` rather than being deleted. Tracks that the incremental planner skips are not changed in any respect, including filepath state.

An incremental backup row never silently means “update catalog fields but leave filepath fields local.” For backup versions that predate filepath support, the missing payload is normalized to an explicit empty filepath set. When such a track is added it starts `unknown`; when such a track is updated, its formerly active observations become `stale` and it has no verified current location until the user explicitly refreshes it. Skipped tracks remain wholly untouched.

Every replacement or incremental backup import is SQL-only. It may store imported path text, create or change SQL associations/statuses, and refresh the in-memory SQL snapshot after commit, but it must not call the filesystem enumeration, probing, rename, or mutation adapters. Imported current-format paths begin as last-known/unverified; legacy empty paths are easily corrected later through the explicit Folder Tree/editor refresh commands.

## Recognition And Matching Rules

### Folder identity

Recognize only anchored leaf-folder tokens:

```text
New:             ^<non-empty title> #dddd[a]$
Legacy leading:  ^dddd[a] <non-empty title>$
Legacy musical:  ^<non-empty title> (dddd[a])$   read compatibility only
```

The implementation should express these as tested parsers, not a single permissive regular expression. Exact details:

- `dddd` is exactly four digits and preserves leading zeroes for display.
- The numeric value must match an existing positive `Disc.DiscIndex` before association.
- The optional segment is one lowercase ASCII letter in the initial release.
- New and leading formats are valid under every configured processed root.
- The parenthetical form is accepted only for compatibility with already-processed `MUSICAL & PLAYS` locations; it is never a transformation target.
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

Initial deterministic rule:

- Under a recognized disc location, match `.flac` files whose base name begins with a two-or-more digit integer followed by a separator such as space-hyphen-space.
- Compare that integer to `Track.TrackIndex` within the matched DiscIndex.
- A unique match is known; no match is unknown; multiple matches are ambiguous.
- For split discs, a track may be known in one segment while other tracks are known in another.
- Do not guess by title similarity.
- FLAC metadata/tag fallback is a later extension and requires separate fixtures and approval if filename matching proves insufficient.

## Folder Tree Behavior

Add `folder tree` as a persisted leaf within `Music: Neoclassical`, recommended immediately after `index` because both are primary discovery views.

Recommended result layout:

- Use a tab strip for root selection.
- Show three root tabs with short labels and full-path tooltips: `CD-RIP`, `MUSIC`, and `LESS GOOD`.
- Use one reusable Folder Tree pane component and pane ViewModel type. Each root tab owns its own view state, while all panes read the same session location snapshot. Do not duplicate XAML, loading policy, or command logic per root.
- Persist the selected root tab under the Folder Tree view state.
- Selecting a tab reads the shared startup snapshot only; it does not scan or verify the corresponding root.
- Keep root tabs visible when a drive/root is unavailable and show an explicit unavailable status rather than an indistinguishable empty grid.
- Optionally show lightweight row counts in tab headers after data is loaded, provided the accessible tab names remain stable.

Confirmed fourth tab: `Unknown`. Catalog discs/tracks without a verified location cannot truthfully be placed under any physical root. This tab preserves the earlier requirement that unknown paths remain visible under the relevant genre while keeping all root tabs honest.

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
- Keep scan, SQL, path parsing, transformation, preferred-location, and root meaning out of code-behind.
- Prefer this focused host/coordinator over introducing a general-purpose docking dependency for four known tabs.

Stable columns:

- `Disc ID`
- `Track`
- `Title`
- `Genre`
- `Root`
- `Folder path`
- `File path`
- `Format`
- `Status`

Grouping and row rules:

- Group first by catalog genre.
- Group known rows by their relative folder location.
- In this Neoclassical-only slice, place missing disc/track associations in the `Unknown` tab rather than fabricating membership in one of the three physical-root tabs.
- Disc rows remain selectable even when unknown so `Refresh selected` has a target.
- Track rows remain selectable independently.
- Multiple known locations produce multiple location rows; do not hide staging or split-segment occurrences.
- When one catalog track has several verified file occurrences, mark every occurrence as `conflict` in Folder Tree even though one preferred row supplies the ordinary editor display.
- Retained observations that no longer agree with a current catalog association remain visible under their physical root with `stale` status; they do not become active candidates merely because the files still exist.
- Ambiguous and unavailable-root states remain visible and distinguishable from unknown.
- Search filters Disc ID, track index, title, root, path, format, and status without mutating scan state.
- Selecting a row may feed its Disc/Track IDs into the existing editor, but Folder Tree commands operate on folder-location selections rather than editor permissions.

Commands:

- `Refresh selected`
- `Refresh current tab`
- `Convert selected to #dddd format...`
- `Convert selected to leading dddd format...`
- `Open folder` (read-only convenience, optional after core acceptance)

Command availability must be truthful. Conversion is disabled for unknown, unavailable, ambiguous, excluded, already-target-format, or non-folder rows.

## Editor File-Location Behavior

Add one compact, full-width `File locations` section to the existing detached editor immediately above the notes. It contains two read-only scalar fields:

- `Disc filepath`: the resolved absolute folder path for the disc location containing the currently displayed track.
- `Track subpath`: the displayed track's file path relative to that disc folder, including a `disk N` directory when present.

The section is informational and must not participate in save, validation, dirty-state, or unsaved-change prompts.

Place one small icon-only refresh button beside the two filepath fields, with the tooltip and accessible name `Refresh filepaths`. This is a scan/reconcile command, not an editor for either text value.

Presentation rules:

- Show exactly one resolved disc filepath and one track subpath in the editor; the Folder Tree is the inventory surface for alternate curated, secondary, staging, or split-disc occurrences.
- Resolve the pair together so the track subpath is known to belong beneath the displayed disc filepath; never combine independently selected folder and file observations.
- When the editor is opened from a Folder Tree occurrence, preserve that concrete location context.
- When it is opened from an ordinary catalog view, read the preferred location pair and its last-known status from the shared startup snapshot. Preserve an existing verified manual preference; otherwise select by root precedence `MUSIC`, `MUSIC - LESS GOOD`, then `CD-RIP`. Equal-precedence ambiguity requires an explicit user choice. Never hide alternate rows from Folder Tree.
- Editor open must never access the audio filesystem: no root enumeration, path probing, `Directory.Exists`, file metadata read, or automatic scan/verification.
- Editor open must not issue a SQL location query; the filepath pair is resolved from the already-loaded in-memory snapshot.
- Opening, selecting, saving, or reopening an editor must not change location verification timestamps or persisted path status.
- If no preferred SQL pair exists, show the literal value `unknown` in both fields rather than a blank or guessed path.
- If a last-known pair is stale or its root is unavailable, retain the values but show a clear adjacent status such as `stale`, `missing`, or `unavailable root`.
- If the displayed track has more than one verified occurrence, show a persistent conflict warning in the Track Editor while continuing to display the preferred coherent path pair.
- New unsaved discs/tracks show `unknown` because they do not yet have persistent catalog identity or filesystem association.
- Multi-track selection editing uses the editor's existing common-value convention: show the common resolved value only when it is identical for the selection; otherwise show `multiple` rather than listing paths.
- Use read-only selectable text with horizontal scrolling or a full-path tooltip so long paths can be inspected and copied. Do not make the values look editable or disabled.
- Path lookup is an in-memory snapshot read and must use the editor's existing generation/version protection so rapid selection changes cannot apply the pair from a previously displayed track.
- An open editor refreshes its pair after a successful Folder Tree scan or transformation affecting the displayed identity/location.
- The refresh icon is the only editor action that initiates filesystem verification. The editor may otherwise continue showing a temporarily stale last-known pair until the user explicitly refreshes it or Folder Tree updates it.
- `Refresh filepaths` invokes the same Application scan/reconciliation use case as Folder Tree for the currently displayed saved track; do not duplicate parsing or matching rules in the editor ViewModel.
- If exactly one verified candidate pair is found, store it in SQL as the preferred location and refresh both fields together.
- If several verified candidate pairs are found, persist every occurrence, mark the track as `conflict`, and select the displayed pair using an existing verified manual preference or the confirmed root precedence. If several candidates have equal precedence, show a small chooser containing each disc filepath plus track subpath so the user selects the preferred pair.
- If no candidate is found, keep any last-known pair as stale/missing, report `not found`, and do not fabricate or clear evidence without an explicit persistence rule.
- Disable the button for a new unsaved disc/track, a multi-track selection edit, or while an unsaved Disc ID change would make the scan identity ambiguous. The tooltip/status should explain that the record must be saved first where appropriate.
- Running the command must not save, discard, or incorporate unsaved catalog field edits. Its only write is the independently committed SQL location reconciliation.
- Use the normal busy/cancellation and error-reporting path so the editor remains truthful during a slow scan or unavailable root.

Application/Presentation seam:

- Add a focused Application snapshot/query contract returning one editor location-pair DTO for a Disc/Track and optional Folder Tree location context.
- Infrastructure loads the normalized SQL location tables into the shared snapshot during startup; the editor-facing lookup returns the absolute disc folder, relative track subpath, persisted status, and stable location identity from memory as one coherent result.
- `DiscEditorWorkspaceViewModel` owns loading and displaying the read-only pair; `DiscEditorModel` and `TrackEditorModel` remain editable catalog models and do not gain path properties.
- `DiscEditorWorkspaceViewModel` exposes `RefreshFilepathsCommand` and candidate-choice presentation state, while the Application use case owns scanning, matching, and SQL reconciliation policy.
- `EditorWindow.xaml.cs` remains limited to WPF display/focus mechanics. No SQL or filesystem query belongs in code-behind.
- Preserve the canonical disc path and location identity in the read model so a later explicit `Open in Explorer` command can target the disc folder without changing the persistence contract. Do not expose that command yet.

## Transformation Contract

Transform only the selected unique catalog-bearing directories. Selecting several tracks in one directory produces one proposed folder rename and a preview that shows every affected selected/unselected track beneath it.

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
- affected disc/track identities;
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
- Pure format parser/formatter supporting new, leading, and read-only parenthetical compatibility forms.
- Representative test fixtures from `F:\tree.txt` and safe synthetic files, including Unicode, quoted numbers, suffixes, nested folders, staging overlap, unknown IDs, ambiguity, long paths, and multi-ID containers.
- Explicit SQL schema, relationship, migration, and backup-version behavior.
- Quarantine or retire the superseded script's Apply path so it cannot apply ` -dddd[a]`; preserve reusable tests/logic as reference.

Verification gate:

- Unit tests prove exact round trips and rejection behavior.
- Architecture test/review confirms Domain remains unchanged and Application has no Infrastructure/Presentation/WPF dependency.
- No live audio path is changed.

Implementation result:

- Added persistence-independent Application contracts under `Application/Filesystem/` for roots, identities, observations, statuses, scan requests/results, and transformation plans.
- Added an anchored parser for leading, trailing-hash, and explicitly enabled legacy-parenthetical folder identities plus a formatter that writes only the approved leading or trailing-hash forms.
- Added 28 focused fixtures/tests covering real `F:\tree.txt` names, Unicode, quoted numbers, suffixes, structural folders, legacy compatibility, zero/invalid tokens, multiple-token ambiguity, staging/curated overlap, and long descriptive names.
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

**Status:** Completed 2026-07-13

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

**Status:** Implementation and automated verification complete — awaiting manual acceptance

Deliverables:

- Stable `folder tree` navigation target inside `Music: Neoclassical`, recommended immediately after `index`; no other genre receives it in this stage.
- Root tab state for `CD-RIP`, `MUSIC`, `LESS GOOD`, and confirmed `Unknown`.
- One reusable Folder Tree pane/grid type with independent per-tab filtering, grouping, selection, search, scroll state, and column-width persistence.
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

Automated verification completed:

- `dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false` — passed with 0 warnings and 0 errors.
- Focused Folder Tree, WPF-mechanics, editor, and audio-location repository tests — passed, 48 tests.
- Headless suite excluding both FlaUI collections, `Phase2WpfUiAutomationTests` and `Phase3PerformanceSmokeTests` — passed, 299 tests.
- Both FlaUI collections, including new Neoclassical Folder Tree path-display and explicit detach/reattach scenarios — passed, 33 tests.
- Focused automation initially exposed a real WPF `TabControl` crash when the selected pane was removed before selection changed. Detach now transitions selection first, supports the valid all-tabs-detached state, and the lifecycle plus complete desktop suite pass after the correction.
- `git diff --check` reported no whitespace errors; no `dotnet`, `MusicLibrary`, or `VBCSCompiler` process remained after verification.
- The repository's previously documented “non-UI” filter excludes only `Phase2WpfUiAutomationTests` but still includes the FlaUI-based `Phase3PerformanceSmokeTests`; both collections must be excluded from future headless runs.

**User action:** Manually accept selected scanning, double-click detach/drag reattach (including available monitor/DPI arrangements), editor filepath refresh, and clean shutdown. Stage 4 must not begin before that acceptance.

### 4. Implement Transformation Planning And Preview

**Status:** Pending

Deliverables:

- Selected-row aggregation into unique directories.
- Pure forward/reverse plan generation.
- Collision, reparse-point, path-boundary, length, ambiguity, and changed-inventory rejection.
- Preview dialog showing accepted/rejected entries and every affected track.
- No mutation code reachable until the preview model and tests are accepted.

Verification gate:

- Synthetic fixtures cover forward, reverse, compatibility-forward, suffix preservation, no-op, collision, nested selections, repeated locations, multi-ID rejection, and very long descendant paths.
- Code review confirms transformation planning is separate from execution.

### 5. Implement Journaled Selected Transformations

**Status:** Pending

Deliverables:

- Infrastructure directory rename executor with explicit approved entry IDs.
- Unique per-run operation and entry journal in SQL.
- Preflight revalidation, verified post-state, SQL-location reconciliation, crash recovery, and partial-failure reporting.
- Explicit reverse operation generated from verified journal state.

Verification gate:

- Disposable-filesystem tests cover success, interruption, stale preview, open-handle failure, collision introduced after preview, partial batch, retry, and reverse.
- No test writes to `F:`.

### 6. Run A Small Live Pilot

**Status:** Pending — explicit user approval required

Pilot order:

1. scan a small set already in new `#dddd` format;
2. scan a small legacy set without renaming;
3. forward-convert one simple legacy folder;
4. verify every descendant and play representative FLAC files externally;
5. reverse it through the app and verify again;
6. forward-convert it once more only after the round trip is accepted;
7. preview FreeFileSync manually before allowing propagation.

Stop on any ambiguity, unexpected sync plan, path failure, content mismatch, or index inconsistency.

### 7. Complete Documentation And Broader Acceptance

**Status:** Pending

Deliverables:

- Record the durable naming, root, exclusion, one-to-many, unknown, and SQL-location decisions in `.agents/context/decisions.md` and architecture docs.
- Update `docs/business-rules.md`, `docs/ui-behaviour.md`, `docs/quality-requirements.md`, `docs/PROJECT_GUIDE.md`, README/user guidance, progress, and handoff.
- Explain that old and new formats may coexist indefinitely and that all transformations are selected, previewed, and journaled.
- Explain FreeFileSync remains an external manually previewed step.
- Archive this plan only after automated verification and explicit user acceptance.

## Verification Strategy

After meaningful code changes:

```powershell
dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false
dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests" /nodeReuse:false -p:UseSharedCompilation=false
```

Before any unfiltered or `Phase2WpfUiAutomationTests` run, warn the project owner and wait until the computer is free.

Testing layers:

- pure parser/formatter and reconciliation unit tests;
- EF Core migration, constraint, disassociation/stale-retention, backup-format, replacement, and recovery integration tests;
- disposable-directory Infrastructure integration tests;
- Presentation view-model tests for navigation, state, command availability, progress, selection, and truthful statuses;
- editor view-model tests for snapshot-backed location-pair loading, context/preference rules, generation protection, refresh, common-value display, and dirty-state isolation;
- editor refresh-command tests and focused WPF automation for icon accessibility, candidate choice, progress, and focus preservation;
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
2. Confirm missing catalog entries appear only in `Unknown` and an unavailable root is labeled rather than shown as an unexplained empty result.
3. Set independent search, sort, selection, and scroll positions in two tabs.
4. Double-click one tab, confirm it becomes a peer window, and compare it beside a still-docked tab.
5. Detach a second tab; confirm both windows remain independent and both reflect committed snapshot updates.
6. Drag a detached window onto the highlighted main tab strip and release; confirm it reattaches once in canonical order with state preserved.
7. Repeat reattachment through the explicit keyboard-accessible command, then close another detached pane and confirm close-to-reattach behavior.
8. Exercise detach/reattach on every available monitor and DPI arrangement, including negative virtual-screen coordinates where present.
9. Open an existing track editor and confirm filepath display is immediate, read-only, snapshot-backed, and causes no scan; then use the refresh icon and verify its explicit scan/result behavior.
10. After read-only acceptance, execute the approved single-folder forward/reverse pilot, verify SQL and snapshot state, play representative audio, and inspect the FreeFileSync preview before propagation.
11. In disposable source/target test databases, export a current native backup containing filepath observations, change one track's catalog fields and filepath set in the source, and incrementally import it into the target. Confirm the selected track's catalog and filepath state update together, an omitted former active observation becomes `stale`, and a skipped control track remains wholly unchanged.
12. Incrementally import a version 5-or-older backup into a disposable database containing known filepath observations. Confirm an added/updated track receives an empty active filepath state and its former observations become `stale`, a skipped track remains unchanged, and an explicit later refresh can repopulate the path.
13. Before and after both import tests, fingerprint the representative audio folders/files and confirm that backup import caused no filesystem enumeration side effects or on-disk content/name/timestamp changes.

### Expected safety behavior

- Detach, window movement, reattach, tab selection, and editor open cause no filesystem or SQL-location I/O.
- Invalid drops leave the pane detached and unchanged; no tab is duplicated or lost.
- Closing MusicLibrary closes all detached pane windows without orphan processes or reattach flashes.
- Ambiguous scans require a choice, unavailable roots remain truthful, and transformations remain previewed and journaled.
- Incremental import never commits catalog-field changes without the same selected track's filepath-state changes; a failed combined update rolls back both.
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
3. Confirmed: storage roots and disc/track paths are persisted in normalized SQL location tables.
4. Reverse transformation always targets the ordinary leading form `dddd[a] <title>`; the historical parenthetical musical form is read-only compatibility.
5. Filename track-index matching is the only automatic track rule in the first release; title similarity and FLAC tag fallback do not guess.
6. Confirmed: double-click detaches any root tab into a peer window; dragging that window back to the tab strip reattaches it for EmEditor-style side-by-side comparison.
7. Recommended implementation boundary: focused in-repository WPF host/coordinator, not a general-purpose docking dependency; detached layout is not persisted in the first release.

Additional decisions:

8. Confirmed: initial population is an explicit user action through `Refresh selected` or `Refresh current tab`. Never enumerate a root merely because Folder Tree, a tab, or an editor was opened. A cross-root `Refresh all` command is deferred until the per-tab workflow is accepted.
9. Confirmed: several verified files for one catalog track are always shown as a `conflict` in Folder Tree and with a conflict warning in the Track Editor. Preserve an existing verified preference; otherwise prefer `MUSIC`, then `MUSIC - LESS GOOD`, then `CD-RIP`; equal-precedence ambiguity requires an explicit choice.
10. Confirmed: when a Disc ID, track association, or catalog record changes, retain the prior filesystem observation as `stale` rather than silently delete it. Physical-root tabs show the stale evidence while `Unknown` remains the catalog-side list of discs/tracks lacking a resolved location.
11. Confirmed with modification: full backup/replacement includes roots and location observations keyed by catalog identity and restores them as last-known/unverified. Incremental import updates a selected added/updated track's complete filepath state together with all its other fields in one transaction; skipped tracks remain wholly untouched.
12. Confirmed: version 5 and older backups remain valid for replacement and incremental import. Because those formats do not support filepath information, an imported added/updated track supplies an explicit empty filepath set; previously active observations become `stale`, while skipped tracks remain untouched. The user may repopulate current locations through an explicit refresh after import.
13. Confirmed safety invariant: importing any backup affects SQL and the committed in-memory snapshot only. It never accesses or changes actual audio folders/files on disk.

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
