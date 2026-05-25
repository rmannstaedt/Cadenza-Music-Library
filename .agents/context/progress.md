# Progress

This file records current working state, recent discoveries, open items, and near-term follow-up work.

It should stay current and concise. Do not let it become a historical dump or a duplicate architecture document.

For stable architecture, see:

* `.agents/context/architecture.md`
* `.agents/standards/architecture-principles.md`

For detailed WPF mechanics and regression tests, see:

* `.agents/standards/ui-mechanics.md`

## Current State

The central result-view mechanics are in place and currently reported working:

* Category selection opens the default `index` child view.
* Navigation rows support full-row click selection.
* Selected navigation row remains visibly selected when focus moves away.
* Result-grid columns resize and persist widths.
* Result-grid columns are rebuilt per view.
* Header-click sorting is disabled.
* Row selection is full-row and supports multi-selection for selection editing; cell focus rectangles and row headers are suppressed.
* Keyboard row/view navigation is implemented.
* Typed jump works after startup or after selecting a view without focusing the result grid.
* Typed jump works for grouped and flat views, with grouped positioning using measured previous-row anchoring.
* Live search updates as the user types, keeps text input responsive, and uses a Clear button to restore the unfiltered view.
* The editor is a separate window, with New disc, New Music, Edit Music, and Edit Selection modes. Its layout keeps compact disc metadata above the track fields and places Music Notes and Disc notes together near the bottom.
* Edit Selection reuses the editor surface for multi-track updates, excludes track Title and Opus, treats disc fields as editable, and can move selected tracks to an existing or newly-created disc index.
* Edit Selection saves selected track updates, related disc metadata changes, and optional destination-disc creation as one repository transaction.
* The editor samples saved SQL data for genre-sensitive lookup values. Composer and Filed under use composer-style lookup display, Conductor/Orchestra/Label/Sound quality use editable dropdowns, and Performed by supports newline-separated editor text with a keyword selector while saving semicolon-separated values.
* Editor delete actions are implemented for tracks and discs. Track deletes warn when the selected delete would remove the final track from a disc and therefore delete the disc too. After confirmed delete, the browser reloads near the deleted position instead of jumping to the top when a nearby row remains.
* New track workflows clear Opus, keep the templated track Title, and focus/select the Title field. New disc workflows clear Disc title and Opus, keep the templated track Title, and focus the Disc title field. Tabbing into track Title or Performed by selects all existing text, with Performed by selecting the full multi-line performer list. The editor bottom status line shows the active mode, with new unsaved disc/track states shown in red and multi-track selection edits including track/disc counts.
* Editor delete planning/execution is isolated in `MusicLibraryDeleteService`, with `MusicLibraryEditingService` remaining the editor use-case facade.
* Startup migrates the SQL database and, when startup import is enabled and the catalog has no discs, prompts the user for a native JSON backup or CSV file to seed the database. Cancelling the prompt opens an empty catalog and will prompt again on the next startup if the catalog remains empty.
* Startup now requires a configured SQL connection before attempting database access. If no SQL connection is configured, or if SQL startup fails, the app opens Database Setup, saves the selected connection string to `%APPDATA%\visualtech.dk\MusicLibrary\appsettings.json`, rebuilds the host, and retries startup. The LocalDB connection string is only a setup suggestion.
* UI settings now use the same `%APPDATA%\visualtech.dk\MusicLibrary` folder as database setup.
* Installer documentation and an Inno Setup skeleton exist under `docs/INSTALLATION.md` and `installer/`. The installer publishes a self-contained Windows build and does not ship `appsettings.json`; SQL Server is the prerequisite, while LocalDB is only one supported option.
* Post-1.0 Phase 1 is implemented: a settings button now appears at the bottom of the view selector pane. `Select SQL server...` opens the existing Database Setup dialog and prompts for restart after saving.
* Post-1.0 Phase 2 is implemented: `Export library backup...` writes a versioned `.musiclibrary.json` catalog backup through `IMusicLibraryBackupService` and Infrastructure `MusicLibraryBackupService`. The backup includes catalog data only, `DiscIndex`, per-disc `TrackIndex`, `LastModified`, and `NextDiscIndex`.
* Post-1.0 Phase 3 is implemented and extended: `Replace library from file...` accepts native JSON backups or Lotus Notes-compatible CSV files based on file type, replaces SQL catalog data, and reloads the current view after success. Native JSON replacement preserves supplied `DiscIndex`, per-disc `TrackIndex`, and `LastModified`; CSV replacement assigns fresh track indexes/timestamps through normal import.
* Incremental native import is implemented: `Import new or modified library data...` compares native JSON `LastModified` values with SQL and applies only new or newer rows. Rows without `LastModified` are skipped before validation.
* Post-1.0 Phase 5 is implemented: `Filed under` is now disc-owned domain/editing/persistence metadata. The SQL migration moves the first non-empty track value per disc to `Discs.FiledUnder`, native backup format version 4 writes it on discs, legacy version 3 backup import converts track-level values, and CSV replacement import maps `FiledAs` to the disc.
* Post-1.0 Phase 6 is implemented: `Disc.Media` and optional file-audio metadata are disc-owned domain/editing/persistence metadata. Native backup format version 5 writes them on discs. JSON/CSV replacement import honors explicit media values and only infers `File` + `Lossless` from `download`/`FLAC` notes when media is missing or blank.
* Post-1.0 Phase 7 is implemented: `Classic` is renamed to `Classical` in the domain enum and UI. JSON/CSV/editor/EF input accepts both `Classic` and `Classical`, normalizing to `Classical`; existing selected-view and column-width settings for `Music: Classic` are mapped to `Music: Classical` when read. No SQL data migration is included because full replacement import is the intended refresh path.
* Post-1.0 Phase 8 is implemented: disabled editor combo boxes hide their drop-down buttons, so inactive disc-level selectors no longer look clickable in track-edit mode. Editor tab order now follows the planned disc-edit and track-edit traversal flow.
* CSV replacement import now accepts the headerless Music Library v1 SQL export shape in addition to headered Lotus Notes-compatible CSV files. Literal SQL `NULL` values are treated as empty fields.
* Normal new-disc saves use `DiscIndexAllocator` and SQL-persisted `CatalogState.NextDiscIndex` high-water mark so deleted disc numbers are not reused. Complete CSV replacement import resets the high-water mark from the imported catalog.
* Discs and tracks now have `LastModified` persistence metadata, stamped in the EF context for added and modified rows.
* `LibraryRowsLoader` owns progressive row loading, preview/full batching, row cache, and background preload.
* WPF dispatcher render/background yielding is isolated behind `IUiRenderScheduler`; `LibraryBrowserViewModel` no longer calls `Application.Current.Dispatcher` directly.
* Automated tests exist in `MusicLibrary.Tests` and cover business rules, projection/search, settings/navigation/columns, editor view-model behaviour, selection-edit rollback persistence, WPF UI automation, and performance smoke scenarios.

## Current Documentation State

The repository now uses this documentation structure:

* `README.md`: human-facing repository entry point.
* `AGENTS.md`: concise agent entry point.
* `docs/PROJECT_GUIDE.md`: human-facing project guide.
* `docs/USER_GUIDE.md`: end-user guide for normal application use.
* `docs/INSTALLATION.md`: end-user/admin installation, database setup, and installer build guide.
* `docs/POST_1_0_IMPLEMENTATION_PLAN.md`: agreed post-1.0 plan for Settings, native export/import, editor rework, media metadata, and Classic-to-Classical rename.
* `docs/POST_1_0_REFACTOR_PLAN.md`: agreed post-1.0 refactor plan for row identity, save completion, and backup/import structure.
* `.agents/context/architecture.md`: current architecture and ownership map.
* `.agents/context/decisions.md`: durable architectural and implementation decisions.
* `.agents/context/progress.md`: current working state and near-term follow-up.
* `.agents/context/HANDOFF.md`: continuation context for later sessions.
* `.agents/standards/`: stable architecture, coding, and UI mechanics standards.
* `.agents/prompts/onboarding.md`: startup prompt for new Codex sessions.
* Global SKILLS repository: reusable operational workflows.

Current reusable skills live in the global SKILLS repository:

* `documentation-refresh`
* `architecture-review`
* `code-review`
* `refactor-planning`
* `handoff-generation`

Current standards files:

* `.agents/standards/architecture-principles.md`
* `.agents/standards/coding-standards.md`
* `.agents/standards/ui-mechanics.md`

## Recent UI Lessons

* WPF `DataGridColumn` state can leak between views if columns are mutated in place.
* Column width bindings/property-change reapplication can fight user resizing.
* `ScrollIntoView` does not control final placement.
* Grouped DataGrid views need careful scroll positioning because group headers are not data rows.
* Nested grouped views such as `Music: Baroque > instrument` are important regression tests.
* Downward typed jumps are more fragile than upward jumps because virtualization may not have completed.
* Startup loading must not clear preview rows to an empty grid while the full result set is still loading.
* The first full-load batch should be small enough to render quickly; later batches should be large enough to avoid excessive incremental UI churn.
* While row loading is incomplete, status text should say that loading is still in progress, not only show a row count.
* Detailed WPF result-view lessons now live in `.agents/standards/ui-mechanics.md`.

## Current Open Items

* Recent architecture and code review findings were resolved; selection-edit persistence now uses an atomic batch repository operation with rollback coverage.
* `LibraryBrowserViewModel` responsibility pressure has been reduced. It still owns navigation state, selected view, live search debounce, `ICollectionView` grouping/sorting, selection memory, and status/error routing.
* `LibraryRowsLoader` now owns row loading, preview/full batching, row cache, background preload, and render/background yielding through `IUiRenderScheduler`.
* Repository-level text search has been removed. Live search semantics now remain in Application/Presentation over projected/editor-visible fields.
* The edit-platform architecture is currently acceptable after extracting delete planning and disc-index allocation. Further editor/repository splitting should be driven by a concrete next change rather than done pre-emptively.
* Continue watching `DiscEditorWorkspaceViewModel` size and responsibility pressure. It is still Presentation-owned orchestration, but may deserve a focused workflow/session collaborator if editor behaviour grows again.
* A post-1.0 architecture review found the current architecture acceptable, with controlled refactor follow-up warranted for row identity, save completion intent, backup/import responsibilities, and shared validation rules. Refactor 1 through Refactor 5 are implemented. See `docs/POST_1_0_REFACTOR_PLAN.md`.
* Continue watching `MainWindow.xaml.cs` size. It is allowed to hold WPF mechanics, but mechanics should remain bounded and must not turn into business logic.
* Continue watching `LibraryViewProjector` complexity. It owns view projection rules, but strategy extraction may become appropriate if unrelated rule clusters keep accumulating.
* Keep `AGENTS.md`, `README.md`, `docs/PROJECT_GUIDE.md`, and `.agents/context/*` aligned as the documentation structure changes.

## Likely Near-Term Work

Likely product work:

* Continue end-user testing of the editor after Phases 4 through 8.
* Proceed with end-user testing of the detached editor form and selection-edit workflow.
* Continue targeted rule coverage as requirements evolve.

Likely architecture/documentation work:

* The agreed refactor plan in `docs/POST_1_0_REFACTOR_PLAN.md` is implemented. Before larger post-1.0 feature work, use a focused code review for the touched area rather than continuing structural refactoring by default.
* Use `documentation-refresh` from the global SKILLS repository after meaningful changes.
* Use `code-review` from the global SKILLS repository after Codex changes code.
* Use `architecture-review` from the global SKILLS repository if layer ownership or design drift becomes unclear.
* Use `refactor-planning` from the global SKILLS repository before structural refactors.
* Use `handoff-generation` from the global SKILLS repository before pausing work or switching tasks.

## Verification Notes

After meaningful code changes, run:

```powershell
dotnet build MusicLibrary.slnx
```

If the app is running and locks output DLLs, use:

```powershell
dotnet build MusicLibrary.csproj -p:OutDir=C:\Tmp\MusicLibraryBuild\
```

Documentation-only changes do not require a build unless source files or project files were changed.
