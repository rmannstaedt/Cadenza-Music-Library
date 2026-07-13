# Handoff

We are continuing work on `D:\Visual Studio\MusicLibrary`.

This file should stay short. It is for restart context that is not already captured in formal docs.

## Current State

* Active plan: `.agents/implementation-plans/active/2026-07-12-folder-tree-filesystem-integration.md`; implementation has not started.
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
dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests" /nodeReuse:false -p:UseSharedCompilation=false
```

Warn the project owner and wait until the computer is free before running `Phase2WpfUiAutomationTests` or an unfiltered command that includes them.

Documentation-only changes do not require a build unless source or project files changed.
