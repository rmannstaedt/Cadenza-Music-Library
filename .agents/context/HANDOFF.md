# Handoff

We are continuing work on `D:\Visual Studio\MusicLibrary`.

This file should stay short. It is for restart context that is not already captured in formal docs.

## Current State

* Active plan: `.agents/implementation-plans/active/2026-07-12-folder-tree-filesystem-integration.md`; Stages 1-2 are complete and Stage 3 is implemented but paused for owner-approved FlaUI/manual acceptance before Stage 4 mutation planning.
* The durable architecture and ownership map live in `.agents/context/architecture.md`.
* Durable decisions live in `.agents/context/decisions.md`.
* Stable behaviour requirements live in `docs/business-rules.md`, `docs/ui-behaviour.md`, and `docs/quality-requirements.md`.
* The completed post-1.0 plans have been folded into durable docs and removed.
* User-deleted legacy screenshot assets are intentionally gone.
* Version 1.4.0 is implemented, manually accepted for Disc ID moves and empty-source cleanup, and packaged as `artifacts/installer/MusicLibrarySetup-1.4.0.exe`.
* Quick Reference is a modeless single-instance WPF window; keyboard shortcuts are its first section.
* Version 1.4.0 requires `Edit disc ID` before Disc index can be changed and routes saved tracks through the atomic selection move. That transaction deletes source discs left without tracks while preserving partial-move sources. The permission remains independent from `Edit disc`; direct delete-disc is absent, while deleting all remaining tracks still removes the empty disc after confirmation.
* The approved audio-folder convention is now `<title> #dddd[a]`, with four zero-padded digits and an optional lowercase segment suffix. Legacy leading `dddd[a] <title>` names and new names may coexist indefinitely.
* The planned `Folder Tree` view will show known disc/track paths, place missing associations under `unknown` within their genre, scan selected catalog rows, and preview/journal selected forward or reverse folder-token transformations.
* User explicitly requires disc and track filepaths to be captured in SQL. The active plan therefore uses dedicated one-to-many storage-root, disc-location, and track-location tables rather than AppData or single path columns on `Disc`/`Track`.
* SQL paths are last-known observations; the filesystem remains authoritative for existence. Catalog Disc ID/track moves retain displaced observations as `stale` rather than pretending the FLAC moved or erasing evidence.
* The detached editor must show a compact read-only `File locations` section above notes with one resolved `Disc filepath` and the displayed track's relative `Track subpath`, or `unknown`. Alternate occurrences remain in Folder Tree. The pair must not affect editor save/dirty state. Explorer opening is deferred, but the read model preserves the future disc-folder command seam.
* A small icon-only refresh button beside those fields, with tooltip/accessibility name `Refresh filepaths`, reruns the shared selected-track scan. One verified candidate becomes the SQL preferred pair. Several verified files are always a conflict; an existing preference or `MUSIC` > `MUSIC - LESS GOOD` > `CD-RIP` precedence selects the displayed pair, while equal-precedence ambiguity requires user choice. No result remains truthfully stale/not found. The action is disabled when the record has no saved identity or an unsaved Disc ID makes resolution ambiguous.
* Application startup loads SQL filepath rows into one shared session snapshot used by Folder Tree and the editor. Opening or switching the editor performs no filepath SQL query and no filesystem access; it must not verify existence, update timestamps, or scan. Only the explicit refresh icon may initiate an editor scan.
* Folder Tree starts as a `folder tree` leaf inside `Music: Neoclassical`, scoped exactly to `F:\CD-RIP\NEOCLASSICAL`, `F:\MUSIC\NEOCLASSICAL`, and `F:\MUSIC - LESS GOOD\NEOCLASSICAL`, plus confirmed `Unknown`. The four tabs share one reusable pane implementation but keep independent view state.
* Folder Tree tabs have EmEditor-style tear-off behavior: double-click detaches a tab to a peer non-modal window; dragging that window onto the main tab strip reattaches the same pane, and closing a detached pane also reattaches it. Multiple tabs may be detached for comparison. Provide explicit accessible Detach/Reattach commands; no filesystem/SQL work occurs from window mechanics.
* Native backup will include SQL filepath observations. Incremental import applies an added/updated track's filepath state atomically with its other fields; skipped tracks remain untouched. Version 5 and older backups remain supported and supply an explicit empty filepath value, making prior active observations stale until refreshed.
* Backup replacement and incremental import are strictly SQL-only. They never enumerate, verify, move, rename, create, overwrite, or delete actual audio folders/files.
* Stage 1 added persistence-independent contracts and an anchored lossless parser/formatter under `Application/Filesystem/`, with 28 focused fixtures/tests. The superseded ` -dddd[a]` PowerShell utility now blocks `Apply` and `Rollback` immediately. Full build and all 273 non-UI tests passed on 2026-07-13.
* Stage 2 added migration `AddAudioFileLocations`, the three seeded Neoclassical roots, normalized SQL location repositories, a read-only Windows scan adapter, conflict/preference reconciliation, and one shared startup snapshot. DiscIndex changes, track moves, and deletes retain displaced observations as stale evidence.
* Native backup is now version 6 and includes SQL filepath observations by stable root/path plus `DiscIndex`/`TrackIndex`; current replacement restores them unverified, current incremental import changes paths only for selected updated/added tracks atomically, and versions 3-5 supply an empty filepath set. Import never calls filesystem adapters.
* Stage 2 verification passed a clean build and all 295 non-UI tests. A read-only live scan selected `F:\MUSIC\NEOCLASSICAL` DiscIndex `0006`, track `01`, returned one exact match, and left filename, length, and last-write timestamp unchanged.
* Stage 3 now implements the stable Neoclassical `folder tree` view with `CD-RIP`, `MUSIC`, `LESS GOOD`, and `Unknown` panes, independent search/selection/scroll/column state, explicit cancellable scanning, peer-window detach/reattach, occurrence-aware editor routing, and read-only snapshot-backed editor paths with refresh/conflict/preference handling. Successful refreshes reproject every visible consumer.
* Stage 3 automated verification is clean: solution build 0 warnings/errors, 48 focused tests, 299 genuinely headless tests, and all 33 FlaUI tests passed. New desktop coverage verifies Folder Tree path display and explicit detach/reattach. It exposed a real selected-tab detach crash; selection now transitions before collection removal, the valid all-tabs-detached state is supported, and the full desktop suite passes. The manual Stage 3 interaction checklist remains pending.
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

## Verification Reminder

After meaningful code changes, run:

```powershell
dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false
```

For the complete non-UI suite, prefer:

```powershell
dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false
```

Warn the project owner and wait until the computer is free before running `Phase2WpfUiAutomationTests`, `Phase3PerformanceSmokeTests`, or any command that includes either FlaUI collection.

Documentation-only changes do not require a build unless source or project files changed.
