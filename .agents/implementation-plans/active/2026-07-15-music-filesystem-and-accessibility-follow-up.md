# Music Filesystem And Accessibility Follow-Up

**Status:** Active — implementation not started  
**Created:** 2026-07-15  
**Last updated:** 2026-07-15  
**Owner/context:** MusicLibrary 2.0.0 follow-up to the accepted Neoclassical Folder Tree pilot

## Goal

Complete the five outstanding product items in the approved order:

1. make Folder Tree available for every catalog genre;
2. add an application-wide additive text-size setting;
3. open retained folders and physical files in Windows Explorer;
4. invoke the configured Resonic Player for explicit physical-file or disc-folder playback;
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
- Explorer, Resonic, and note writing are explicit user actions. They may inspect the selected target at invocation time.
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
- Do not launch Explorer or Resonic automatically from selection changes, refresh, startup, or editor open.
- Do not make Resonic the application's embedded player or take ownership of playback state.
- Do not invoke FreeFileSync.
- Do not write note files during catalog save, backup import, scan, or folder rename.
- Do not treat generated note files as audio files or include them in FLAC inventory fingerprints.
- Do not touch live audio paths during implementation or automated verification without a separate explicit owner instruction.

## Current State And Evidence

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
- A user can configure the Resonic beta executable and explicitly play a selected physical FLAC or open a selected disc-folder occurrence in Resonic, subject to the player's verified command-line behavior.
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
- selected location/file intent for Explorer, Resonic, and note previews.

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
- Resonic configuration is per-user workstation state and is not included in library backup.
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
- Explorer and Resonic accept paths differently; quoting and Unicode must be verified with spaces, `&`, apostrophes, and non-ASCII names.
- The Resonic beta command-line contract may differ by build. The implementation must characterize the installed version rather than assume a syntax.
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

### DG-6 — Resonic Executable And Disc Invocation

Verify the installed beta executable path and supported arguments for a file and a directory.

**Recommendation:** add `Select Resonic Player...` to Settings, persist the executable path per user, and use an injected launcher. Support physical-file playback first. Enable disc-folder invocation only after the installed beta is proven to accept a folder (or another documented safe disc target). Do not expose a catalog-track play command.

### DG-7 — Managed Notes Contract

Confirm output filename, format, included catalog fields, and replacement policy.

**Recommendation:** use `MusicLibrary Notes.md`, UTF-8, a visible managed-file marker and format version, followed by disc title/Disc ID, disc notes, and catalog track sections in `TrackIndex` order. Track sections are labeled catalog entries and are not paired with FLAC files. Preview every target and full output. Block a same-named file without the managed marker; revalidate an existing managed file's hash before atomic replacement. Write only to explicitly selected folder occurrences.

## Stages

### 0. Characterize Baseline And Close Blocking Decisions

**Status:** Pending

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

**User action:** Approve the exact genre-folder mapping and the unresolved UI/external-tool/note contract decisions. The plan-runner must pause rather than guess.

### 1. Generalize Folder Tree To Every Genre

**Status:** Pending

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

**User action:** Manually inspect Folder Tree in representative classical and modern genres and approve Stage 1 before text-scaling work begins.

### 2. Add Application-Wide Additive Text Scaling

**Status:** Pending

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

**User action:** Approve the offset range, button behavior, and representative layouts before Explorer work begins.

### 3. Open Retained Locations In Explorer

**Status:** Pending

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

**User action:** Manually reveal one folder, one FLAC, one stale/missing path, and one editor location on disposable or approved data.

### 4. Invoke Resonic Player

**Status:** Pending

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

**User action:** Confirm the actual installed Resonic beta executable and manually accept physical-file playback plus any verified disc-folder behavior.

### 5. Write Managed Disc And Catalog-Track Notes Beside Audio

**Status:** Pending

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

**User action:** Review generated content, then explicitly authorize a single-folder live pilot before any multi-folder live write.

### 6. Cross-Feature Verification, Documentation, And Release Readiness

**Status:** Pending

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

Post-completion user test: mandatory.

## Final User Test Instructions

### Prerequisites

- Use a disposable/test database for import and compatibility checks.
- Keep automated filesystem tests on temporary roots.
- Before any live write/launch pilot, select a small representative set and ensure FreeFileSync or other folder-changing tools are paused where relevant.
- Configure the actual Resonic beta executable only during Stage 4 acceptance.

### Required Actions

1. Open `folder tree` in every genre and confirm it appears immediately after `index`, shows the correct category/root scope, and never mixes discs or Unknown entries from another genre.
2. Verify representative classical and modern genres across `CD-RIP`, `MUSIC`, `LESS GOOD`, and `Unknown`, including one absent category directory and one intentionally unavailable storage location.
3. Detach panes from two different genre workspaces, compare them side by side, switch the main window between genres, and confirm pane identity/state never changes scope or triggers unexpected scanning.
4. Restart with a non-Neoclassical Folder Tree selected and confirm startup remains responsive, last-known SQL rows appear truthfully, and repeated view/tab switching is immediate.
5. Set text size to `-2`, `0`, `+1`, and the maximum value. Inspect main browsing, all Folder Tree rows/toolbars/tabs, detached panes, editor fields/notes/buttons, transformation preview, Quick Reference, and Database Setup. Confirm relative hierarchy remains meaningful, buttons grow with text, glyphs do not change, and no text clips at representative Windows scaling.
6. Restart and confirm the chosen text offset persists while native library export/import remains unaffected.
7. From Folder Tree, reveal one physical FLAC and one disc-only folder in Explorer. From the editor, reveal each of two retained folder occurrences independently. Confirm unknown is disabled and a stale/missing target gives a truthful error without changing SQL.
8. Configure Resonic and play one selected physical FLAC containing spaces and Unicode. Confirm merely selecting rows or opening an editor never launches the player. If disc-folder invocation was implemented, verify it separately from each retained occurrence.
9. Confirm no command claims to play the selected catalog track unless a physical FLAC row itself is selected.
10. Preview a notes document for a disc whose one catalog work spans several FLAC files. Confirm the document lists catalog notes without pairing them to the files.
11. Preview one new managed note file, one existing managed replacement, and one non-managed filename collision. Confirm paths, content, and ready/blocked reasons are explicit.
12. Perform an approved single-folder note write, open the resulting UTF-8 document, and confirm its content and Markdown render sensibly in the preferred editor. Modify the file after a later preview and confirm execution blocks on changed evidence rather than overwriting it.
13. Preview and perform a small approved multi-folder note batch; confirm each outcome is reported separately and no FLAC, structural folder, SQL catalog row, or backup file is changed.
14. Run forward/reverse folder-name preview after a managed note file exists and confirm FLAC inventory safety checks and conversion behavior remain correct.
15. In disposable databases, replace/import an older corrected version-6 backup and confirm all canonical genre roots remain available afterward while the catalog import remains SQL-only.
16. Build/package when release handoff requests it, install 2.0.0 on a test machine, confirm About reports 2.0.0, and verify update checking compares against `v2.0.0` correctly.

## Completion Log

- 2026-07-15: Plan created after the owner identified five deferred items that were not part of the completed Neoclassical pilot. The owner approved their order: all-genre Folder Tree, additive text scaling, Explorer, Resonic, then managed note files.
- 2026-07-15: Version source and installer metadata were bumped from 1.4.0 to 2.0.0 separately from this future implementation scope.
