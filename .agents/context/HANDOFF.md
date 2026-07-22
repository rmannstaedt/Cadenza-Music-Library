# Handoff

We are continuing work on `D:\Visual Studio\MusicLibrary`.

This file should stay short. It is for restart context that is not already captured in formal docs.

## Current State

* The Folder Tree filesystem integration plan is completed and archived at `.agents/implementation-plans/completed/2026-07-12-folder-tree-filesystem-integration.md`. Its ordered follow-up plan remains active at `.agents/implementation-plans/active/2026-07-15-music-filesystem-and-accessibility-follow-up.md` only for owner-run live acceptance. All five implementation items and automated gates are complete.
* The durable architecture and ownership map live in `.agents/context/architecture.md`.
* Durable decisions live in `.agents/context/decisions.md`.
* Stable behaviour requirements live in `docs/business-rules.md`, `docs/ui-behaviour.md`, and `docs/quality-requirements.md`.
* The completed post-1.0 plans have been folded into durable docs and removed.
* User-deleted legacy screenshot assets are intentionally gone.
* Current source and installer metadata version is 2.1.2. The unsigned self-contained x64 installer is `artifacts/installer/MusicLibrarySetup-2.1.2.exe`; setup and published-application metadata report 2.1.2, `appsettings.json` is excluded, packaging checks pass 3/3, and its SHA-256 is `F89779BFDE863E6BABBBDCBA9F9F6B28762B66352FB6A6142CDF0B305FE735B5`.
* Quick Reference is a modeless single-instance WPF window; keyboard shortcuts are its first section.
* The Disc ID workflow introduced in 1.4.0 remains unchanged in 2.1.2: `Edit disc ID` is required before Disc index can be changed, saved tracks move through the atomic selection batch, empty source discs are deleted, partial-move sources are preserved, and deleting all remaining tracks still removes the empty disc after confirmation.
* Version 2.1.1 replaces the former third-party archive glyph with the owner's selected original petrol-teal, ivory, and amber Record Archive icon. `Assets/Icons/MusicLibrary.svg` is the editable master; `scripts/Build-MusicLibraryIcon.ps1` deterministically writes a PNG preview and ten-frame 16-256px ICO shared by the executable, every WPF window, installed shortcuts, uninstall entry, and setup program. The obsolete Material Design source and Apache notice/license were removed.
* Version 2.1.2 corrects Windows shortcut cache reuse exposed by the 2.1.1 live install. The installer now deploys `MusicLibrary-{version}.ico`, gives all three installed shortcuts and the uninstall entry that explicit icon path, deletes prior version-named icons before upgrade, and removes only the two known obsolete third-party notice/license files left by 2.1.1 upgrades.
* The approved audio-folder convention is now `<title> #dddd[a]`, with four zero-padded digits and an optional lowercase segment suffix. Legacy leading `dddd[a] <title>` names and new names may coexist indefinitely.
* Folder Tree and SQL use a disc-owned physical inventory. A recognized folder associates through unique `DiscIndex`; every descendant FLAC belongs only to that disc occurrence and never stores or infers a catalog `TrackId`.
* An optional leading filename number is display/order metadata only. Unnumbered files, duplicate physical numbers, several files for one catalog work, split suffix folders, staging overlap, and several folder occurrences per disc are normal rather than conflict states.
* SQL uses dedicated `AudioStorageRoots`, one-to-many `DiscFolderLocations`, and disc-owned `AudioFileLocations`. SQL paths are last-known observations; the filesystem remains authoritative for current existence.
* Migration `RenameDiscFileLocationsToDiscFolderLocations` renames the current table, EF entity, and audio-file foreign key without recreating tables or losing observations. Historical migrations and corrected version-6 JSON retain the former names where compatibility requires them.
* The detached editor shows every retained absolute folder path for its saved disc in one read-only `File locations` section. It has no track subpath, preferred file, conflict chooser, or physical path for the selected catalog track, and filepath state never affects save/dirty state.
* The icon-only `Refresh filepaths` button reruns the shared disc-scoped scan across configured roots. Opening Folder Tree or an editor performs no scan.
* Application startup loads SQL filepath rows into one shared session snapshot used by Folder Tree and the editor. Opening or switching the editor performs no filepath SQL query and no filesystem access; it must not verify existence, update timestamps, or scan. Only the explicit refresh icon may initiate an editor scan.
* Folder Tree is a `folder tree` leaf immediately after `index` in every canonical genre. `AudioGenreStorageCatalog` defines all 18 scopes and 54 seeded physical roots; every genre has `CD-RIP`, `MUSIC`, `LESS GOOD`, and its own `Unknown`, with independent selected-tab and column-width state.
* Folder Tree tabs have EmEditor-style tear-off behavior: double-click detaches a tab to a peer non-modal window; dragging that window onto the main tab strip reattaches the same pane, and closing a detached pane also reattaches it. Multiple tabs may be detached for comparison. Provide explicit accessible Detach/Reattach commands; no filesystem/SQL work occurs from window mechanics.
* Corrected native backup version 6 includes roots, disc-folder observations, and disc-owned audio files. Incremental import applies the complete inventory once per disc participating through an added/updated catalog track; versions 3-5 supply empty inventory for participating discs and unaffected discs remain untouched.
* Backup replacement and incremental import are strictly SQL-only. They never enumerate, verify, move, rename, create, overwrite, or delete actual audio folders/files.
* Stage 1 added persistence-independent contracts and an anchored lossless parser/formatter under `Application/Filesystem/`, with 28 focused fixtures/tests. The superseded ` -dddd[a]` PowerShell utility now blocks `Apply` and `Rollback` immediately. Full build and all 273 non-UI tests passed on 2026-07-13.
* Corrective migration `ReplaceTrackLocationsWithDiscAudioFiles` clears only the rejected provisional observations, creates disc-owned `AudioFileLocations`, and preserves the catalog, configured roots, and all on-disk files. Do not delete the whole database.
* Folder Tree projects physical files without catalog-track editor routing. `Unknown` contains one selected-genre catalog disc per unscanned identity. The shared snapshot, selected-genre proactive background preparation, grouped virtualization, explicit cancellable refresh, and tab detach/reattach remain intact.
* The configured `F:\MUSIC - LESS GOOD\NEOCLASSICAL` category folder is currently absent while `F:\MUSIC - LESS GOOD` is reachable. Explicit refresh correctly treats that as an empty successful category without creating it. Genuine root scan issues remain on their affected physical tab and are not copied into `Unknown`.
* Folder Tree always sorts disc categories by numeric Disc ID and folder groups by relative path. Visible-column header sorting is handled through `FolderTreePaneViewModel`, so it sorts within those stable groups rather than allowing WPF to replace the category ordering. Because WPF group headers otherwise retain source-arrival order, `SetRows` preorders the bulk source and the regression test asserts the actual `RowsView.Groups` sequence.
* Conversion commands inspect selected recognized folders and aggregate repeated physical rows by unique folder. `AudioFolderTransformationPlanner` is pure and `WindowsAudioFolderTransformationInspector` is read-only. Plans show ready/blocked entries with a labeled reason for blocked entries, source/target paths, suffix-aware Disc ID, catalog/root identity, fingerprint, and path lengths. The preview begins unselected and shows every affected file grouped beneath its Disc ID/source folder; its per-folder detail form is hidden behind neutral guidance until a folder is selected. Selecting a ready folder explicitly reports passed planning checks and not-yet-performed execution, selecting a blocked folder shows its reason, and clicking the selected folder again restores the complete grouped list.
* Stage 4 fails closed on ineligible SQL status, ambiguous/mismatched identity, changed FLAC inventory, target collision, reparse point, nested selections, root escape, invalid component, and over-limit path. Only leading and trailing-hash folder identities are recognized; parenthetical numbers are ordinary title text.
* Stage 5 uses ready/blocked preview evidence plus direct `Perform rename` execution for every ready entry. Stage 6 testing removed the redundant per-entry checkbox and second confirmation dialog, corrected the terminology, and moved the full revalidation/fail-fast/journal/FreeFileSync guidance into the centered preview footer. `AudioFolderTransformationExecutionService` serializes whole-batch revalidation and fail-fast execution; `WindowsAudioFolderMutationAdapter` alone performs same-parent `Directory.Move`; `AudioFolderOperationRepository` writes the durable operation/entry journal and transactionally reconciles verified SQL paths.
* Startup recovery inspects incomplete journal entries and actual source/target fingerprints. It may finalize a rename that verifiably completed, never starts/repeats a rename, and blocks new execution until incomplete work has been recovered. Reverse preview is available only from a fully verified completed journal and passes through the same preview review and explicit execution gates.
* All Stage 5 automated filesystem tests use disposable temporary roots; no test reads, writes, or renames beneath the live `F:` audio roots.
* The owner confirmed the former parenthetical identity form no longer exists. Its parser branch, enum value, Musical & Plays root exception, formatter/planner compatibility path, and tests were removed. Migration `RemoveLegacyParentheticalAudioFolderLocations` deletes only obsolete reproducible SQL location observations and never touches disk.
* Stage 6 manual testing corrected the `Unknown` completion message: it now reports remaining unknown catalog discs rather than the aggregate already-associated physical-file scan count.
* Text size persists one additive `-2` through `+4` offset and atomically replaces the runtime semantic-resource dictionary so every open application surface updates live; fixed glyphs remain fixed. Standard resizable windows use the executable-owned `WindowResizeHitTarget` to extend native edge/corner acquisition inward without replacing Windows chrome. `Open folder` shell-opens one retained disc folder or a retained physical file's containing folder through Windows; exact highlighting is not promised. Folder Tree `Play` remains independent and shell-opens the exact selected physical FLAC with the Windows default `.flac` application. Music Library stores neither executable and reports only the handoff. No exception means Windows accepted shell-open even when it reuses an existing application and returns no new process wrapper; direct launches remain strict.
* Ordinary catalog views provide `Play disc`, `List files`, and `Open folder` for exactly one eligible selected disc. Resolution uses the shared SQL snapshot only and prefers `MUSIC`, then `LESS GOOD`, then `CD-RIP`; `Play disc` and `List files` use the exact same first eligible FLAC/occurrence without claiming that it maps to the selected catalog work. Toolbars use the approved left/right alignment, main-window shortcuts are `Ctrl+P`, `Ctrl+L`, and `Ctrl+O`, and every WPF button has an explanatory tooltip with shortcuts only where implemented.
* Acceptance-correction verification on 2026-07-20 is clean: solution build 0 warnings/errors, complete non-UI 375/375, targeted typography/player FlaUI 2/2, and complete Phase 2 FlaUI 35/35. The live test caught and fixed the prior `PropertyChanged("SetOffset")` defect; `TextSizeSettingsViewModel` now publishes `Offset` explicitly.
* The 2026-07-22 resize/shell-handoff/file-manager correction is implemented. Generic file-manager reveal opens a disc folder or a physical FLAC's containing folder; Play remains independent and passes the exact selected FLAC to Windows. Focused file-manager/player/UI mechanics tests pass 26/26, solution build has 0 warnings/errors, complete non-UI passes 388/388, and complete Phase 2 FlaUI passes 35/35. Live resize/file-manager/player acceptance remains owner-run.
* Managed notes use a complete read-only preview and explicit `Write notes`. `MusicLibrary Notes.md` has a versioned managed marker; unmanaged collisions are blocked, prior evidence is revalidated, writes use same-directory atomic publication, and partial batches stop/report truthfully. The generated catalog sections explicitly deny any physical-file mapping.
* Verification on 2026-07-16 is clean: solution build 0 warnings/errors; non-UI 371/371; Phase 2 FlaUI 34/34; Phase 3 performance 7/7. Architecture/code/UI review corrections are included. No automated test accessed live `F:` roots and no test/build processes remained.
* `F:\MUSIC`, `F:\MUSIC - LESS GOOD`, and processed `F:\CD-RIP` are in scope; `F:\CD-RIP\-incoming-` is always excluded. Multiple locations per DiscIndex are valid for staging overlap and split discs.
* The superseded `.agents/implementation-plans/superseded/2026-07-11-audio-folder-naming-migration.md` and its manifest target the abandoned ` -dddd[a]` convention. They have not been applied and must not be used for mutation.

## Before Editing

Follow `AGENTS.md` for the read-first set and task-specific docs. Read `.agents/standards/ui-mechanics.md` before touching result-grid, navigation, typed-jump, keyboard routing, scrolling, column rebuilding, or column-width persistence.

## Current Watch Items

* Preserve MVVM and Clean/Layered Architecture boundaries.
* Keep repositories persistence-focused and keep browse-view projection rules out of Infrastructure.
* Keep WPF code-behind limited to WPF mechanics.
* Treat `Disc.Id`, `Disc.DiscIndex`, `Track.TrackIndex`, native backup identities, and view/category names as sharp-edged persistence/state concerns.
* Use focused review for the area touched by the next feature or bug fix.
* Do not move the active follow-up plan to `completed` until the owner accepts representative real file-manager/default-player behavior, the new catalog toolbar/shortcut/tooltip pass, and one single-folder managed-notes pilot. Confirm separately that `Open folder` opens the containing folder and Folder Tree `Play` hands the exact selected FLAC to the music player. The player pilot should include one ordinary FLAC path and one path previously troublesome in Resonic; a Windows handoff is not proof of playback inside the external player. Multi-folder notes should follow only after the single-folder pilot.

## Verification Reminder

After meaningful code changes, run:

```powershell
dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false
```

For the complete non-UI suite, prefer:

```powershell
dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false
```

Warn the project owner and wait until the computer is free before running `Phase2WpfUiAutomationTests`, `Phase3PerformanceSmokeTests`, or any unfiltered command that includes either FlaUI collection.

Current feature verification: focused catalog-action/WPF mechanics 58/58, solution build 0 warnings/errors, complete non-UI 395/395, and complete Phase 2 FlaUI 35/35. The first UI run caught stale screen-reader names for `List files` and `Open folder`; they now match the visible labels. No build/test process remained after the successful rerun.

Documentation-only changes do not require a build unless source or project files changed.
