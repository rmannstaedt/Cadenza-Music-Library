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

* Active plan: `.agents/implementation-plans/active/2026-07-12-folder-tree-filesystem-integration.md` defines the staged Neoclassical Folder Tree, explicit disc scanning, normalized SQL storage, read-only editor disc paths, and previewed/journaled folder-name transformations. Stages 3A/3B and the Stage 4 preview are accepted; Stage 5 journaled execution is implemented and Stage 6 owner-controlled live testing is in progress after one successful forward rename.
* The rejected catalog-track/file association has been replaced throughout Application contracts, Windows scanning, SQL entities/reconciliation, native backup version 6, Folder Tree, and editor display. A recognized folder links by unique `DiscIndex`; every descendant FLAC belongs only to that disc occurrence and never to a catalog `Track`.
* Migration `ReplaceTrackLocationsWithDiscAudioFiles` clears only the rejected provisional observations, creates disc-owned `AudioFileLocations`, and preserves the catalog and configured roots. Integration coverage proves that correction and Disc 0907's seven catalog entries versus thirteen physical files.
* Folder Tree keeps the four reusable `CD-RIP`, `MUSIC`, `LESS GOOD`, and one-disc-per-identity `Unknown` panes, explicit selected/tab scanning, grouped virtualization, peer-window detach/reattach, independent pane state, and proactive background preparation. Physical rows show optional CD number, relative file path, and status; row double-click no longer opens a catalog editor.
* Refresh now distinguishes the absent `F:\MUSIC - LESS GOOD\NEOCLASSICAL` category folder from an unavailable `F:\MUSIC - LESS GOOD` storage location. The absent category scans successfully as empty without being created, and root-specific scan issues are no longer duplicated into `Unknown`.
* Folder Tree category order now matches the ordinary index: Disc IDs stay numeric ascending and relative-folder groups stay ordered beneath them. Header sorting for `CD track`, `File path`, or `Status` is routed through the pane ViewModel and cannot replace those leading group keys.
* The editor now lists all retained folder paths for its saved disc and has no track subpath, preference, conflict chooser, or physical-file implication. Editor open reads the shared snapshot only; the icon refresh remains the sole editor scan trigger.
* Corrected backup version 6 stores roots, disc folders, and disc-owned audio files. Incremental import applies the complete inventory once per participating disc in the catalog transaction; versions 3-5 supply an empty inventory for participating discs. Every import remains SQL-only.
* Stage 5 provides ready/blocked review with an explicit `Blocked because` explanation, direct `Perform rename` execution for the complete ready set, serialized whole-batch preflight, deterministic fail-fast same-parent rename, durable `AudioFolderOperations`/`AudioFolderOperationEntries`, verified transactional location reconciliation, startup recovery without rename replay, and reverse preview from verified completed journals. Stage 6 testing removed the redundant per-entry checkbox and second confirmation dialog, corrected the system-validation terminology, placed the complete guidance in the centered preview footer, and made multi-folder previews show every affected file grouped by source folder until a row selection filters the evidence. The unselected all-folder state now hides the per-folder detail form behind neutral guidance; a selected ready folder explicitly says all planning checks passed and execution is not yet performed, while a blocked folder shows its reason.
* Stage 5 tests use only disposable temporary roots and databases. They cover success, stale preview, introduced collision, actual open-handle failure, partial batch, fresh retry, interruption, recovery without replay, incomplete-journal blocking, reverse, SQL reconciliation, direct preview execution, command exception containment, startup recovery, and migration creation.
* Parenthetical Disc ID compatibility has been removed at the owner's request after all such folders were renamed. The parser, naming enum, Musical & Plays special case, planner compatibility fixture, and related docs now expose only leading and trailing-hash identities. A data-only migration removes obsolete reproducible SQL observations without filesystem access.
* Stage 6 manual testing exposed a misleading `Unknown` completion message: it showed the aggregate number of already-associated physical files scanned across the roots even when no catalog disc remained unknown. The pane now reports the remaining unknown catalog-disc count, with focused regression coverage for a nonzero physical scan yielding `0 catalog discs remain unknown`.
* Verification on 2026-07-15 is clean: isolated application build 0 warnings/errors; complete non-UI suite 338/338. The most recent complete Phase 2 FlaUI suite remains 29/29 and Phase 3 performance smoke suite 7/7. Structured code/architecture/UI review found and corrected async-command exception escape plus concurrent/incomplete-operation execution gaps. No Stage 5 test accesses the live `F:` roots.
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
* Persist filesystem roots, disc-folder occurrences, and disc-owned physical files in dedicated `AudioStorageRoots`, `DiscFolderLocations`, and `AudioFileLocations` SQL tables; do not add paths to `Disc`/`Track` domain entities or `TrackId` to a physical-file observation.
* Keep the editor's complete disc-folder list read-only and outside editable models, validation, saves, dirty-state detection, and unsaved-change prompts. Never show or infer a physical path for a catalog track.
* The editor's icon-only `Refresh filepaths` action reuses disc-scoped scan/reconciliation across configured roots. Several folder occurrences or physical files are normal, not preference/conflict states.
* Application initialization loads SQL filepath rows once into a shared session snapshot. Editor open reads that snapshot only—no repeated SQL and no filesystem probing; the refresh icon is the editor's sole scan trigger.
* The first Folder Tree slice is scoped to the `Music: Neoclassical` view list and the three exact `NEOCLASSICAL` roots under `CD-RIP`, `MUSIC`, and `MUSIC - LESS GOOD`, plus confirmed `Unknown`. Four tabs use one reusable pane type with independent state; double-click detaches a tab and dragging its peer window back to the strip reattaches it for side-by-side comparison.
* Keep detach/reattach as WPF window/visual mechanics coordinated by typed Presentation state. It must not trigger SQL/filesystem I/O or introduce a general docking dependency.
* Backup import updates a participating disc's complete SQL filepath inventory once when any of its catalog tracks is added/updated and never touches the audio filesystem. Versions 3-5 remain supported with explicit empty inventory; unaffected discs remain untouched.
* Do not apply the superseded ` -dddd[a]` migration manifest or script path; the approved folder convention is `<title> #dddd[a]` and migration is now selected and in-app.
* Keep ready/blocked preview review, explicit `Perform rename`, whole-batch revalidation, operation serialization, durable journaling, target verification, and fail-fast behavior inseparable. `Directory.Move` remains isolated in the Infrastructure adapter; Presentation must never call it.
* Recovery may finalize fingerprint-verified started work but must never start pending work or repeat a rename. An incomplete journal blocks further execution until recovery.

## Next Work

* Stop before Stage 6. Do not touch the live `F:` audio roots until the owner explicitly approves the one-folder forward/reverse pilot and confirms FreeFileSync is paused and the test folder is ready.
