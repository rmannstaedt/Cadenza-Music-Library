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

* The completed plan `.agents/implementation-plans/completed/2026-07-12-folder-tree-filesystem-integration.md` delivered the Neoclassical Folder Tree, explicit disc scanning, normalized SQL storage, read-only editor disc paths, and previewed/journaled folder-name transformations. The owner accepted the complete live forward/reverse/forward pilot, representative playback, and FreeFileSync verification on 2026-07-15. The ordered follow-up plan is active at `.agents/implementation-plans/active/2026-07-15-music-filesystem-and-accessibility-follow-up.md`.
* The rejected catalog-track/file association has been replaced throughout Application contracts, Windows scanning, SQL entities/reconciliation, native backup version 6, Folder Tree, and editor display. A recognized folder links by unique `DiscIndex`; every descendant FLAC belongs only to that disc occurrence and never to a catalog `Track`.
* Migration `ReplaceTrackLocationsWithDiscAudioFiles` clears only the rejected provisional observations, creates disc-owned `AudioFileLocations`, and preserves the catalog and configured roots. Integration coverage proves that correction and Disc 0907's seven catalog entries versus thirteen physical files.
* Folder Tree keeps the four reusable `CD-RIP`, `MUSIC`, `LESS GOOD`, and one-disc-per-identity `Unknown` panes, explicit selected/tab scanning, grouped virtualization, peer-window detach/reattach, independent pane state, and proactive background preparation. Physical rows show optional CD number, relative file path, and status; row double-click no longer opens a catalog editor.
* Every canonical genre now exposes the same Folder Tree workspace. Local settings provide live additive text scaling (`-2` through `+4`) and optional Resonic executable configuration. Explicit Explorer and Resonic commands operate only on retained physical selections; they never run on open or selection alone.
* `MusicLibrary Notes.md` uses a complete read-only preview plus explicit atomic write. The renderer includes disc/catalog notes while denying any catalog-entry/physical-file mapping; unmanaged collisions, changed evidence, and missing folders block safely, and partial batches stop/report truthfully.
* Refresh now distinguishes the absent `F:\MUSIC - LESS GOOD\NEOCLASSICAL` category folder from an unavailable `F:\MUSIC - LESS GOOD` storage location. The absent category scans successfully as empty without being created, and root-specific scan issues are no longer duplicated into `Unknown`.
* Folder Tree category order now matches the ordinary index: Disc IDs stay numeric ascending and relative-folder groups stay ordered beneath them. Header sorting for `CD track`, `File path`, or `Status` is routed through the pane ViewModel and cannot replace those leading group keys.
* The editor now lists all retained folder paths for its saved disc and has no track subpath, preference, conflict chooser, or physical-file implication. Editor open reads the shared snapshot only; the icon refresh remains the sole editor scan trigger.
* Corrected backup version 6 stores roots, disc folders, and disc-owned audio files. Incremental import applies the complete inventory once per participating disc in the catalog transaction; versions 3-5 supply an empty inventory for participating discs. Every import remains SQL-only.
* Stage 5 provides ready/blocked review with an explicit `Blocked because` explanation, direct `Perform rename` execution for the complete ready set, serialized whole-batch preflight, deterministic fail-fast same-parent rename, durable `AudioFolderOperations`/`AudioFolderOperationEntries`, verified transactional location reconciliation, startup recovery without rename replay, and reverse preview from verified completed journals. Stage 6 testing removed the redundant per-entry checkbox and second confirmation dialog, corrected the system-validation terminology, placed the complete guidance in the centered preview footer, and made multi-folder previews show every affected file grouped by source folder until a row selection filters the evidence. The unselected all-folder state now hides the per-folder detail form behind neutral guidance; a selected ready folder explicitly says all planning checks passed and execution is not yet performed, while a blocked folder shows its reason.
* Stage 5 tests use only disposable temporary roots and databases. They cover success, stale preview, introduced collision, actual open-handle failure, partial batch, fresh retry, interruption, recovery without replay, incomplete-journal blocking, reverse, SQL reconciliation, direct preview execution, command exception containment, startup recovery, and migration creation.
* Parenthetical Disc ID compatibility has been removed at the owner's request after all such folders were renamed. The parser, naming enum, Musical & Plays special case, planner compatibility fixture, and related docs now expose only leading and trailing-hash identities. A data-only migration removes obsolete reproducible SQL observations without filesystem access.
* Stage 6 manual testing exposed a misleading `Unknown` completion message: it showed the aggregate number of already-associated physical files scanned across the roots even when no catalog disc remained unknown. The pane now reports the remaining unknown catalog-disc count, with focused regression coverage for a nonzero physical scan yielding `0 catalog discs remain unknown`.
* Verification on 2026-07-16 is clean: solution build 0 warnings/errors; complete non-UI suite 371/371; complete Phase 2 FlaUI suite 34/34; Phase 3 performance smoke suite 7/7. Structured architecture/code/UI review found no boundary drift and corrected notes-preview exception containment plus streamed existing-file inspection. No automated filesystem test accesses the live `F:` roots.
* The completed post-1.0 feature and refactor plans have been folded into durable project documentation and removed from active documentation.
* Local reusable AI workflows are stored in `.agents/skills/`.
* The WPF result grid, navigation tree, typed jump, column persistence, progressive loading, detached editor, selection edit, delete workflows, SQL setup, native backup/import, and legacy CSV replacement import are implemented and documented in the formal docs listed above.
* Explicit EF retry paths use fresh contexts, overlapping single-row editor loads are generation-protected, the migration chain has isolated integration coverage, and installer publishing is pinned to `win-x64`.
* Every editable editor dropdown now provides independent substring-filtered suggestions without forcing known values over free-form user input.
* Current source and installer metadata version 2.0.0 includes the modeless Quick Reference window, startup-ready main-window shortcuts, editor save/close shortcuts, corrected dropdown Enter/Tab acceptance, first-match typed jump, natural numeric title sorting, and focus-safe browsing beside the detached editor.
* The Disc index behavior introduced in 1.4.0 remains unchanged in 2.0.0: `Edit disc ID` is an explicit independent action, changed IDs use the atomic selection move, empty source discs are removed, direct disc deletion is absent from the editor, and deleting every remaining track continues to remove the empty disc through the confirmed track-delete operation.
* Installer source now targets `MusicLibrarySetup-2.0.0.exe`. The last already-built artifact remains `artifacts/installer/MusicLibrarySetup-1.4.0.exe` until packaging is run again.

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
* Folder Tree is implemented for all 18 canonical genres, each with seeded `CD-RIP`, `MUSIC`, and `LESS GOOD` roots plus genre-specific `Unknown`. Each genre retains independent pane/column state while using the same projection, refresh, sorting, detach/reattach, conversion, Explorer, Resonic, and managed-notes behavior.
* Keep detach/reattach as WPF window/visual mechanics coordinated by typed Presentation state. It must not trigger SQL/filesystem I/O or introduce a general docking dependency.
* Backup import updates a participating disc's complete SQL filepath inventory once when any of its catalog tracks is added/updated and never touches the audio filesystem. Versions 3-5 remain supported with explicit empty inventory; unaffected discs remain untouched.
* Do not apply the superseded ` -dddd[a]` migration manifest or script path; the approved folder convention is `<title> #dddd[a]` and migration is now selected and in-app.
* Keep ready/blocked preview review, explicit `Perform rename`, whole-batch revalidation, operation serialization, durable journaling, target verification, and fail-fast behavior inseparable. `Directory.Move` remains isolated in the Infrastructure adapter; Presentation must never call it.
* Recovery may finalize fingerprint-verified started work but must never start pending work or repeat a rename. An incomplete journal blocks further execution until recovery.

## Next Work

* The active ordered follow-up plan has implemented Folder Tree for every genre, application-wide additive text scaling, explicit Explorer opening, configured Resonic physical-file playback, and previewed/atomic managed notes. Only owner-run live acceptance remains: representative Explorer targets, the real Resonic beta, and one reviewed single-folder managed-notes write.
* Folder transformations remain explicit owner-controlled operations. Codex must not scan, rename, or otherwise touch live `F:` audio paths unless the owner specifically requests that operation and confirms external tools are ready.
