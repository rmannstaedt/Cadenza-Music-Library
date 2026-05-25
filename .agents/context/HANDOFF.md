# Handoff

We are continuing work on `D:\Visual Studio\MusicLibrary`.

This file is a concise continuation context for future Codex sessions. It should preserve current working state, important warnings, and immediate next actions without duplicating the full architecture or standards documentation.

## Read First

Read these before editing:

* `AGENTS.md`
* `README.md`
* `.agents/context/architecture.md`
* `.agents/context/decisions.md`
* `.agents/context/progress.md`
* `.agents/standards/architecture-principles.md`
* `.agents/standards/coding-standards.md`
* `docs/PROJECT_GUIDE.md`

If the task touches WPF result-grid behavior, navigation tree behavior, typed jump, keyboard routing, scrolling, column rebuilding, or column-width persistence, also read:

* `.agents/standards/ui-mechanics.md`

## Project Context

MusicLibrary is a WPF .NET 10 desktop application for managing a personal music catalog with both classical and modern music.

The app uses:

* MVVM
* Clean/Layered Architecture
* SOLID design principles
* SQL Server persistence through EF Core
* WPF-specific mechanics in the composition-root executable

The solution is split into:

* `MusicLibrary.Domain`
* `MusicLibrary.Application`
* `MusicLibrary.Infrastructure`
* `MusicLibrary.Presentation`
* `MusicLibrary`
* `MusicLibrary.Tests`

Preserve dependency direction and ownership:

* Domain contains entities/enums only.
* Application owns abstractions, validation, DTOs/edit models, use-case services, and `LibraryViewProjector`.
* Infrastructure owns EF Core SQL Server persistence, migrations, CSV import, repository implementations, and database migration.
* Presentation owns WPF/MVVM view models, navigation catalog, result-grid layout policy, commands, and UI settings storage.
* The WPF executable owns composition and WPF-only mechanics in `App.xaml`, `MainWindow.xaml`, and `MainWindow.xaml.cs`.
* The test project owns xUnit, FluentAssertions, FlaUI UI automation, and performance smoke coverage.

## Current Working State

The project has been reorganized to use a clearer AI-support structure:

* `.agents/context/` contains architecture memory, decisions, progress, and handoff context.
* `.agents/standards/` contains architecture, coding, and UI mechanics standards.
* `.agents/prompts/` contains onboarding prompts.
* The global SKILLS repository contains reusable operational workflows.
* `docs/` contains human-facing project documentation, including `USER_GUIDE.md`, `INSTALLATION.md`, `PROJECT_GUIDE.md`, `POST_1_0_IMPLEMENTATION_PLAN.md`, and `POST_1_0_REFACTOR_PLAN.md`.
* `AGENTS.md` remains the concise agent entry point.
* `README.md` remains the human-facing repository entry point.

Current important implementation state:

* `MusicLibrary.Tests` is part of `MusicLibrary.slnx` and is runnable with `dotnet test MusicLibrary.slnx`.
* Business validation, projection/search, settings/navigation/columns, editor view-model behaviour, WPF UI automation, and performance smoke tests are in place.
* Live search updates as the user types and uses Clear/Escape to restore the unfiltered view.
* The editor is a detached window with New disc, New Music, Edit Music, and Edit Selection modes. The current layout keeps compact disc metadata above the track fields and places Music Notes and Disc notes together near the bottom.
* Edit Selection supports multi-track updates through the editor surface. It exposes the normal editor fields except track Title and Opus, assumes disc editing is enabled, and supports moving selected tracks by disc index. If the target disc index exists, tracks move to that disc; otherwise a new disc is created from the source disc template when all selected tracks come from one source disc.
* Edit Selection persists selected track updates, related disc metadata updates, and optional destination-disc creation as one repository batch transaction. `DiscRepositoryTransactionTests` verifies rollback of a created destination disc when a later track update fails.
* The editor uses saved SQL data for genre-sensitive lookup dropdowns. Composer and Filed under use composer list/display formatting, and Performed by displays one value per line while persisting semicolon-separated performer values.
* Editor delete actions exist for tracks and discs. Deleting selected tracks that would leave a disc empty must explicitly warn that the disc will also be deleted. After confirmed delete, the browser should reload around the deleted position, selecting the next surviving row where possible.
* New track workflows clear Opus, keep the templated track Title, and focus/select the Title field. New disc workflows clear Disc title and Opus, keep the templated track Title, and focus the Disc title field. Tabbing into track Title or Performed by selects all existing text, with Performed by selecting the full multi-line performer list. The editor bottom status line shows the active mode, with new unsaved disc/track states shown in red and multi-track selection edits including track/disc counts.
* Editor delete planning/execution is isolated in Application `MusicLibraryDeleteService`; `MusicLibraryEditingService` remains the editor use-case facade.
* Startup migration/import uses Application `MusicLibraryInitializer`. When startup import is enabled and the catalog has no discs after migration, the WPF executable supplies a JSON/CSV import file picker through `IStartupImportFilePathProvider`. Cancelling the picker leaves the app open with an empty catalog and will prompt again next startup if still empty.
* The installer does not ship `appsettings.json`, and runtime startup does not read an app-local `appsettings.json`. Runtime configuration reads `%APPDATA%\visualtech.dk\MusicLibrary\appsettings.json` as the selected per-user SQL connection. If no SQL connection is configured, or if SQL startup fails, `DatabaseSetupWindow` lets the user enter/test SQL Server settings, saves `ConnectionStrings:MusicLibrary` through `UserConfigurationWriter`, rebuilds the host, and retries. The LocalDB connection string is only a dialog suggestion. The same dialog can be opened intentionally with `--configure-database`.
* Post-1.0 Phase 1 is implemented: the left view selector pane has a bottom settings button. The menu contains active `Export library backup...`, active `Replace library from file...`, active `Import new or modified library data...`, and active `Select SQL server...` wired through `IApplicationSettingsActions` / `WpfApplicationSettingsActions`.
* Post-1.0 Phase 2 is implemented: `IMusicLibraryBackupService` and Infrastructure `MusicLibraryBackupService` export catalog data as versioned `.musiclibrary.json`. The backup includes discs, tracks, `DiscIndex`, per-disc `TrackIndex`, `LastModified`, and next disc index, but not UI settings.
* Post-1.0 Phase 3 is implemented and extended: `MusicLibraryBackupService.ReplaceFromImportFileAsync` replaces the SQL catalog from native JSON backups or Lotus Notes-compatible CSV files based on file type. `ImportNewOrModifiedFromBackupAsync` applies only native JSON rows with `DiscIndex`, per-disc `TrackIndex`, and newer `LastModified`; rows without `LastModified` are ignored before validation.
* Post-1.0 Phase 5 is implemented: `Filed under` is now disc-owned metadata across Domain, editor models/view models, repository persistence, view projection/search, native backup/import, and CSV replacement import. Migration `MoveFiledUnderToDisc` moves the first non-empty track value per disc to `Discs.FiledUnder` before removing `Tracks.FiledUnder`. Native backup format version 4 writes the field on discs; version 3 replacement import remains supported and converts legacy track-level values.
* Post-1.0 Phase 6 is implemented: `Media` and file-audio metadata are disc-owned fields across Domain, editor models/view models, repository persistence, validation, native backup/import, and optional CSV `media` import. Native backup format version 5 writes media/file metadata. Explicit imported media wins; only missing or blank media can be inferred as `File` + `Lossless` from `download`/`FLAC` notes.
* Post-1.0 Phase 7 is implemented: `Classic` is renamed to `Classical` in the domain enum and UI. JSON/CSV/editor/EF input accepts both spellings and normalizes to `Classical`; old selected-view and column-width settings for `Music: Classic` are mapped to `Music: Classical` when read. Existing SQL rows are not migrated in place.
* Post-1.0 Phase 8 is implemented: disabled editor combo boxes hide their drop-down buttons, so inactive disc-level selectors no longer look clickable in track-edit mode. Editor tab indices now match the planned disc-edit and track-edit traversal flow.
* CSV replacement import accepts both headered Lotus Notes-compatible CSV files and headerless Music Library v1 SQL export CSV files. Headerless v1 rows are interpreted as `CDkey;composer;opus;title;conductor;orchestra;genre;notes;FiledAs;artist;LastModified`; literal SQL `NULL` values are treated as empty.
* Installer scaffolding lives in `installer/`: `build-installer.ps1` publishes a self-contained `win-x64` build and invokes Inno Setup, and `MusicLibrary.iss` defines the setup package and Start Menu database-setup shortcut. Human-facing installation/database configuration docs live in `docs/INSTALLATION.md`.
* Normal new-disc saves allocate `DiscIndex` through Infrastructure `DiscIndexAllocator` from SQL-persisted `CatalogState.NextDiscIndex`; normal deletes do not reuse deleted disc numbers. Full replacement import resets this value from the imported JSON/CSV catalog.
* `Track` includes `TrackIndex` as a stable per-disc backup/import identity; CSV/full replacement import and repository save paths assign missing values. `Disc` and `Track` include `LastModified`; `MusicLibraryDbContext` stamps UTC timestamps for modified rows and added rows without an explicit timestamp. Native backup restore and incremental import preserve timestamps from the backup.
* `LibraryRowsLoader` owns startup/view-switch preview rows, full row streaming, batching, cache, and background preload.
* WPF render/background yielding for progressive loading is isolated behind `IUiRenderScheduler` and implemented by `WpfUiRenderScheduler`.
* A post-1.0 architecture review found the current architecture acceptable, but identified controlled refactor follow-up for row identity, save completion intent, backup/import validation/mapping, incremental import planning/applying, and shared validation rules. Refactor 1 through Refactor 5 are implemented. The detailed plan is in `docs/POST_1_0_REFACTOR_PLAN.md`.

## Current View-Handling State

The current WPF result-view behavior is intentional and should not be casually simplified.

Important points:

* Selecting a navigation category opens its default `index` child view.
* Navigation rows have full-row click selection and remain visibly selected when focus moves away.
* Result-grid columns are rebuilt per selected view to avoid stale WPF `DataGridColumn` state.
* Result-grid column widths persist per view in `%APPDATA%\visualtech.dk\MusicLibrary\column-widths.json`.
* Header-click sorting is disabled; ViewModel sorting/grouping is authoritative.
* Result grid is row-selection oriented: full-row selection, extended multi-selection for selection editing, no cell focus rectangle, no row headers.
* Live search should keep text input responsive before result updates complete.
* Preview rows must not be cleared to an empty grid while full rows are still loading.
* Keyboard navigation and typed jump are WPF mechanics in `MainWindow.xaml.cs`.
* Typed jump is handled at window level, except in text-entry controls.
* Typed jump buffers letters/digits and jumps after `max(500ms, Windows keyboard repeat delay)`.
* Grouped typed jump matches `LibraryViewRow.Category`.
* Flat typed jump matches the first visible column.
* Grouped jump positioning uses measured previous-row anchoring so category/subcategory headers remain visible.

For detailed WPF rules, pitfalls, and manual test cases, read:

* `.agents/standards/ui-mechanics.md`

## Known Pitfalls

Preserve these lessons:

* Do not reapply column widths on every `ColumnLayout` property change; it fights user resize.
* Do not rely on `ScrollIntoView` placement; it only guarantees visibility.
* Downward jumps may need a delayed dispatcher pass because virtualization/realization may not have completed.
* Avoid hardcoded header heights; measure realized WPF visuals where possible.
* Treat view/category names as persisted keys.
* Do not move business rules, filtering, projection, persistence, import, or validation into WPF code-behind.
* `LibraryBrowserViewModel` still owns navigation, search text/debounce, grouping/sorting, selection memory, and status. Row loading/cache/preload has moved to `LibraryRowsLoader`.
* Repository-level text search has been removed; keep live search semantics in Application/Presentation unless a future SQL-side search design is introduced deliberately.

## Immediate Next Actions

Before editing:

1. Read the files listed in this handoff.
2. Inspect the current repository state; this repo has moved quickly.
3. Confirm whether the requested task is documentation, review, refactor planning, code review, or implementation.
4. Use the matching skill from the global SKILLS repository when appropriate.

Current recommended next actions:

* Follow `docs/POST_1_0_IMPLEMENTATION_PLAN.md` for post-1.0 work. Phases 1 through 8 are implemented; continue end-user testing and use focused code review before larger follow-up changes.
* The agreed refactor plan in `docs/POST_1_0_REFACTOR_PLAN.md` is implemented. Before larger post-1.0 feature work, use a focused code review for the touched area rather than continuing structural refactoring by default.
* Proceed with end-user testing for the editor and selection-edit workflows.
* Use `refactor-planning` from the global SKILLS repository before another major row loading, live search, navigation, or editor workflow refactor.
* The edit platform is currently acceptable after the delete-service and disc-index allocator extractions. Watch `DiscEditorWorkspaceViewModel` and `DiscRepository`, but avoid further splitting unless a concrete change makes ownership unclear.
* Continue keeping `docs/business-rules.md`, `docs/ui-behaviour.md`, and `docs/quality-requirements.md` aligned with automated test coverage as behaviour changes.

## Verification

After meaningful code changes, run:

```powershell
dotnet build MusicLibrary.slnx
```

After behaviour or test changes, run:

```powershell
dotnet test MusicLibrary.slnx
```

If the app is running and locks output DLLs, use:

```powershell
dotnet build MusicLibrary.csproj -p:OutDir=C:\Tmp\MusicLibraryBuild\
```

Documentation-only changes do not require a build unless source files or project files were changed.

## Session Start Instruction

At the start of a future session, summarize what you understand before editing anything.
