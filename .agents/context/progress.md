# Progress

This file is only for compact current status. Durable architecture, behaviour, and decisions belong in:

* `.agents/context/architecture.md`
* `.agents/context/decisions.md`
* `.agents/standards/`
* `docs/PROJECT_GUIDE.md`
* `docs/business-rules.md`
* `docs/ui-behaviour.md`
* `docs/quality-requirements.md`

## Current Status

* Active plan: `.agents/implementation-plans/active/2026-07-12-folder-tree-filesystem-integration.md` defines a staged MusicLibrary filesystem view, selected scanning, normalized SQL storage of disc/track locations, read-only editor path display, and previewed/journaled folder-name transformations. Stages 1-2 are complete; Stage 3 is implemented and paused at its owner-approved UI/manual acceptance gate before mutation work.
* Stage 3 adds the stable Neoclassical `folder tree` view, four reusable root/Unknown panes, independent pane state, explicit selected/current-tab scanning, peer-window detach/reattach, occurrence-aware editor routing, read-only snapshot-backed editor paths, conflict/preference handling, and cross-window snapshot refresh. The build is clean, 48 focused tests, 299 headless tests, and all 33 FlaUI tests pass. Automation found and verified the fix for a selected-tab detach crash; manual interaction acceptance remains pending.
* Stage 2 added the three exact seeded Neoclassical roots, normalized disc/track location tables and migration, read-only selected/root scanning and reconciliation, a shared startup SQL snapshot, stale invalidation for catalog renumber/move/delete, and native backup version 6 with SQL-only current/legacy replacement and atomic incremental filepath semantics. Build is clean, all 295 non-UI tests pass, and a live selected scan of DiscIndex `0006` track `01` made no filesystem change.
* The completed post-1.0 feature and refactor plans have been folded into durable project documentation and removed from active documentation.
* Local reusable AI workflows are stored in `.agents/skills/`.
* The WPF result grid, navigation tree, typed jump, column persistence, progressive loading, detached editor, selection edit, delete workflows, SQL setup, native backup/import, and legacy CSV replacement import are implemented and documented in the formal docs listed above.
* Explicit EF retry paths use fresh contexts, overlapping single-row editor loads are generation-protected, the migration chain has isolated integration coverage, and installer publishing is pinned to `win-x64`.
* Every editable editor dropdown now provides independent substring-filtered suggestions without forcing known values over free-form user input.
* Current version 1.4.0 includes the modeless Quick Reference window, startup-ready main-window shortcuts, editor save/close shortcuts, corrected dropdown Enter/Tab acceptance, first-match typed jump, natural numeric title sorting, and focus-safe browsing beside the detached editor.
* Version 1.4.0 makes Disc index editing an explicit, independent `Edit disc ID` action. A changed ID moves the saved track or selection through the atomic selection batch and deletes source discs left empty by that move; direct disc deletion is absent from the editor, and deleting every remaining track continues to delete the empty disc through the confirmed track-delete operation.
* The `win-x64` installer is built at `artifacts/installer/MusicLibrarySetup-1.4.0.exe`.

## Watch Items

* Keep `MainWindow.xaml.cs` limited to WPF mechanics.
* Keep `DiscEditorWorkspaceViewModel` focused on editor presentation orchestration; extract only when new behaviour creates a clearer collaborator boundary.
* Keep `LibraryViewProjector` as the owner of browse-view projection rules; consider focused extraction only if unrelated rule clusters keep accumulating.
* Keep live search semantics above repositories unless a deliberate SQL-side search design is introduced.
* Treat view/category names as persisted UI keys.
* Persist filesystem roots and one-to-many disc/track locations in dedicated SQL tables; do not add single path columns to `Disc` or `Track` domain entities.
* Keep the editor's single `Disc filepath` and relative `Track subpath` pair read-only and outside editable models, validation, saves, dirty-state detection, and unsaved-change prompts; alternate locations belong in Folder Tree.
* The editor's icon-only `Refresh filepaths` action reuses Folder Tree scan/reconciliation and updates the SQL preferred pair. Several verified files are always marked as a conflict; an existing preference or confirmed root precedence selects the display, with explicit choice only for equal-precedence ambiguity.
* Application initialization loads SQL filepath rows once into a shared session snapshot. Editor open reads that snapshot only—no repeated SQL and no filesystem probing; the refresh icon is the editor's sole scan trigger.
* The first Folder Tree slice is scoped to the `Music: Neoclassical` view list and the three exact `NEOCLASSICAL` roots under `CD-RIP`, `MUSIC`, and `MUSIC - LESS GOOD`, plus confirmed `Unknown`. Four tabs use one reusable pane type with independent state; double-click detaches a tab and dragging its peer window back to the strip reattaches it for side-by-side comparison.
* Keep detach/reattach as WPF window/visual mechanics coordinated by typed Presentation state. It must not trigger SQL/filesystem I/O or introduce a general docking dependency.
* Backup import updates SQL filepath state atomically with every added/updated track and never touches the audio filesystem. Version 5 and older backups remain supported and treat their absent filepath payload as an explicit empty value; skipped tracks remain untouched.
* Do not apply the superseded ` -dddd[a]` migration manifest or script path; the approved folder convention is `<title> #dddd[a]` and migration is now selected and in-app.

## Next Work

* Manually accept Stage 3 scanning, double-click detach/drag reattach across available monitor/DPI arrangements, editor refresh, and shutdown behavior.
* Keep all current interaction read-only; Stage 4 mutation planning follows only after Folder Tree scanning is manually accepted.
