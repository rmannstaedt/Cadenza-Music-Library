# Music Filesystem And Accessibility Follow-Up

**Status:** Completed — implementation, automated verification, and owner live acceptance completed
**Created:** 2026-07-15  
**Last updated:** 2026-07-22
**Owner/context:** MusicLibrary 2.0.0 follow-up to the accepted Neoclassical Folder Tree pilot

## Goal

Complete the five outstanding product items in the approved order:

1. make Folder Tree available for every catalog genre;
2. add an application-wide additive text-size setting;
3. open retained folders and physical files in Windows Explorer;
4. invoke the Windows default music player for one explicitly selected physical FLAC;
5. write managed disc and catalog-track notes into selected disc folders.

The completed Neoclassical implementation remains the behavioral and safety baseline. The follow-up must preserve the central identity rule: physical FLAC files belong to a recognized disc-folder occurrence through `DiscIndex`; they are never inferred to represent a MusicLibrary catalog `Track` or composition.

## Related Context, Documentation, And Skills

- `AGENTS.md`
- `.agents/context/architecture.md`
- `.agents/context/decisions.md`
- `.agents/context/progress.md`
- `.agents/context/HANDOFF.md`
- `.agents/standards/architecture-principles.md`
- `.agents/standards/coding-standards.md`
- `.agents/standards/ui-mechanics.md`
- `docs/PROJECT_GUIDE.md`
- `docs/business-rules.md`
- `docs/ui-behaviour.md`
- `docs/quality-requirements.md`
- `.agents/implementation-plans/completed/2026-07-12-folder-tree-filesystem-integration.md`
- `.agents/skills/plan-runner/SKILL.md`
- `.agents/skills/architecture-review/SKILL.md`
- `.agents/skills/code-review/SKILL.md`
- `.agents/skills/ui-review/SKILL.md`
- `.agents/skills/documentation-refresh/SKILL.md`

## Confirmed Product Decisions

- Implement the five items in the order shown above.
- Folder Tree remains a child named `folder tree` inside each genre's existing navigation list; existing category/view keys must not be renamed.
- The existing `CD-RIP`, `MUSIC`, `LESS GOOD`, and `Unknown` pane model, explicit refresh behavior, SQL snapshot semantics, grouping, search, conversion preview, and detach/reattach behavior remain the baseline.
- A physical file is associated only with a disc-folder occurrence. No new feature may infer a catalog-track/file association from filename number, title, composer, order, tags, or similarity.
- Opening an editor, selecting a row, switching a view, or starting the application must not verify filesystem paths.
- Explorer, music-player handoff, and note writing are explicit user actions. They may inspect the selected target at invocation time.
- Font scaling is additive: an offset such as `+1` increases each scalable semantic text size by one WPF device-independent unit while preserving the existing differences between small, ordinary, heading, and title text.
- Icon and symbol glyph sizes are not affected by the text-size setting.
- If button text participates in scaling, the button's layout must also grow so the text is not clipped. Button text must never scale inside a fixed-size button.
- Backup replacement/import remains SQL-only and never opens, plays, creates, or modifies files on disk.
- No automated test may inspect or mutate the live `F:` roots. Filesystem behavior uses disposable temporary roots and fake process launchers.

## Non-Goals

- Do not change `Disc.Id`, `Disc.DiscIndex`, `Track.DiscId`, or `Track.TrackIndex` semantics.
- Do not add `TrackId` to `AudioFileLocations` or otherwise recreate the rejected catalog-track/file association.
- Do not rename existing navigation category/view keys.
- Do not redesign the established Folder Tree pane, folder transformation planner, journal, or recovery protocol except where generalization exposes a real defect.
- Do not launch Explorer or a music player automatically from selection changes, refresh, startup, or editor open.
- Do not embed a player or take ownership of external playback state.
- Do not invoke FreeFileSync.
- Do not write note files during catalog save, backup import, scan, or folder rename.
- Do not treat generated note files as audio files or include them in FLAC inventory fingerprints.
- Do not touch live audio paths during implementation or automated verification without a separate explicit owner instruction.

## Baseline State And Evidence At Plan Creation

- `LibraryViewCatalog` adds `folder tree` only to `Music: Neoclassical`, and `IsFolderTreeView` recognizes only that category.
- `FolderTreeWorkspaceViewModel` hard-codes `CatalogGenre = "Neoclassical"` and hard-codes the three Neoclassical root keys in pane ordering.
- `AudioFileLocationModelConfiguration` seeds only the three `NEOCLASSICAL` roots.
- The fixed catalog list contains eighteen genres, so seventeen genre view lists still lack Folder Tree.
- The shared SQL snapshot and the reusable Folder Tree pane already provide most of the infrastructure needed for generalization.
- `StoredUiState` persists selected view, window bounds, Folder Tree tab state, and column widths, but contains no text-size offset.
- WPF XAML currently uses repeated literal text sizes such as 11, 12, 13, 18, and 24. Icon/symbol glyphs also have literal sizes and therefore need explicit exclusion from scalable typography resources.
- Retained disc-folder and physical-file paths are visible, but there is no Explorer command and no operating-system path-launch abstraction.
- `WpfApplicationSettingsActions` contains a narrow URL-launch helper for update checks; there is no general external-player configuration or process-launch contract.
- Disc and catalog-track notes are already stored in SQL and native backup data as Markdown text. No service renders or writes a managed note file beside audio.
- The completed plan explicitly deferred all five items to later work.

## Desired State

- Every fixed catalog genre offers an immediately recognizable `folder tree` view after `index`.
- Each genre workspace shows only that genre's configured roots and catalog discs while sharing the same immutable/session-safe SQL snapshot.
- Folder Tree remains responsive at full-library scale; widening the feature must not eagerly construct eighteen large WPF projections on the UI thread.
- Settings exposes a persistent numeric text-size offset with an obvious default/reset state. All application windows use the same semantic typography resources, with glyphs excluded and controls free from clipping.
- A user can explicitly reveal a retained folder or physical FLAC in Explorer from Folder Tree and reveal a selected retained folder from the editor.
- A user can explicitly hand one selected physical FLAC to the Windows default `.flac` application without configuring an executable in Music Library.
- A user can preview and explicitly write a deterministic, human-readable managed notes document into one or more selected disc-folder occurrences without claiming that catalog tracks correspond to individual FLAC files.

## Architecture And Ownership

### Domain

No change is expected. The five features are catalog-adjacent configuration, presentation, and external-I/O use cases rather than new intrinsic properties of `Disc` or `Track`.

### Application

Application owns:

- typed genre/storage-scope definitions independent of WPF and EF;
- scope filtering and external-action eligibility rules;
- process-launch intents expressed through narrow interfaces;
- note-document projection, preview models, validation, and write planning;
- the rule that catalog track notes are document sections only and never physical-file associations.

Application must not depend on WPF, EF Core, concrete Windows APIs, `Process`, or `System.Windows`.

### Infrastructure

Infrastructure owns:

- EF configuration/migrations and SQL reconciliation for additional roots;
- Windows Explorer and external-process adapters behind Application interfaces;
- invocation-time filesystem probes required by explicit commands;
- atomic managed-note file writing, existing-file inspection, and revalidation.

Infrastructure must never place UI grouping or command-availability policy in repositories.

### Presentation

Presentation owns:

- selected genre Folder Tree workspace coordination and caching;
- commands, status, preview state, and truthful enablement;
- persistent text-size offset state and settings commands;
- selected location/file intent for Explorer, default-player handoff, and note previews.

### WPF Executable

The executable owns:

- dynamic WPF typography resources and applying the persisted offset;
- WPF menus, buttons, dialogs, file pickers, and peer-window mechanics;
- view-only routing gestures and focus restoration.

Code-behind may route gestures and update WPF resources, but it must not decide path eligibility, construct note documents, call repositories, or launch processes directly when an injected use-case boundary applies.

## Cross-Cutting Safety And Behavior Requirements

- All new filesystem/process commands are disabled unless the selection resolves to exactly one truthful action target, except the note writer which deliberately supports a reviewed multi-folder set.
- `unknown`, `excluded`, ambiguous, unavailable-root, and missing targets are not actionable. `stale` or `unverified` targets require explicit invocation-time validation and a clear result; they are never silently treated as current.
- External commands use structured `ProcessStartInfo` arguments or equivalent safe APIs. Never build an executable command line through string concatenation that permits quoting/injection errors.
- Music Library stores no player executable; Windows owns the default `.flac` application.
- The text-size offset is per-user UI state and is not included in library backup.
- Note writes revalidate the target folder and existing output file immediately before mutation, use a same-directory staged file, and replace only after successful complete output.
- Any existing non-managed file at the chosen note filename blocks writing. An existing managed file may be replaced only after preview and unchanged-content revalidation.
- Commands report failures in the owning surface without crashing the UI thread or leaving a false success state.
- Cancellation must not produce half-published UI state. Note writing must be atomic per file and must report partial truth if a multi-folder batch stops.

## Primary Risks

- Genre folder names are not safely derivable from UI labels or enum identifiers (`Musical & Plays` is the known example). Guessing would scan the wrong directory or create misleading empty panes.
- Adding many seeded roots can interact with corrected backup version 6 replacement/import semantics. Older version-6 backups contain only the three Neoclassical roots and must not make the new required defaults disappear permanently.
- Eagerly projecting all genres can recreate the startup/tab latency that the Neoclassical performance work removed.
- A single mutable workspace reused across genres could leak selection, detached panes, column widths, or refresh results across persisted view keys.
- Literal font sizes are distributed across several windows. Partial conversion would make scaling inconsistent, while accidental conversion of icon fonts would distort controls.
- Larger text can clip in fixed-height controls, dialogs, grouped rows, and buttons even when the font resource itself updates correctly.
- Explorer direct launch and Windows shell-open accept paths differently; Unicode and punctuation must be verified with spaces, `&`, apostrophes, and non-ASCII names.
- Generated notes could overwrite human-authored content or imply a false track/file mapping unless the managed-file contract is explicit.

## Decision Gates

### DG-1 — Exact Genre-To-Folder Mapping

Before Stage 1 migration/code changes, present the complete eighteen-row mapping of:

- stable navigation category key;
- `TrackGenre`/genre-filter key;
- user-facing genre name;
- exact physical category component beneath `F:\CD-RIP`, `F:\MUSIC`, and `F:\MUSIC - LESS GOOD`;
- any root/category combinations intentionally unsupported.

**Recommendation:** keep one explicit typed mapping table and obtain owner approval. Do not uppercase display names or infer punctuation. Missing category directories beneath reachable storage parents remain successful empty scans and are never created.

### DG-2 — Root Persistence And Older Version-6 Backups

Choose how canonical genre roots survive replacement import from a version-6 backup that predates generalization.

**Recommendation:** retain normalized per-genre root rows and stable existing Neoclassical keys/IDs; add a startup/migration reconciliation step that idempotently restores missing canonical root definitions after replacement import without touching location observations or disk. Keep backup format 6 if its JSON shape is unchanged, and add explicit old-v6 compatibility tests. Bump the format only if the persisted contract actually changes.

### DG-3 — Workspace Lifetime Across Genres

Choose whether detached panes and per-pane state survive switching between genre Folder Trees.

**Recommendation:** use a lazy workspace registry keyed by stable genre/category key. All workspaces share one snapshot, only visited/current genres build projections, and a detached pane retains its original genre scope. Persist pane state beneath genre-qualified keys so Neoclassical settings remain compatible and never bleed into another genre.

### DG-4 — Text-Size Range And Button Participation

Confirm the supported offset range and button behavior.

**Recommendation:** default `0`, expose `-2` through `+4` in one-unit steps plus `Reset to default`, apply changes live, scale ordinary button text, and allow button padding/minimum size to grow with it. Keep icon/symbol glyph resources fixed. Clamp corrupt persisted values to the supported range.

### DG-5 — Explorer Command Surfaces

Confirm where the action appears and what a physical-file row does.

**Recommendation:** provide a toolbar/context command for one selected Folder Tree row and a small per-location button in the editor. A physical-file row selects the FLAC in Explorer; a disc-only row and editor location open the folder. Unknown rows are disabled. The explicit command may check current existence and show a clear stale/missing result.

### DG-6 — Resonic Executable And Disc Invocation (Superseded)

This original player-specific gate was replaced by the approved Windows-default-player acceptance correction in Stages 7–9.

**Recommendation:** add `Select Resonic Player...` to Settings, persist the executable path per user, and use an injected launcher. Support physical-file playback first. Enable disc-folder invocation only after the installed beta is proven to accept a folder (or another documented safe disc target). Do not expose a catalog-track play command.

### DG-7 — Managed Notes Contract

Confirm output filename, format, included catalog fields, and replacement policy.

**Recommendation:** use `MusicLibrary Notes.md`, UTF-8, a visible managed-file marker and format version, followed by disc title/Disc ID, disc notes, and catalog track sections in `TrackIndex` order. Track sections are labeled catalog entries and are not paired with FLAC files. Preview every target and full output. Block a same-named file without the managed marker; revalidate an existing managed file's hash before atomic replacement. Write only to explicitly selected folder occurrences.

## Stages

### 0. Characterize Baseline And Close Blocking Decisions

**Status:** Completed 2026-07-16

Deliverables:

- Record current startup, Folder Tree first-open, repeated-tab, and memory baselines at representative scale.
- Produce the DG-1 mapping from current catalog genres and owner-approved filesystem structure without mutating disk.
- Inspect corrected backup version-6 root replacement behavior and select the DG-2 compatibility design.
- Inventory scalable text versus fixed glyph resources and fixed-height layout constraints.
- Characterize Explorer and the installed Resonic beta with safe disposable paths/read-only sample invocation only after owner authorization.
- Confirm the remaining decision gates before their dependent stages begin.

Verification gate:

- No production behavior or live audio path changes.
- Mapping and configuration decisions are recorded in this plan's completion log and, when durable, `.agents/context/decisions.md`.
- Baseline evidence is sufficient to set non-regression thresholds for Stages 1 and 2.

Implementation result:

- The owner explicitly delegated all open decisions for this unattended run and asked the runner to use sound judgment rather than pause.
- Adopted the exact fixed genre-folder components: `BAROQUE`, `CHRISTMAS`, `CLASSICAL`, `CLASSICAL COMPILATIONS`, `ETHNIC`, `FOLK`, `GREGORIAN`, `HEAVY METAL`, `JAZZ & NEO`, `MODERN`, `MODERN COMPILATIONS`, `MUSICAL & PLAYS`, `NEOCLASSICAL`, `NEW AGE`, `RUSSIAN`, `SINGER-SONGWRITER`, `SOUNDS & OTHER`, and `TECHNO`.
- Every genre is configured beneath all three storage parents. The supplied static `F:\tree.txt` confirms many category directories are intentionally absent under `CD-RIP` and `MUSIC - LESS GOOD`; the existing successful-empty rule is therefore mandatory and no directory is created.
- Retained normalized per-genre root rows, stable Neoclassical keys/IDs, and corrected backup version 6. The existing importer upserts supplied roots without deleting canonical rows, so an older corrected version-6 backup cannot remove new default roots.
- Chose lazy per-genre projection/workspace state over eager WPF publication. Workspaces may be constructed cheaply but only prepare on selection/background need and share one snapshot.
- Chose live text scaling with range `-2` through `+4`, default/reset `0`; ordinary button text and accommodating layout scale, icon/symbol glyphs do not.
- Chose one-row Explorer actions: select physical FLAC, otherwise open the selected disc folder; editor locations open their folder.
- Chose explicit per-user Resonic executable selection, physical-file playback first, and disc-folder invocation only when the player accepts a directory argument. No catalog-track playback claim is permitted.
- Chose `MusicLibrary Notes.md`, UTF-8, versioned managed marker, complete preview, explicit selected occurrences, staged atomic replacement, and collision/change revalidation.

Verification completed:

- Current 2.0.0 baseline remained green before implementation: build 0 warnings/errors; complete non-UI suite 338/338; packaging tests 2/2.
- Baseline architecture/source inspection confirmed the plan's Neoclassical hard-coding, current UI-state shape, process-launch boundary, backup-root upsert semantics, and distributed literal font sizes.
- No live audio directory was scanned or mutated; only the owner-supplied static tree listing was read for category names.

**No blocking user action.** Continue automatically to Stage 1.

### 1. Generalize Folder Tree To Every Genre

**Status:** Completed 2026-07-16

Deliverables:

- Replace Neoclassical-only checks with a typed genre Folder Tree scope recognized for all eighteen fixed genre categories.
- Add `folder tree` immediately after `index` in every existing genre navigation list, including both classical-shaped and modern-shaped categories, without renaming any current category/view key.
- Generalize `FolderTreeWorkspaceViewModel` so catalog filtering, scope text, root ordering, refresh requests, Unknown projection, conversion commands, and status messages use the selected genre scope.
- Implement the approved lazy workspace/state model from DG-3 and preserve existing Neoclassical selected-tab/column-width data through compatible key normalization.
- Add the approved canonical root definitions while retaining current Neoclassical keys and IDs.
- Implement the DG-2 root reconciliation/import compatibility rule for older corrected version-6 backups.
- Ensure `F:\CD-RIP\-incoming-` remains excluded even when every genre is configured.
- Keep absent category directories under reachable parent storage paths as successful empty read-only scopes.
- Refactor only where needed so root ordering follows typed role/priority rather than Neoclassical key strings.
- Index snapshot data by genre/root/disc once so each workspace filters in memory without repeated SQL reads or UI-thread full-catalog scans.

Verification gate:

- Navigation tests cover all eighteen categories, stable keys, ordering after `index`, persisted-view restore, and normalization aliases.
- Presentation tests cover two classical and two modern genres, Unknown isolation per genre, absent category directories, root-specific issues, search/sort/grouping, selected refresh, conversion eligibility, and state isolation.
- Migration/integration tests prove canonical roots, stable Neoclassical data, old version-6 replacement compatibility, no lost observations, and no filesystem calls during import.
- Performance tests prove ordinary startup remains responsive, the selected/persisted Folder Tree loads within the accepted baseline, repeated view switching is cached, and unvisited genres are not eagerly projected into WPF collections.
- Focused FlaUI covers one non-Neoclassical classical category and one modern category in addition to the existing Neoclassical workflows.
- No automated test accesses live `F:` paths.

Review gate:

- Run `architecture-review` for mapping ownership, workspace lifetime, persistence compatibility, and dependency direction.
- Run `code-review` for migration/import behavior, async projection generation, cancellation, and persisted-state compatibility.
- Run `ui-review` for navigation consistency, truthful empty/unavailable states, detach/reattach, and first-use latency.

Implementation result:

- Added `AudioGenreStorageCatalog`, the explicit typed mapping for all eighteen stable category/genre keys, exact physical folder components, and three root definitions per genre.
- Added migration `AddAllGenreAudioStorageRoots`, which preserves existing Neoclassical IDs 1-3 and inserts 51 additional canonical roots. The corrected version-6 importer already upserts supplied roots without deleting canonical rows.
- Added `folder tree` immediately after `index` in every classical-shaped and modern-shaped genre navigation list without renaming existing keys.
- Generalized `FolderTreeWorkspaceViewModel` to an injected genre scope. Root panes, catalog filtering, Unknown, refresh candidates, scope text, grouping, and conversion planning are isolated to that scope.
- Main-window composition now creates cheap per-genre workspaces sharing the single session snapshot and prepares only the current/background-relevant workspace. Detached panes retain their originating workspace when another genre is selected.
- Added genre-qualified selected-tab and column-width persistence with transparent fallback/write-through for legacy Neoclassical settings.
- UI-test state now exposes all canonical roots and a Modern catalog fixture.

Tests added/updated:

- Explicit 18-scope/54-root uniqueness and special-name mapping coverage.
- Modern workspace root/catalog/Unknown isolation coverage.
- All-genre navigation coverage and migration expectations.
- FlaUI coverage for the Modern Folder Tree root tabs and genre-specific Unknown projection.

Verification completed:

- Focused Folder Tree/navigation/migration suite: 39/39 passed.
- Complete non-UI suite: 340/340 passed.
- Phase 2 FlaUI: 30/30 passed.
- Solution build: 0 warnings/errors.
- No automated test accessed a live audio root; the UI test uses injected snapshot data.

Deviation:

- Workspaces are constructed eagerly as small state coordinators but projections/panes remain lazy. This is simpler than a separate registry service while preserving the planned no-eager-WPF-publication and shared-snapshot behavior.

**No blocking user action.** The owner delegated manual approval until the completed-plan review. Continue automatically to Stage 2.

### 2. Add Application-Wide Additive Text Scaling

**Status:** Completed 2026-07-16

Deliverables:

- Add a persisted, clamped integer text-size offset to per-user UI settings with backward-compatible default `0`.
- Introduce semantic WPF typography resources for small text, body text, emphasized/group text, headings, and titles, retaining the current relative differences.
- Apply the offset through dynamic resources so open main, editor, Quick Reference, database setup, Folder Tree, detached panes, and transformation preview windows update consistently.
- Keep icon/symbol glyph sizes on separate fixed resources and explicitly exclude Segoe MDL2 Assets, Segoe UI Symbol, and other icon-only elements.
- Add a Settings `Text size` control that displays the current offset and implements the DG-4 range/reset behavior.
- Make buttons, rows, labels, editors, group headers, tab headers, toolbars, dialogs, and scrollable content accommodate larger scalable text without truncation or overlap.
- Preserve user-resized column widths where still usable; do not silently overwrite them merely because text size changed.
- Decide and document whether a text-size change triggers row-height/layout refresh only or also a controlled column rebuild.

Verification gate:

- Settings tests cover missing/legacy JSON, corrupt/out-of-range values, save/reload, reset, and no effect on library backup.
- Resource/mechanics tests prove semantic sizes receive the same additive offset and fixed glyph sizes remain unchanged.
- View-model/WPF tests prove live changes affect every open window and newly opened windows inherit the setting.
- Visual/manual tests cover `-2`, `0`, `+1`, and maximum size at 100%, 125%, and 150% Windows scaling, including buttons, Folder Tree group rows, editor notes, Quick Reference, setup, and preview dialogs.
- Startup and view performance remain within accepted regression thresholds.

Review gate:

- Run `ui-review` for readability, clipping, keyboard access, screen-reader names, and layout stability.
- Run `code-review` for settings compatibility and resource application.

Implementation result:

- Added a persisted `TextSizeOffset` to the existing per-user `ui-state.json` contract. Legacy/missing values default to `0`; values are clamped to the approved `-2` through `+4` range.
- Added Settings > `Text size (current)` with Decrease, Reset, and Increase commands. Changes apply immediately and reset explicitly to the existing default hierarchy.
- Replaced scalable literals with dynamic semantic resources for small, body, emphasis, large, heading, and title text across the main window, editor, Folder Tree, detached panes, Quick Reference, database setup, performer selection, and transformation preview.
- Kept Segoe MDL2/Segoe UI Symbol glyph sizes fixed, including Settings, navigation separator, go-to-disc, and filepath refresh icons.
- Removed or relaxed fixed text-control heights so buttons and toolbars grow with their contents. The main catalog grid retains a deterministic but dynamically offset row-height resource so keyboard page navigation remains stable at default size and rows grow with text.
- Text-size changes request ordinary WPF dynamic-resource layout only; they do not rebuild columns or overwrite persisted column widths.

Tests added/updated:

- Offset clamping, command boundaries, reset, persistence, and preservation of neighboring UI state.
- JSON round-trip coverage for the new field.
- XAML mechanics coverage for all semantic resources, Settings commands, root-window inheritance, and fixed glyph sizes.
- FlaUI coverage for live increase and reset through the real Settings menu.

Verification completed:

- Focused settings/resource/mechanics suite: 40/40 passed.
- Complete non-UI suite: 343/343 passed.
- Phase 2 FlaUI: 31/31 passed.
- Solution build: 0 warnings/errors.

Deviation:

- The catalog row height is a separate dynamic layout resource (`20 + offset`) rather than fully automatic. This preserves the established Page Up/Page Down selection contract while still accommodating larger text.

**No blocking user action.** The owner delegated representative-layout approval until the completed-plan review. Continue automatically to Stage 3.

### 3. Open Retained Locations In Explorer

**Status:** Completed 2026-07-16

Deliverables:

- Define a narrow Application path-reveal contract and typed result/error model.
- Implement a Windows adapter that safely opens a folder or selects a physical file in Explorer with correct quoting and Unicode handling.
- Add truthful eligibility rules for known/unverified/stale/missing/unavailable/unknown selections.
- Add the approved Folder Tree command for exactly one selected physical row or disc-only folder row.
- Add an editor action beside each retained disc-folder occurrence; several occurrences remain separate explicit choices.
- Perform existence validation only after the explicit command, never on editor/view open.
- Report missing/stale/access/process failures in the originating surface while retaining the last-known SQL path.
- Preserve focus and selection after Explorer is launched or an error is dismissed.

Verification gate:

- Unit tests cover target resolution, exact-one-selection enablement, folder/file modes, status eligibility, and no probe before invocation.
- Adapter tests use disposable folders/files with spaces, apostrophes, ampersands, Unicode, and long paths; process launch is wrapped/faked where a real shell is inappropriate.
- Editor and Folder Tree tests prove no scan/probe on open and correct command state after snapshot refresh.
- Focused FlaUI proves accessible command names, keyboard invocation, error presentation, and focus preservation without depending on a real Explorer window.

Review gate:

- Run `architecture-review` for external-I/O ownership.
- Run `code-review` for argument safety, status truthfulness, and exception containment.
- Run `ui-review` for discoverability and multi-location clarity.

Implementation result:

- Added typed Application contracts and result models for revealing a folder or selecting a physical file, plus a reusable structured external-process launcher boundary.
- Added the Windows Explorer adapter. It validates the selected target only after explicit invocation, passes arguments through `ProcessStartInfo.ArgumentList`, selects physical FLAC files with `/select,`, and opens disc folders directly.
- Eligibility is centralized and truthful: `known`, `unverified`, and `stale` retained occurrences can be explicitly checked; unknown, missing, conflict, ambiguous, excluded, and unavailable-root rows are disabled.
- Folder Tree now offers an `Explorer` toolbar button and context command for exactly one selected retained row. A physical-file row selects that FLAC; a disc-only row opens its folder.
- The editor now renders each retained disc-folder occurrence as its own read-only row with its own `Explorer` button. It does not imply any catalog-track/file association.
- Failures and successes are reported in the originating Folder Tree/editor surface without clearing last-known SQL paths or changing selection.
- UI-test composition uses a fake path reveal service; no automated UI test opens Explorer or probes live audio roots.

Tests added/updated:

- Application eligibility coverage for every location status.
- Disposable-path adapter coverage for spaces, apostrophes, ampersands, Unicode, folder/file modes, structured arguments, and missing targets without launch.
- Exact-one Folder Tree command and per-editor-occurrence command coverage, including proof that selection alone does not invoke or probe.
- XAML mechanics coverage for accessible toolbar, context, and per-location commands.
- FlaUI coverage for Folder Tree physical-file reveal and editor folder reveal through the fake launcher.

Verification completed:

- Focused path-reveal/WPF mechanics suite: 51/51 passed.
- Complete non-UI suite: 356/356 passed.
- Phase 2 FlaUI: 32/32 passed.
- Solution build: 0 warnings/errors.
- A runtime-only read-only TextBox binding defect was found by FlaUI, diagnosed from the Windows .NET event entry, corrected to explicit one-way binding, and the complete suite was rerun green.

**Deferred manual acceptance:** reveal one real folder, FLAC, stale/missing path, and editor occurrence when the owner returns. This does not block the independently testable remaining stages.

### 4. Invoke Resonic Player — Superseded By The Acceptance Correction

**Status:** Historical implementation completed 2026-07-16; replaced by Stages 7–9

Deliverables:

- Add per-user Resonic executable configuration and a Settings picker/status surface.
- Define an Application playback-launch contract separate from Explorer so player-specific policy does not leak into Presentation.
- Implement safe Windows process launch with executable and target passed as structured arguments.
- Add explicit `Play in Resonic` for one selected physical FLAC in Folder Tree.
- Add disc-folder playback/opening only if DG-6 characterization proves a supported directory invocation; otherwise keep that action absent and document the verified limitation.
- If disc-folder invocation is supported, expose it per retained folder occurrence in the editor rather than pretending the selected catalog track identifies a FLAC.
- Disable or clearly fail the action when the executable is unconfigured/missing, the target is not current, or the selection has no physical file/folder.
- Do not monitor or own player lifetime, playback position, queue, or errors beyond initial process-launch success/failure.

Verification gate:

- Settings tests cover configuration save/reload/reset and exclusion from native library backup.
- Command tests prove physical-file targeting, no catalog-track inference, exact selection behavior, and no launch on view/editor open.
- Launcher tests cover quoting, Unicode, missing executable, missing target, and process-start failure through fakes/disposable paths.
- Focused FlaUI verifies accessible command state and configuration/error flows without starting Resonic.
- Manual acceptance uses the installed Resonic beta to play representative approved audio and, only if supported, open a disc folder.

Review gate:

- Run `architecture-review` for the player boundary.
- Run `code-review` for process safety and no catalog-track/file association drift.
- Run `ui-review` for command naming and unavailable-state explanation.

Implementation result:

- Added a per-user Resonic executable path to `ui-state.json`, deliberately outside native library backup/import data.
- Added Settings > `Resonic Player`, with a current configured/not-configured label, an executable picker, and an explicit clear action.
- Added a separate Application player contract and Infrastructure `ResonicPlayerService`, reusing the structured process-launch adapter. Executable and physical FLAC are passed as separate `ArgumentList` entries.
- Folder Tree now offers `Play`/`Play in Resonic` only for exactly one eligible physical-file row and only after a player is configured. Selection, startup, scanning, editor open, and catalog-track selection never launch it.
- Missing executable, missing physical file, and process-start failure produce truthful surface status without crashing or changing SQL.
- Disc-folder invocation was not implemented: no trustworthy unattended evidence established that the installed beta accepts directory targets. The editor therefore has no play button and no catalog-track/file claim.
- UI-test composition uses a fake picker and fake external player; automated UI verification never starts Resonic.

Tests added/updated:

- Disposable executable/file launch tests for Unicode, spaces, apostrophes, ampersands, one structured target argument, missing configuration, and missing targets.
- Per-user settings picker/persistence/clear coverage that preserves neighboring UI state.
- Folder Tree exact-one physical-file eligibility and explicit no-disc-folder coverage.
- XAML mechanics coverage for Settings and Folder Tree commands and absence of a catalog-track editor play action.
- FlaUI configuration-to-enabled-playback coverage through fake picker/player services.

Verification completed:

- Focused Resonic/settings/WPF mechanics suite: 48/48 passed.
- Complete non-UI suite: 361/361 passed.
- Phase 2 FlaUI: 33/33 passed.
- Solution build: 0 warnings/errors.

**Superseded acceptance:** executable selection and the player-specific command path were removed by the approved acceptance correction below. Current verification uses the Windows default `.flac` application and retains the no-disc-folder limitation.

### 5. Write Managed Disc And Catalog-Track Notes Beside Audio

**Status:** Completed 2026-07-16

Deliverables:

- Define the DG-7 versioned managed-note document contract and deterministic renderer in Application.
- Load disc and catalog-track note data through an Application query/use case, preserving `TrackIndex` order and clearly separating disc notes from catalog-entry notes.
- State in the generated document that catalog track sections describe MusicLibrary catalog entries and are not mappings to individual physical files.
- Add a pure write planner that resolves explicitly selected disc-folder occurrences, target filenames, current managed/unmanaged state, content hashes, and ready/blocked reasons.
- Add a preview surface showing every target path, whether it is create/replace/blocked, and the complete output or a clear diff/summary before writing.
- Implement Infrastructure inspection and same-directory staged atomic write/replace with immediate pre-write revalidation.
- Block unknown, unavailable, missing, ambiguous, or non-managed collisions; report partial truth if a multi-folder batch stops after some atomic writes.
- Keep note files outside `AudioFileLocations`, FLAC counts, folder rename inventory fingerprints, SQL filepath snapshots, and backup import behavior.
- Add explicit commands only from folder/disc contexts where the destination occurrence is unambiguous. Do not write on catalog save, scan, import, rename, startup, or close.

Verification gate:

- Renderer golden tests cover empty notes, Markdown, Unicode, multiple catalog entries, deterministic ordering, and the no-track/file-association wording.
- Planner tests cover several occurrences, split suffix folders, duplicate selections, existing managed output, non-managed collisions, changed-after-preview files, missing folders, long paths, and mixed ready/blocked batches.
- Writer integration tests use disposable temporary roots and prove atomic create/replace, failure preservation of prior content, revalidation, cancellation, and partial-result reporting.
- Folder transformation tests prove managed note files do not alter FLAC inventory fingerprints or rename eligibility.
- Import contract tests continue to prove zero filesystem access.
- Focused FlaUI covers preview clarity, accessible commands, ready/blocked reasons, and write-result reporting without touching live `F:` roots.

Review gate:

- Run `architecture-review` for renderer/planner/writer ownership and SQL-versus-filesystem boundaries.
- Run `code-review` for overwrite safety, encoding, atomicity, revalidation, and partial failure.
- Run `ui-review` for preview comprehension and explicit mutation intent.

Implementation result:

- Added a versioned `MusicLibrary Notes.md` contract with a stable managed marker and deterministic UTF-8-without-BOM Markdown renderer.
- Generated documents contain disc identity and notes plus catalog entries in `TrackIndex` order, and explicitly state that catalog entries are not mappings to individual physical audio files.
- Added an Application planner that deduplicates selected disc-folder occurrences and classifies every inspected target as create, replace, or blocked from current evidence.
- Added a complete preview window showing target path, full generated content, blocked reasons, and one explicit `Write notes` action; previewing never mutates the filesystem.
- Added a Windows file-store adapter that stages in the destination directory, immediately revalidates preview evidence, atomically creates or replaces, never overwrites an unmanaged filename collision, and cleans up staging files best-effort.
- Batch execution stops at the first failed atomic write and reports written, failed, and not-started entries truthfully.
- Managed notes and their staging files are excluded from audio inventory fingerprints and therefore do not affect FLAC counts, SQL path snapshots, or folder-rename eligibility.
- The Folder Tree toolbar and context menu expose notes only for unambiguous selected retained disc-folder occurrences. Startup, scan, import, catalog save, rename, and close never write notes.
- UI-test composition uses an in-memory managed-notes service; automated UI verification never writes to live audio roots.

Tests added/updated:

- Renderer coverage for deterministic ordering, Markdown, Unicode, stable marker, and the explicit no-file-mapping statement.
- Planner coverage for duplicate selections, create/replace classification, and unmanaged collisions.
- Disposable-path writer coverage for UTF-8 atomic create/replace, unmanaged collision preservation, changed-after-preview preservation, staging cleanup, and partial batch truth.
- Folder inventory fingerprint coverage proving managed notes and staging files do not affect rename safety evidence.
- XAML mechanics and FlaUI coverage for the complete read-only preview and explicit test-only write/result flow.

Verification completed:

- Focused managed-notes/WPF mechanics suite: 12/12 passed.
- Complete non-UI suite: 368/368 passed.
- Targeted managed-notes FlaUI: 1/1 passed.
- Solution build: 0 warnings/errors.

**Deferred manual acceptance:** review one generated real document and explicitly authorize/write a single-folder live pilot when the owner returns. No automated test touched `F:`.

### 6. Cross-Feature Verification, Documentation, And Release Readiness

**Status:** Automated work completed 2026-07-16 — awaiting owner live acceptance

Deliverables:

- Run the full build and complete non-UI suite.
- After warning the owner and receiving confirmation that the desktop is free, run complete Phase 2 FlaUI and Phase 3 performance smoke collections.
- Check for and stop only test/build processes clearly created by the verification run.
- Run structured `architecture-review`, `code-review`, and `ui-review`; correct all accepted findings and rerun affected gates.
- Use `documentation-refresh` to reconcile README, project/user/installation guides, business rules, UI behavior, quality requirements, decisions, architecture, progress, and handoff.
- Confirm version 2.0.0 metadata, About text, update comparison, and installer source naming. Build the installer only when explicitly included in the release handoff.
- Record the final live/manual acceptance evidence and move this plan to `completed` only after all mandatory user tests are accepted.

Verification commands:

```powershell
dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false
dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false
```

FlaUI/performance commands must be selected from the current test project and run only after the owner confirms the computer is free.

Review result:

- `architecture-review`: no dependency-direction or ownership drift found. Application owns filesystem/process policy contracts, Infrastructure owns Windows/EF details, Presentation owns selection and status, and the executable remains limited to composition plus WPF mechanics.
- `code-review`: corrected managed-notes preview exception containment; changed existing-file evidence inspection from whole-file buffering to streamed marker/hash inspection; added create-new staging, missing-folder, cancellation, empty-notes, and extended-length-path coverage.
- `ui-review`: no critical/high state-truthfulness issue found. Commands remain explicit and selection-scoped; the managed-notes surface distinguishes preview, ready/blocked planning, execution, failure, and not-started states without implicit writes.
- `documentation-refresh`: reconciled README, project/user/installation guides, business rules, UI behavior, quality requirements, architecture, decisions, progress, and handoff with the implemented 2.0.0 behavior.

Verification completed:

- Solution build: 0 warnings/errors.
- Complete non-UI suite: 371/371 passed.
- Complete Phase 2 FlaUI: 34/34 passed.
- Phase 3 performance smoke: 7/7 passed.
- No MusicLibrary, `dotnet`, or `VBCSCompiler` process remained after desktop verification.
- Version metadata is 2.0.1 in `Directory.Build.props` and `installer/MusicLibrary.iss`; update/install documentation uses `v2.0.1` and `MusicLibrarySetup-2.0.1.exe`.
- The unsigned self-contained x64 installer was built on 2026-07-19 at `artifacts/installer/MusicLibrarySetup-2.0.1.exe`; setup and published-application metadata both report 2.0.1, `appsettings.json` is absent, and focused packaging checks pass 2/2.

Remaining gate:

- The plan stays active until the automated acceptance-correction suite is complete and the owner completes the mandatory real-environment checks below, especially Explorer/default-player handoff and one reviewed single-folder managed-notes write. No automated test touches live `F:` audio paths.

Post-completion user test: mandatory.

## Acceptance Correction — Live Typography And Windows Default Music Player

**Status:** Implementation complete 2026-07-20 — Stage 9 verification in progress

### Goal

- Make every text-size command update all currently open MusicLibrary windows immediately and smoothly, without restarting or reloading the application.
- Remove Resonic-specific terminology, executable selection, and per-user player configuration.
- Send one explicitly selected retained physical FLAC to the Windows default application registered for `.flac` files.

### Non-Goals And Preserved Boundaries

- Do not embed a player, manage playback state, infer a physical file from a catalog track, or add disc-folder playback.
- Do not launch anything from startup, selection, refresh, editor open, or double-click inside MusicLibrary. `Play` remains the sole explicit playback action.
- Do not query or edit Windows file-association registry state. Windows remains the authority for the default FLAC application.
- Do not add Resonic-specific command-line workarounds, executable discovery, or player-specific fallback behavior to the generic Music Player contract.
- Keep fixed icon glyph sizes unchanged. Button text and auto-sized button geometry continue to participate in application text scaling.

### Current Evidence And Problems

- `TypographyResources.Apply` replaces values in the application resource dictionary, and `MainWindow` subscribes to `TextSizeSettingsViewModel.Offset`, but owner acceptance shows rendered controls retain their prior sizes until restart.
- The existing Phase 2 test proves only that the persisted/menu display changes from `default` to `+1`; it does not measure a rendered text element or row-height resource before and after the command.
- `ResonicPlayerSettingsViewModel`, `IResonicPlayerPathPicker`, `WpfResonicPlayerPathPicker`, the Settings submenu, and `StoredUiState.ResonicPlayerExecutablePath` require the user to locate an executable even though Windows already owns the `.flac` association.
- `ResonicPlayerService` currently starts that configured executable with one structured file argument. It does not use the Windows default-file action.

### Decisions

1. Text scaling will remain additive (`-2` through `+4`) and persisted, but typography values will live in a replaceable runtime resource dictionary so changing the dictionary invalidates every `DynamicResource` consumer across main, editor, detached, preview, Quick Reference, and Database Setup windows. No application reload is planned.
2. Playback will use Windows shell `open` semantics (`UseShellExecute = true`) on the absolute FLAC path. This is the programmatic equivalent of asking Windows to open the file, not simulated mouse input and not a manually reconstructed registry command.
3. The Resonic configuration submenu and executable picker will be removed. Folder Tree wording becomes generic `Music Player` wording, and Play eligibility depends only on exactly one eligible retained physical FLAC plus the injected player service.
4. An existing legacy `ResonicPlayerExecutablePath` value in `ui-state.json` will be safely ignored and naturally disappear on a later settings save; it is not migrated into another setting because no player path remains.
5. A successful shell handoff will be reported as `Opened the physical file with the Windows default music player`, not as verified playback. A missing file, missing association, denied launch, or shell error remains a truthful actionable failure.
6. If the installed default player accepts the shell handoff but fails internally for a particular path, MusicLibrary cannot reliably detect that failure. A player-specific fallback will be considered only after reproducing a concrete failing path; the generic implementation will not guess with short paths, registry parsing, temporary playlists, or alternate executables.

### Affected Areas

- WPF typography resources and main-window change routing: `App.xaml`, `TypographyResources.cs`, `MainWindow.xaml.cs`, and semantic `DynamicResource` consumers.
- Player contract/composition: `IExternalAudioPlayerService`, external-launch request/adapter, `App.xaml.cs`, and UI-test fakes.
- Presentation/UI: `MainWindowViewModel`, `FolderTreeWorkspaceViewModel`, `FolderTreePaneViewModel`, `MainWindow.xaml`, and `FolderTreePane.xaml`.
- Cleanup: Resonic settings ViewModel, picker interface/implementation, obsolete UI-state property, and Resonic-named tests/automation identifiers where they are not persisted product keys.
- Durable docs: business rules, UI behavior, user/installation/project guides, architecture/decisions/progress/handoff, and this plan.

### Stage 7 — Characterize And Repair Live Typography

**Type:** test + implementation
**Status:** Implemented and verified 2026-07-20

- Add a real WPF/FlaUI assertion that observes rendered font or layout size before and after changing the setting in the same process.
- Characterize the current resource replacement to confirm the failing boundary before changing it.
- Move semantic typography values into a dedicated replaceable runtime resource dictionary and atomically swap it on offset changes.
- Verify all open windows receive the change, row height follows the offset, relative size hierarchy remains intact, button text/layout grows, and fixed glyph resources remain unchanged.
- Preserve persistence, limits, reset behavior, focus, selection, editor state, and Folder Tree state.

**Rollback point:** typography-only commit/build with the strengthened live-render regression test.

**Stop criteria:** do not proceed if live updates require recreating windows or losing user state; reassess the WPF resource boundary instead.

Implementation result:

- Removed the static boxed typography values from `App.xaml` and made `TypographyResources` own a dedicated runtime `ResourceDictionary`.
- Offset changes remove and reinsert that complete merged dictionary, invalidating every live `DynamicResource` consumer without reloading any window or application state.
- Preserved the semantic size hierarchy, additive row height, persisted limits/reset behavior, and explicit fixed glyph sizes.
- Strengthened Phase 2 automation to measure a stable rendered text element at default, `+4`, and reset in the same application process instead of checking only the menu label.
- The desktop gate exposed the actual acceptance defect: `SetOffset` had published `PropertyChanged("SetOffset")`, so the WPF subscriber listening for `Offset` never ran. It now publishes `Offset` explicitly, with a unit regression assertion against the private-method name.
- The strengthened FlaUI test now passes for live growth and reset. Focused and final suite results are recorded under Stage 9.

### Stage 8 — Replace Resonic Configuration With Default Music Player

**Type:** implementation + cleanup
**Status:** Implemented and verified 2026-07-20

- Change the player service to accept only one physical file path and delegate it to Windows shell-open semantics.
- Extend or specialize the external launch boundary so shell-open and direct executable launches remain explicit and testable; Explorer continues using structured direct arguments.
- Remove executable picker/configuration UI and Resonic-only state/classes.
- Rename commands, statuses, automation names, test fakes, and user-facing text to `Music Player` while preserving the one-physical-FLAC eligibility rule.
- Map no-association and shell failures to clear status messages without claiming playback verification.
- Add paths containing spaces, ampersands, apostrophes, non-ASCII text, and long-but-supported components to disposable/fake coverage. Automated tests must not launch the real default player or touch live `F:` roots.

**Rollback point:** generic player contract and UI cleanup with focused tests green.

**Stop criteria:** do not inspect/edit file-association registry state or add a Resonic-specific fallback without a new owner decision and concrete reproduction evidence.

**Implementation result:**

- Replaced the configured-executable player contract with a single physical-file contract and a `DefaultMusicPlayerService` that asks Windows to shell-open the exact retained FLAC path.
- Made direct process launch and shell-open explicit through `ExternalProcessLaunchMode`; Explorer retains its structured direct launch and shell-open rejects process arguments.
- Removed the Resonic settings ViewModel, executable picker, stored executable property, dependency registrations, and Settings submenu. Legacy JSON properties are ignored by normal deserialization and disappear on a later settings save.
- Renamed Folder Tree commands, automation identifiers, labels, status text, test fakes, and focused tests to generic Music Player terminology. Play is enabled only for exactly one eligible retained physical file and no longer depends on configuration.
- Success text reports only the Windows handoff; a failed association points the user to the Windows default app for FLAC files.
- Focused player, Explorer, settings-store, XAML mechanics, and Folder Tree mechanics verification passed 63/63 using isolated output. FlaUI remains intentionally pending the Stage 9 desktop gate.

### Stage 9 — Verification, Review, And Documentation

**Type:** verification + review + documentation
**Status:** Automated verification completed 2026-07-20; owner live player/path acceptance remains

- Run focused text-size, player, settings-store, WPF-mechanics, and Folder Tree tests.
- Run the solution build and complete non-UI suite.
- Warn the owner and wait for desktop availability before running the strengthened targeted and complete Phase 2 FlaUI suites.
- Run focused UI/code review for resource invalidation, state preservation, shell-boundary truthfulness, accessibility names, and removal of stale Resonic references.
- Use `documentation-refresh`; search production/docs/tests for stale `Resonic`, configured-player, and restart-required claims.

**Progress:**

- Focused Stage 7 typography/mechanics verification passed 37/37; focused Stage 8 player, Explorer, settings-store, XAML, and Folder Tree verification passed 63/63.
- Complete non-UI suite passed 375/375 after the final typography correction.
- Targeted live typography/default-player FlaUI passed 2/2; complete Phase 2 FlaUI passed 35/35 in 1 minute 34 seconds.
- Solution build succeeded with 0 warnings and 0 errors after final verification.
- Focused code review found no correctness or boundary defect in the final player/typography design; it corrected disposal of the transient launched-process wrapper. Focused UI review found the command eligibility, accessibility names, handoff wording, and rendered live behavior truthful.
- Documentation refresh updated README, user/installation/project guides, BR-17, UI-37, QR-04, architecture, durable decisions, progress, handoff, and this plan. Current production code/XAML and formal docs contain no stale player-configuration claim; the active plan retains clearly marked superseded Resonic history.
- No `dotnet`, MusicLibrary, compiler-server, or test-host process remained after final verification; the process query returned no matches.

### Acceptance-Correction Verification

```powershell
dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false
dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false
```

After explicit desktop approval, run the focused live typography/player FlaUI tests and then the complete Phase 2 collection. Check for and stop only test/build processes created by those runs.

### Acceptance-Correction Decision State

- Owner decisions already supplied: live on-screen typography is required; generic `Music Player` terminology is required; Windows default `.flac` association replaces executable selection.
- Implementation default requiring owner review: remove the obsolete player submenu entirely rather than leave a non-actionable `Music Player (Windows default)` Settings entry.
- No other blocking decision is open. The first live player pilot should use both an ordinary path and one path known to be troublesome in Resonic.

### Acceptance-Correction User Test Instructions

1. Keep the main window, editor, one detached Folder Tree pane, and Quick Reference open. Change text size through several steps and confirm every open surface changes immediately without losing selection, text, window state, or focus context.
2. Confirm button text and auto-sized controls grow without clipping while icon-only glyphs remain visually unchanged. Reset to default and restart to confirm persistence.
3. Confirm Settings has no Resonic executable configuration and all playback labels say `Music Player`.
4. With Windows configured to use the preferred application for `.flac`, select one retained physical FLAC and invoke `Play`; confirm the default player receives it. Merely selecting or double-clicking MusicLibrary rows must not launch it.
5. Repeat with spaces, punctuation, Unicode, and one path previously troublesome for Resonic. If Windows reports a successful handoff but Resonic does not play it, record the exact path shape for a separate player-specific investigation.
6. Temporarily remove/change the Windows `.flac` association or use a disposable missing path and confirm MusicLibrary reports a truthful failure without changing SQL or filesystem content.

Post-completion user test: mandatory.

## Acceptance Correction — Window Resize Hit Target And Shell-Handoff Result

Owner acceptance of 2.0.2 identified two small but trust-relevant defects: the native resize border is difficult to acquire reliably, and a successful Windows shell handoff can be displayed as a failure when Windows reuses an existing player and returns no new `Process` wrapper.

### Goals And Boundaries

- Give every ordinary resizable MusicLibrary window a stable inward resize hit target on all four edges and corners while retaining its existing Windows title bar, caption buttons, minimum size, layout, and saved bounds.
- Treat a shell-open request as successfully handed to Windows when `Process.Start` completes without throwing, even if it returns `null`; retain the stricter non-null process requirement for direct executable launches.
- Preserve the exact-file, explicit-action, Windows-default-player contract. Do not add Resonic-specific logic, registry inspection, simulated mouse input, playback-state claims, or retries.
- Keep the border behavior in the WPF executable and process semantics in Infrastructure. No Domain, catalog, SQL, backup, or filesystem-observation change is in scope.

### Stage 10 — Repair Native Resize Acquisition

**Type:** UI implementation + test
**Status:** Implemented; automated mechanics verification passed 2026-07-22

- Add one WPF-owned native hit-test helper that extends each standard resizable window's edge/corner target inward by a modest device-independent margin.
- Attach it to the main, editor, setup, preview, reference, and keyword windows; leave the existing custom borderless detached Folder Tree window on its dedicated resize-grip behavior.
- Return standard `WM_NCHITTEST` edge/corner results only while the window is normally resizable and not maximized. Preserve all ordinary client, caption, caption-button, and minimized/maximized behavior outside the narrow edge band.
- Add focused mechanics coverage for attachment and edge/corner mapping. Follow with a manual cursor/drag check and, after the desktop gate, a native/FlaUI resize scenario if stable.

**Risk and mitigation:** an oversized inward band could steal clicks from edge controls. Keep the band narrow, cover corners explicitly, and manually inspect representative windows and larger text settings.

**Rollback point:** remove the helper and its constructor attachments without affecting layout or persisted window bounds.

Implementation result:

- Added executable-owned `WindowResizeHitTarget`, which uses DPI-aware `WM_NCHITTEST` edge/corner results for an eight-device-independent-unit inward band only while an ordinary window is normally resizable.
- Attached the shared behavior to the main, editor, database setup, Quick Reference, performer-keyword, managed-notes preview, and folder-transformation preview windows. The borderless detached Folder Tree window retains its existing custom grip behavior.
- Added pure edge/corner mapping coverage and a mechanics assertion for the complete standard-window set. Focused non-UI verification passes; live cursor/drag verification remains behind the desktop gate.

### Stage 11 — Correct Shell-Handoff Truthfulness

**Type:** Infrastructure implementation + test
**Status:** Implemented and verified 2026-07-22

- Isolate the process-start call sufficiently to characterize both a returned process wrapper and a `null` shell handoff without launching a real external application in tests.
- Report success for `ShellOpen` when no exception is raised, regardless of the returned wrapper; continue to report failure for a `Direct` launch that returns no process.
- Preserve argument rejection for shell-open and existing exception-to-failure mapping.
- Add regression tests for shell-open `null`, direct-launch `null`, argument rejection, and the constructed `UseShellExecute` modes.

**Risk and mitigation:** MusicLibrary still cannot prove playback; existing success wording already claims only a Windows handoff. Exceptions and invalid requests remain actionable failures.

**Rollback point:** Infrastructure launcher and focused tests only.

Implementation result:

- `WindowsExternalProcessLauncher` now uses a narrow internal process-start seam so tests can reproduce a `null` process wrapper without launching a real player.
- Shell-open returns success whenever process start raises no supported exception, including an existing-player handoff with no wrapper. Direct launch still fails on `null`, shell arguments remain rejected before launch, and exception mapping is unchanged.
- Regression coverage verifies shell/direct `UseShellExecute`, exact Unicode/punctuation paths, structured direct arguments, shell argument rejection, and the contradictory status root cause.

### Stage 12 — Verification, Review, And Documentation

**Type:** verification + UI review + documentation
**Status:** Automated verification and reviews complete; live acceptance pending

- Run focused resize/player tests, the solution build, and the complete non-UI suite.
- Review native-hook lifecycle, DPI/virtual-screen coordinate handling, caption preservation, direct-launch semantics, and status truthfulness.
- Warn the owner and wait for desktop availability before any FlaUI/native-window automation.
- Refresh durable UI/quality/architecture notes only where the corrected contract needs to be preserved.

Progress:

- Focused resize/player and WPF mechanics tests pass 52/52.
- Solution build succeeds with 0 warnings and 0 errors; the complete non-UI suite passes 388/388.
- Focused code/UI review found no correctness or layer-boundary defect. Remaining uncertainty is deliberately visual/native: cursor stability, drag behavior, caption controls, and maximized behavior require the desktop gate.
- Documentation refresh updated UI-01, UI-37, QR-04, architecture, durable decisions, progress, handoff, and this plan.
- The only observed MusicLibrary process after verification is the owner's installed application under `C:\Program Files`; it was not started or stopped by the test run.
- After the owner opened the desktop gate, the complete Phase 2 FlaUI suite passed 35/35. Live cursor/drag and real default-player acceptance remain owner-run checks because the automation deliberately uses fake external actions.

### Resize And Shell-Handoff User Test Instructions

1. Restore the main window to a non-maximized size. Approach every edge and corner from both inside and outside; confirm the appropriate resize cursor appears steadily and drag each edge once.
2. Repeat on the editor and one preview/reference window. Confirm title-bar move, minimize, maximize, close, minimum size, and saved/restored bounds still work.
3. Maximize the main window and confirm its screen edges do not misleadingly offer resizing; restore it and confirm resizing returns.
4. Select one retained FLAC while the preferred Windows player is already running, choose `Play`, and confirm the player receives the file without MusicLibrary displaying a contradictory failure.
5. Repeat once with the player closed. Temporarily test a missing/unassociated file only if convenient and confirm the existing actionable failure remains.

Post-completion user test: mandatory.

## Acceptance Correction — Windows-Default File Manager Reveal

The owner accepted replacing Explorer-specific reveal behavior with a generic Windows shell-open of the relevant folder. Exact file highlighting may be lost; the independent `Play` command must continue to open the exact selected physical FLAC.

### Goals And Boundaries

- Shell-open a selected disc folder directly and a selected physical file's containing folder through Windows so an installed Explorer replacement can handle folder opening.
- Rename user-facing `Explorer` terminology and matching presentation identifiers to `File manager` terminology so the UI does not promise Microsoft File Explorer.
- Preserve existence checks, explicit invocation, selection eligibility, last-known SQL state, and actionable launch failures.
- Preserve exact-file playback unchanged: `Play` continues to pass the selected FLAC itself to the Windows default `.flac` application.
- Do not discover, configure, or invoke Directory Opus, OneCommander, or any other file manager executable directly. Do not edit folder associations or the registry.

### Stage 13 — Replace Explorer-Specific Reveal With Folder Shell-Open

**Type:** Infrastructure + Presentation/UI implementation and test
**Status:** Implemented and verified 2026-07-22

- Change `WindowsPathRevealService` to issue an argument-free `ShellOpen` request for the target folder. For physical files, validate the file first and derive its containing folder.
- Return truthful generic file-manager success/failure text; no success message may claim that the physical file was selected.
- Rename Explorer-specific commands, automation names/IDs, labels, tooltips, methods, and tests to file-manager terminology where they are not persisted contracts.
- Add regression coverage for exact folder shell-open, file-parent shell-open, Unicode/punctuation paths, missing targets, and no shell arguments.
- Retain and run the existing player regression proving `Play` receives the exact selected FLAC.

**Risk and mitigation:** generic Windows folder opening cannot guarantee exact file highlighting or that every third-party manager registers/intercepts the folder verb. The UI will promise only that the relevant folder was opened through Windows.

**Rollback point:** path-reveal adapter, presentation terminology, and focused tests only.

Implementation result:

- `WindowsPathRevealService` validates the retained target, shell-opens a folder directly, and resolves a physical file to its containing folder before issuing an argument-free shell-open request.
- Folder Tree and editor command/property/automation identifiers plus visible labels, tooltips, menu text, statuses, and failures now consistently use `File manager`; no success text claims that a physical file was highlighted.
- Playback remains a separate path: its ViewModel still constructs the selected row's full physical FLAC path, and `WindowsDefaultAudioPlayerService` passes that exact path to an argument-free shell-open request.
- Focused path-reveal/player/UI mechanics tests pass 26/26.

### Stage 14 — Verification, Review, And Documentation

**Type:** verification + UI/code review + documentation
**Status:** Automated verification and documentation complete; live acceptance pending

- Run focused path-reveal/player/UI mechanics tests, solution build, and complete non-UI suite.
- Review exact-file playback separation, shell argument safety, status truthfulness, accessibility names, and stale Explorer terminology.
- Refresh UI/quality/user/architecture/context documentation.
- Warn the owner and wait for desktop availability before FlaUI.

Verification result:

- Solution build succeeds with 0 warnings and 0 errors.
- Complete non-UI suite passes 388/388.
- Complete Phase 2 FlaUI suite passes 35/35 after explicit desktop approval; fake external services ensure the run does not open a file manager/player or touch live audio roots.
- Final code review found no important correctness, safety, layer-boundary, accessibility, or wording defect. The remaining blind spot is necessarily live Windows integration with the owner's configured replacement file manager and default FLAC player.
- Durable user, UI, business-rule, quality, architecture, progress, and handoff documentation now distinguish folder reveal from exact-file playback.

### File-Manager User Test Instructions

1. Configure the preferred file manager's Windows/Explorer replacement mode, if it provides one.
2. Select a disc-folder row and choose `Open folder`; confirm the selected disc folder opens in the preferred manager.
3. Select a physical FLAC and choose `Open folder`; confirm its containing folder opens. The file need not be highlighted.
4. With that same FLAC still selected, choose `Play`; confirm the exact selected file—not merely its folder or another file—is handed to the default music player.
5. Test a retained missing path and confirm MusicLibrary reports failure without changing SQL or disk.

Post-completion user test: mandatory.

## Acceptance Addition — Catalog Disc Actions, Toolbar Layout, And Button Tooltips

The owner approved disc-scoped actions for ordinary catalog views and a consistent toolbar/tooltips pass. Catalog rows identify their disc and the disc-owned physical inventory, but never an individual catalog-work/FLAC mapping. `Play disc` therefore starts the preferred retained occurrence at its first eligible FLAC; `List files` navigates to that occurrence in Folder Tree; `Open folder` opens its disc folder.

### Decisions And Boundaries

- Preferred occurrence order is the persisted root `PreferencePriority`: `MUSIC`, then `LESS GOOD`, then `CD-RIP`; path and physical-file ordering break ties deterministically.
- `Play disc` hands the first eligible FLAC from that occurrence to the Windows default `.flac` application. It does not claim that every player will queue the remaining files or that the selected catalog work maps to that file.
- `List files` switches to the selected row's genre Folder Tree, activates the preferred root tab, selects its first eligible physical file, and scrolls it into view.
- `Open folder` opens the preferred retained disc folder through the Windows-configured file manager. It does not promise Microsoft Explorer or file highlighting.
- Catalog shortcuts are `Ctrl+P` Play disc, `Ctrl+L` List files, `Ctrl+O` Open folder, `Ctrl+D` New disc, `Ctrl+T` New track, and `Ctrl+E` Editor/edit selected track. Folder Tree reuses `Ctrl+P` for its selected physical file and `Ctrl+O` for its selected folder/file location; `Ctrl+L` has no Folder Tree action because files are already listed.
- Every WPF `Button` receives a concise tooltip that explains its action and includes the shortcut only when that button has one. Disabled buttons must still expose their tooltips. Menu items and non-button controls are outside this tooltip inventory unless already documented separately.
- No SQL schema, scan, backup, catalog-track/file inference, filesystem mutation, player executable discovery, or player-specific integration is in scope.

### Stage 15 — Resolve Preferred Disc Occurrence And Catalog Commands

**Type:** Presentation implementation + test
**Status:** Implemented and non-UI verified 2026-07-22

- Add one focused Presentation resolver for a catalog row's preferred retained disc occurrence and first eligible physical FLAC using the shared snapshot only; no filesystem probing occurs during selection or command availability.
- Add `Play disc`, `List files`, and `Open folder` commands to `MainWindowViewModel`, update their availability when accepted catalog selection, busy state, snapshot, or selected view changes, and report truthful status/failure messages.
- Keep Windows launching behind `IExternalAudioPlayerService` and `IPathRevealService`.
- Add a Folder Tree navigation API that ensures the genre workspace is prepared, activates the preferred pane, requests one first-file selection, and leaves WPF scrolling/focus realization to the pane control.
- Test root preference, deterministic first-file choice, missing/unknown inventory, exact file handoff, folder handoff, genre routing, pane activation, and selection request.

**Rollback point:** new resolver/commands/navigation API and focused tests only.

Implementation result:

- Added a shared-snapshot-only resolver for preferred retained disc occurrence and one deterministic first eligible FLAC. Root priority remains `MUSIC`, `LESS GOOD`, then `CD-RIP`; multiple occurrences under one root are disambiguated by relative folder path.
- Added catalog `Play disc`, `List files`, and `Open folder` commands with exact-one selection/busy/snapshot/view availability and truthful external-action status.
- `List files` now passes the exact resolved root, relative folder, and relative FLAC into the matching genre Folder Tree so split/multiple occurrences cannot select a different row with the same Disc ID.
- Focused resolver, ViewModel, Folder Tree selection, and WPF mechanics coverage passes as part of the 58-test feature suite.

### Stage 16 — Rebuild Toolbars And Global Shortcut Routing

**Type:** WPF layout/mechanics + test
**Status:** Implemented and non-UI verified 2026-07-22

- Catalog toolbar: left `Play disc`, `List files`, `Open folder`; right `New disc`, `New track`, `Editor`, `Edit selection...`.
- Folder Tree first row: left `Play`, `Open folder`, `Notes...`, status; right `Refresh selected`, `Refresh tab`, with the transient cancel action kept adjacent to the refresh group while a refresh runs. Preserve the second-row search/conversion controls and scope row.
- Rename only visible file-manager wording to `Open folder`; keep non-persisted implementation identifiers generic rather than Explorer-specific.
- Extend main-window shortcut routing contextually without intercepting text-entry paste or editor-window bindings. Preserve `Ctrl+F`, Enter-to-edit, typed jump, navigation, multi-selection, and existing editor shortcuts.
- Add mechanics and FlaUI coverage for order/alignment, visible labels, command availability, shortcuts, and navigation to a selected Folder Tree file.

**Rollback point:** XAML layout and shortcut cases can be reverted independently of Stage 15 action resolution.

Implementation result:

- Catalog and Folder Tree toolbars use the approved left/right ordering and visible labels, with refresh cancellation retained beside the right-aligned Folder Tree refresh controls.
- Main-window routing now provides contextual `Ctrl+P`, `Ctrl+L`, and `Ctrl+O` while preserving existing browsing/editor routes and leaving `Ctrl+V` untouched.
- Programmatic Folder Tree selection scrolls and focuses the resolved physical row and activates a detached target pane when needed.

### Stage 17 — Add Tooltips To Every WPF Button

**Type:** accessibility/UI implementation + test
**Status:** Implemented and non-UI verified 2026-07-22

- Inventory every `Button` in the root WPF XAML files, including template/repeated-row buttons and secondary windows.
- Give each a short action-oriented tooltip; append the active keyboard gesture in a consistent form such as `Shortcut: Ctrl+P` or `Shortcut: Esc` only where the application actually supports it.
- Enable tooltip display for disabled buttons through one application-level style without changing their content, command, sizing, glyph scaling, accessibility name, or enabled state.
- Add a structural test that fails when a future WPF button lacks a tooltip, while allowing a tooltip supplied by an applicable named/implicit style.

**Rollback point:** tooltip/style/XAML attributes and their inventory test only.

Implementation result:

- Every root WPF XAML `Button` now has an action-oriented tooltip; only implemented shortcuts are included.
- The application-level implicit button style enables tooltip display while disabled, and named button styles inherit it.
- A structural regression test inventories every root XAML button and the disabled-tooltip style.

### Stage 18 — Verification, Review, Documentation, And Live Acceptance

**Type:** verification + UI/code review + documentation
**Status:** Automated verification/review/documentation complete; live acceptance pending

- Run focused resolver/ViewModel/WPF mechanics tests, solution build, and complete non-UI suite.
- After the desktop gate, run complete Phase 2 FlaUI and manually inspect narrow-window layout, disabled tooltips, shortcut routing, selected-row scrolling, detached-pane behavior, and larger text offsets.
- Review disc/file truthfulness, no-probe command availability, async selection/navigation ordering, MVVM ownership, tooltip completeness, accessibility names, and existing shortcut preservation.
- Refresh user guide, UI behavior, business rules, quality requirements, project/architecture context, progress, handoff, and Quick Reference shortcut text.

Progress:

- Focused feature suite passes 58/58; solution build succeeds with 0 warnings/errors; complete non-UI suite passes 395/395.
- Code review corrected one multi-occurrence consistency risk by making Folder Tree selection consume the resolver's exact relative folder and file rather than selecting by Disc ID/root alone. No remaining important correctness, safety, dependency-direction, MVVM, or external-action findings were identified.
- Quick Reference and durable README/user/UI/business/project/architecture/decision documentation now describe the disc-scoped semantics, toolbar labels, preferred-root order, and shortcuts without claiming a catalog-work/file association.
- The first complete Phase 2 run exposed stale accessibility names (`List disc files` / `Open disc folder`) that differed from the approved visible labels. The names were aligned to `List files` / `Open folder`; the rerun passes 35/35.
- No live `F:` path was accessed and no real external application was launched by automated verification. Owner visual/live behavior acceptance remains.

### Catalog Toolbar And Tooltip User Test Instructions

1. In general `Music` and representative classical/modern catalog views, select a row with known retained inventory. Confirm `Play disc`, `List files`, and `Open folder` enable; select an unknown disc and confirm they disable without probing the drive.
2. Choose `Play disc` and confirm the default player receives the first FLAC from the preferred `MUSIC` occurrence. Confirm the status claims only the exact handoff, not full-disc queuing or catalog-work matching.
3. Choose `List files`; confirm the matching genre Folder Tree and preferred root tab open, the first file for that Disc ID is selected, and it is scrolled into view.
4. Choose `Open folder`; confirm the preferred disc folder opens in the Windows-configured file manager.
5. Verify `Ctrl+P`, `Ctrl+L`, `Ctrl+O`, `Ctrl+D`, `Ctrl+T`, and `Ctrl+E` from catalog browsing. Confirm `Ctrl+V` still pastes in Search/editor text fields and existing `Ctrl+F`, Enter, Escape, typed jump, and editor shortcuts still work.
6. In Folder Tree, confirm the requested left/right toolbar order, `Ctrl+P` plays the exact selected physical file, and `Ctrl+O` opens its containing folder. Start/cancel a refresh and confirm the transient Cancel action remains understandable.
7. Hover every button in the main window, Folder Tree, editor, setup, preview, keyword, reference, and detached windows at default and larger text sizes. Confirm each tooltip explains the action, shortcuts are truthful, disabled-button tooltips appear, and no tooltip or toolbar text clips unreasonably.

Post-completion user test: mandatory.

## Final User Test Instructions

### Prerequisites

- Use a disposable/test database for import and compatibility checks.
- Keep automated filesystem tests on temporary roots.
- Before any live write/launch pilot, select a small representative set and ensure FreeFileSync or other folder-changing tools are paused where relevant.
- Confirm Windows has the intended default application associated with `.flac` before the live player pilot.

### Required Actions

1. Open `folder tree` in every genre and confirm it appears immediately after `index`, shows the correct category/root scope, and never mixes discs or Unknown entries from another genre.
2. Verify representative classical and modern genres across `CD-RIP`, `MUSIC`, `LESS GOOD`, and `Unknown`, including one absent category directory and one intentionally unavailable storage location.
3. Detach panes from two different genre workspaces, compare them side by side, switch the main window between genres, and confirm pane identity/state never changes scope or triggers unexpected scanning.
4. Restart with a non-Neoclassical Folder Tree selected and confirm startup remains responsive, last-known SQL rows appear truthfully, and repeated view/tab switching is immediate.
5. Set text size to `-2`, `0`, `+1`, and the maximum value. Inspect main browsing, all Folder Tree rows/toolbars/tabs, detached panes, editor fields/notes/buttons, transformation preview, Quick Reference, and Database Setup. Confirm relative hierarchy remains meaningful, buttons grow with text, glyphs do not change, and no text clips at representative Windows scaling.
6. Restart and confirm the chosen text offset persists while native library export/import remains unaffected.
7. From Folder Tree, open one physical FLAC's containing folder and one disc-only folder with `Open folder`. From the editor, open each of two retained folder occurrences independently. Confirm unknown is disabled and a stale/missing target gives a truthful error without changing SQL.
8. Select one physical FLAC containing spaces and Unicode and choose `Play`. Confirm Settings has no executable picker, the intended Windows default music player receives the exact file, and merely selecting rows or opening an editor never launches it. Repeat with one path previously troublesome in Resonic and record the exact path shape if Windows accepts the handoff but the player does not play it.
9. From an ordinary catalog view, verify that `Play disc` clearly acts on the selected disc's preferred retained occurrence and does not claim that its first FLAC maps to the selected catalog work or that the player queues the remainder.
10. Preview a notes document for a disc whose one catalog work spans several FLAC files. Confirm the document lists catalog notes without pairing them to the files.
11. Preview one new managed note file, one existing managed replacement, and one non-managed filename collision. Confirm paths, content, and ready/blocked reasons are explicit.
12. Perform an approved single-folder note write, open the resulting UTF-8 document, and confirm its content and Markdown render sensibly in the preferred editor. Modify the file after a later preview and confirm execution blocks on changed evidence rather than overwriting it.
13. Preview and perform a small approved multi-folder note batch; confirm each outcome is reported separately and no FLAC, structural folder, SQL catalog row, or backup file is changed.
14. Run forward/reverse folder-name preview after a managed note file exists and confirm FLAC inventory safety checks and conversion behavior remain correct.
15. In disposable databases, replace/import an older corrected version-6 backup and confirm all canonical genre roots remain available afterward while the catalog import remains SQL-only.
16. Build/package when release handoff requests it, install 2.1.4 on a test machine, confirm About reports 2.1.4, and verify update checking compares against `v2.1.4` correctly.

## Completion Log

- 2026-07-15: Plan created after the owner identified five deferred items that were not part of the completed Neoclassical pilot. The owner approved their order: all-genre Folder Tree, additive text scaling, Explorer, Resonic, then managed note files.
- 2026-07-15: Version source and installer metadata were bumped from 1.4.0 to 2.0.0 separately from this future implementation scope.
- 2026-07-16: All five implementation stages, structured reviews, documentation refresh, solution build, 371 non-UI tests, 34 FlaUI tests, and 7 performance smoke tests completed. The plan remains active only for owner live acceptance; installer packaging was not requested.
- 2026-07-17: Owner acceptance of the all-genre Folder Tree exposed an `Unknown` refresh scope leak: a genre workspace requested every configured root and then failed while mapping another genre's result pane. The request is now limited to the selected genre's three roots. The `Unknown` catalog projection also replaces repeated internal `unknown` placeholders with the normal index subcategory and one truthful `No scanned folder` message. Isolated build completed with 0 warnings/errors, focused Folder Tree tests passed 16/16, and the complete non-UI suite passed 372/372. FlaUI was not rerun while the owner was actively using the desktop.
- 2026-07-18: Owner acceptance exposed a navigation-tree click-routing regression affecting any expanded genre while a non-index child was selected. A physical FlaUI click reproduced both layers: the full-row shim did not reliably recognize the themed glyph, and WPF selected `index` while collapsing a parent that contained the selected child. Parent nodes now expose a narrow explicit expansion lane, and `LibraryBrowserViewModel` preserves the selected child while suppressing that incidental framework selection. Ordinary category-row selection still opens `index`. Version metadata advanced to 2.0.1. Final verification: solution build 0 warnings/errors; focused mechanics/navigation 56/56; complete non-UI 374/374; complete Phase 2 FlaUI 35/35; no MusicLibrary, `dotnet`, or `VBCSCompiler` test process remained.
- 2026-07-19: At the owner's request, the self-contained win-x64 application and Inno Setup installer were built successfully as `artifacts/installer/MusicLibrarySetup-2.0.1.exe`. Setup and application file metadata both report 2.0.1, the publish output excludes `appsettings.json`, and focused packaging tests pass 2/2. The installer is not code-signed. Installation/About/update-check acceptance remains part of manual gate 16.
- 2026-07-20: After the live typography/default-player acceptance correction passed build, non-UI, targeted FlaUI, and complete Phase 2 verification, source and installer metadata advanced to 2.0.2. The unsigned self-contained x64 installer was built as `artifacts/installer/MusicLibrarySetup-2.0.2.exe`; setup and application metadata report 2.0.2, `appsettings.json` is excluded, packaging checks pass 2/2, and SHA-256 is `CDD33062F1B924DB3F68C49FBCD705220173B821B1B76967A790CC6A615A7934`.
- 2026-07-22: Owner acceptance identified an unreliable native resize acquisition area and a false player failure after a successful existing-process shell handoff. DPI-aware inward native hit targets and corrected shell/direct result semantics are implemented. Focused tests pass 52/52, solution build is clean, and the complete non-UI suite passes 388/388. Live cursor/player acceptance and FlaUI remain pending explicit desktop availability.
- 2026-07-22: Explorer-specific reveal was replaced by generic Windows folder shell-open at the owner's request. Physical-file reveal opens its containing folder, while Play remains independently bound to the exact selected FLAC. Focused tests pass 26/26, solution build is clean, complete non-UI passes 388/388, and complete Phase 2 FlaUI passes 35/35. Live replacement-file-manager/default-player acceptance remains owner-run.
- 2026-07-22: Following implementation and automated verification of ordinary-view disc actions, the approved toolbar layouts, shortcuts, and solution-wide button tooltips, source and installer metadata advanced to 2.1.0. The unsigned self-contained x64 installer was built as `artifacts/installer/MusicLibrarySetup-2.1.0.exe`; setup and application metadata report 2.1.0, `appsettings.json` is excluded, packaging checks pass 2/2, and SHA-256 is `252ED828D3834FD3B12069B44A400292B38127905ECA854E986AF7994526D99A`.
- 2026-07-22: The owner selected the original polished Record Archive icon for the application identity. Version 2.1.1 replaces the former third-party glyph with an editable SVG master, deterministic PNG/ten-frame ICO generator, explicit icon use by every WPF window, and the shared executable/installer/shortcut/uninstall icon path. The obsolete Material Design source and Apache attribution files were removed. Build is clean, complete non-UI passes 396/396, packaging checks pass 3/3, and the unsigned self-contained x64 installer is `artifacts/installer/MusicLibrarySetup-2.1.1.exe` with SHA-256 `EB50E8E3518FFC4305EE1BDF657B9AA0BDA834212E3C5C69EB8F7B2EE3359229`.
- 2026-07-22: The 2.1.1 live install exposed Explorer shortcut cache reuse: the installed executable had the correct icon, but its desktop shortcut retained the old image because `IconLocation` was implicit icon zero at the stable executable path. Version 2.1.2 installs a version-named ICO, explicitly assigns it to every installed shortcut and the uninstall entry, removes prior versioned icons, and cleans the two known obsolete third-party files. Packaging checks pass 3/3; the corrected unsigned x64 installer is `artifacts/installer/MusicLibrarySetup-2.1.2.exe` with SHA-256 `F89779BFDE863E6BABBBDCBA9F9F6B28762B66352FB6A6142CDF0B305FE735B5`.
- 2026-07-22: Owner acceptance exposed that Folder Tree `Ctrl+L` could leave a distant target offscreen, omit its category context, restore a former physical-file current cell, or place a final short group at the viewport bottom. Version 2.1.3 reuses measured previous-row anchoring, explicitly restores the requested first file/current cell after focus, and gives the final real row UI-only trailing scroll extent. Build passes with 0 warnings/errors, complete non-UI passes 397/397, complete Phase 2 FlaUI passes 37/37, and the strengthened final-group fixture passes after roughly 10,443 preceding rows. The unsigned self-contained x64 installer is `artifacts/installer/MusicLibrarySetup-2.1.3.exe`; application/setup metadata report 2.1.3, `appsettings.json` is excluded, packaging checks pass 3/3, and SHA-256 is `6CB7C820A607C6A135319671624137F7667FF3FAE53145ED1BD3AC96EB1A3B19`.

### Acceptance Correction — Stable `List files` Completion Across Tab Activation

Status: completed. The owner subsequently accepted the implemented Folder Tree, accessibility, external-action, notes, toolbar, shortcut, tooltip, navigation, installer, and live-filesystem behavior through the 2.1.4 follow-up cycle (2026-07-22).

Goal: preserve the already-correct Disc/root resolution while making a `List files` jump complete only after the target pane has survived tab activation and the exact first physical file/current cell plus its group context are stable in the viewport.

Non-goals: no change to root preference, disc/file resolution, grouping, physical inventory, filesystem access, or ordinary catalog selection.

Current problem: the 2.1.3 synthetic regressions navigate to the default `MUSIC` pane. Owner acceptance on Disc 52 correctly selected `LESS GOOD`, but the loaded Folder Tree control could switch its `DataContext` without another `Loaded` event and remain subscribed to the former pane's selection request. LESS GOOD therefore displayed/restored its rows while its pending target had no WPF listener. `MainWindowViewModel` also reported `Showing files...` immediately after queueing the request, so correct resolution was presented as completed placement.

Stages:

1. **Implementation — completion contract.** Make the pane ViewModel retain a versioned pending selection until the WPF pane reports stable success or a real positioning failure. Cancel an in-flight visual attempt on unload without discarding the request; restart it on the next load. Make the workspace await this completion before returning success.
2. **Implementation — stable WPF verification.** Have the grid manager verify the exact selected item/current cell, target visibility, and measured group position across two delayed `ContextIdle` dispatcher passes. Retry within the existing bound when WPF applies a late scroll or invalidates a virtualized row container; fail truthfully when the bound is exhausted.
3. **Test/verification.** Extend the UI fixture with target inventory in `LESS GOOD`, a saved non-zero pane offset, and enough rows to expose late restoration. Assert the final—not transient—viewport after an idle delay, exact first-file selection, category placement, and continued keyboard navigation. Run focused mechanics/ViewModel tests, build, complete non-UI, focused FlaUI, and complete Phase 2 FlaUI after the owner confirms the desktop is free.
4. **Documentation/release.** Refresh UI behavior, mechanics, progress, and handoff only after verification. Rebuild/reversion the installer only on explicit owner request; the existing 2.1.3 artifact remains an acceptance-failed build until then.

Risks and mitigations: dispatcher callbacks may outlive a pane or be superseded by another request, so completion is request-versioned and unload cancellation must not complete a newer request. The visual completion remains executable-owned WPF mechanics; ViewModels own only pending/result state and never reference WPF types.

Final User Test Instructions: from a catalog row whose preferred retained occurrence is in a non-default Folder Tree tab, press `Ctrl+L`. Confirm the correct tab opens, the requested disc/folder heading is at the top, the exact first physical file is selected, and Up/Down continues from it. Repeat after first scrolling that tab elsewhere, leaving/re-entering Folder Tree, and restarting the application. Confirm a positioning failure never says `Showing files...`. Post-completion user test: mandatory.

Execution note (2026-07-22): The missing behavior was the reusable loaded pane's `DataContext` transition, not Disc/root resolution. `FolderTreePane` now persists and unsubscribes the prior pane, subscribes/restores the newly active pane, and replays its retained pending selection. The workspace awaits request-versioned WPF completion; the grid verifies exact selection/current-cell and group placement across two delayed passes, retries transient virtualized-container invalidation, and reports a truthful failure when bounded positioning cannot complete. Verification passes: focused completion/mechanics 7/7, solution build 0 warnings/errors, complete non-UI 398/398, focused deep `LESS GOOD` regression 1/1, and complete Phase 2 FlaUI 38/38. The historical 2.1.3 installer predates this correction; version 2.1.4 is the first packaged artifact containing it.

Startup keyboard follow-up (2026-07-22): Folder Tree row navigation previously depended on focus reaching the pane/tab route, so restoring Folder Tree as the immediate startup view could leave Up/Down, Page Up/Page Down, Home/End inert. `MainWindow` now routes only those six keys from non-text window, navigation-tree, tab-strip, and command-chrome focus into the selected Folder Tree pane; Search and other text controls retain native navigation, and Left/Right remain owned by their controls. The exact launch-directly-into-Folder-Tree regression passes without any preparatory click. The two initially failing secondary-window tests were traced to immediate recursive desktop polling racing WPF window publication; adding a one-second automation grace period stabilizes detach and conversion preview without an application change. Final verification: solution build 0 warnings/errors, complete non-UI 399/399, focused command/event tests 2/2, focused secondary-window/keyboard FlaUI 4/4, and complete Phase 2 FlaUI 40/40 in 1 minute 40 seconds.

Release note (2026-07-22): Source and installer metadata advanced to 2.1.4 after the startup keyboard acceptance correction and clean 399/399 non-UI plus 40/40 Phase 2 FlaUI verification. The unsigned self-contained x64 installer is `artifacts/installer/MusicLibrarySetup-2.1.4.exe`; application/setup metadata report 2.1.4, `appsettings.json` is excluded, packaging checks pass 3/3, and SHA-256 is `A6A64D04F422B58AB91A33F7D2240A28EA741BB0EEFA4A1C4151410FCD2D71AA`.
