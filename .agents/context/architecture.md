# Architecture

MusicLibrary is a WPF .NET 10 desktop application using MVVM with Clean/Layered Architecture and SOLID design principles.

These are hard design requirements, not preferences. The project should stay simple, explicit, and resistant to design drift.

This file records the current architecture and ownership map. Stable architectural rules and detailed WPF mechanics are maintained separately.

## Related Standards

For stable architecture rules, see:

* `.agents/standards/architecture-principles.md`

For coding conventions, comments, safe editing habits, and verification expectations, see:

* `.agents/standards/coding-standards.md`

For detailed WPF result-grid, navigation tree, scrolling, column-width, and typed-jump mechanics, see:

* `.agents/standards/ui-mechanics.md`

## Architectural Direction

MusicLibrary uses:

* MVVM
* Clean/Layered Architecture
* SOLID design principles
* explicit ownership
* inward-pointing dependencies
* WPF code-behind only for WPF-specific mechanics

Practical rule: before adding or moving code, ask which layer owns the responsibility. If the answer is unclear, stop and clarify the design before implementing.

## Layers

* `MusicLibrary.Domain`: domain entities and enums only. No dependencies on other solution projects.
* `MusicLibrary.Application`: use-case services, abstractions, DTOs/edit models, validation, options, and view projection rules. Depends on Domain.
* `MusicLibrary.Infrastructure`: EF Core SQL Server persistence, migrations, CSV import, repository implementations, and database migration. Depends on Application and Domain.
* `MusicLibrary.Presentation`: WPF/MVVM view models, commands, navigation catalog, result-grid layout rules, and UI state persistence. Depends on Application and Domain.
* `MusicLibrary`: WPF executable and composition root. Wires all layers and owns `App.xaml`, `MainWindow.xaml`, and WPF-only view mechanics in code-behind.
* `MusicLibrary.Tests`: automated test project. It may reference the application layers and WPF executable for verification, but production projects must not depend on it.

Dependency direction:

* Domain -> nothing
* Application -> Domain
* Infrastructure -> Application, Domain
* Presentation -> Application, Domain
* WPF executable -> all layers for composition

## Ownership

* `LibraryViewProjector` in Application owns persisted-domain to `LibraryViewRow` projection and user-visible view/filtering rules.
* `MusicLibraryEditingService` in Application is the editor use-case facade for save, lookup, selection-edit, and delete operations.
* `MusicLibraryDeleteService` in Application owns delete preview/planning and delete execution decisions, including the rule that deleting the last selected track on a disc deletes that disc too.
* `MusicLibraryInitializer` in Application owns startup migration/import orchestration; the WPF executable supplies the startup import file picker through `IStartupImportFilePathProvider`.
* `IMusicLibraryBackupService` in Application is the library backup/import contract; Infrastructure owns native JSON backup, incremental import, and SQL catalog replacement mechanics.
* `DiscRepository` in Infrastructure remains persistence-focused. Do not put UI grouping, display, or column rules there.
* `DiscIndexAllocator` in Infrastructure owns persisted `DiscIndex` high-water-mark allocation and reset mechanics.
* `DbContextRetryExecutor` in Infrastructure ensures every explicit EF Core execution-strategy attempt receives a fresh `MusicLibraryDbContext`; repository and backup operations remain responsible for fresh entity graphs and idempotent outcome handling.
* `LibraryBrowserViewModel` owns selected view, navigation tree state, live search text/debounce, result `ICollectionView` grouping/sorting, and selected row.
* `LibraryRowsLoader` owns preview/full row loading, streaming batches, row cache, and background preload.
* `LibraryColumnLayoutViewModel` owns result-grid column visibility, order, widths, row indentation, and title header text.
* `LibraryGridLayout` centralizes result-grid layout policy.
* `IUiRenderScheduler` in Presentation abstracts render/background yielding for view models that coordinate progressive row loading.
* `JsonUserSettingsStore` persists UI state and column widths under `%APPDATA%\visualtech.dk\MusicLibrary`.
* `MainWindow.xaml.cs` may contain WPF-only mechanics such as DataGrid column resize plumbing, keyboard routing, hit testing, scroll positioning, dispatcher timing, visual-tree measurement, and double-click/Enter command routing.
* `MainWindow.xaml.cs` must not contain business, domain, validation, projection, import, repository, or persistence logic.
* `DatabaseSetupWindow.xaml` is the WPF startup database setup surface. It collects SQL Server connection settings, tests SQL login reachability, and writes per-user configuration through executable-owned configuration helpers.
* `EditorWindow.xaml` is the detached editor surface for New disc, New Music, Edit Music, and Edit Selection workflows.
* `QuickReferenceWindow.xaml` is the modeless WPF-owned keyboard and workflow reference opened from the wheel menu.
* `WpfUiRenderScheduler` is the WPF dispatcher implementation of `IUiRenderScheduler`.
* `UiTestServices.cs` provides a UI-test composition path only when `MUSICLIBRARY_UI_TEST_MODE` is enabled.

## Anti-Drift Rules

* Do not use code-behind as a shortcut for business behavior.
* Do not put UI display rules in repositories.
* Do not put persistence details in Application.
* Do not put WPF types in Domain or Application.
* Do not create broad base view models for convenience.
* Do not split code into new services unless the service has a clear responsibility and stable boundary.
* Do not hide important behavior behind generic helpers when a small explicit class is clearer.
* Do not introduce abstractions unless they clarify ownership, isolate dependencies, or remove real duplication.

## View Model Shape

Current main view model split:

* `MainWindowViewModel`: coordination shell.
* `LibraryBrowserViewModel`: navigation, selected view, live search text/debounce, grouping/sorting, selected row.
* `LibraryRowsLoader`: preview/full row loading, batching, cache, and preload.
* `LibraryColumnLayoutViewModel`: result-grid column layout and persisted widths.
* `DiscEditorWorkspaceViewModel`: detached editor open/close, selected disc/track loading, selection-edit loading, new/edit modes, and save/close commands.
* `DiscEditViewModel` and `TrackEditViewModel`: model-backed editor view models.

Accepted base classes:

* `ObservableObject`
* `ModelBackedViewModel<TModel>`

Prefer composition over broad base classes.

## UI Mechanics Summary

The result grid is row-oriented, not cell-oriented.

Current result-grid direction:

* full-row selection with extended multi-selection for selection editing
* suppressed cell focus rectangles
* hidden row headers
* clickable column headers for ViewModel-owned row sorting within categories
* ViewModel-owned grouping
* rebuilt columns per selected view
* persisted per-view column widths
* live search with responsive typing and Clear-to-restore behaviour
* preview rows remain visible while full result loading continues in larger batches

The navigation tree is the source of selected views. Selecting a category opens its default `index` child view.

Typed jump is handled at window level, ignores text-entry controls, buffers letters/digits, supports grouped and flat views, and uses measured WPF positioning in grouped views so category/subcategory headers remain visible.

For detailed WPF mechanics, pitfalls, and manual test cases, see:

* `.agents/standards/ui-mechanics.md`

## Persistence And Import

SQL Server is the persistence store.

CSV import is seed/import input only.

Native full-library backup uses versioned `.musiclibrary.json` files and contains catalog data only. Replacement import accepts native JSON and Lotus Notes-compatible CSV files. Incremental new/modified import is native JSON-only because it depends on `DiscIndex`, per-disc `TrackIndex`, and `LastModified`.

CSV source files are:

* Windows-1252 encoded
* semicolon-delimited
* quoted

CSV replacement import supports both headered Lotus Notes-compatible files and headerless Music Library v1 SQL export files. Headerless rows are interpreted as `CDkey;composer;opus;title;conductor;orchestra;genre;notes;FiledAs;artist;LastModified`, and literal SQL `NULL` values are treated as empty.

Important identity rules:

* `Disc.Id` is the internal primary key.
* `Disc.DiscIndex` is the unique user-visible catalog number shown as `CD`.
* `Disc.FiledUnder` is disc-level catalog metadata, not track-level metadata.
* `Disc.Media` and file-audio metadata are disc-level catalog metadata. `Media` defaults to `CD`; file-audio fields are meaningful only when `Media` is `File`.
* `Track.TrackIndex` is a stable per-disc backup/import identity. It starts at 1 for each disc and is assigned by CSV/full replacement import and repository save paths when missing.
* Tracks reference `Disc.Id`, not `Disc.DiscIndex`.
* Normal application-created `DiscIndex` values come from `DiscIndexAllocator`, which maintains an Infrastructure-owned persisted high-water mark in `CatalogState`.
* Normal deletes do not reduce or reuse the next `DiscIndex`.
* Full replacement import resets the high-water mark to `MAX(imported DiscIndex) + 1` for CSV or to the greater of backup `NextDiscIndex` and imported maximum for native JSON.
* `Disc.LastModified` and `Track.LastModified` are persistence metadata stamped by `MusicLibraryDbContext` on modified discs/tracks and on added discs/tracks when no timestamp was supplied. Native backup restore and incremental import preserve supplied timestamps.
* Native backup format version 5 stores `Media` and file-audio metadata on discs. Version 4 stores `FiledUnder` on discs. Version 3 replacement import is still accepted and converts legacy track-level `FiledUnder` values to the disc.
* Native JSON and CSV replacement import honor explicit disc media values. Notes-based `download`/`FLAC` inference only applies when media is missing or blank, and infers `File` + `Lossless`.
* The former `Classic` genre is normalized to `Classical` for new data. Import/editor/EF parsing accepts both spellings; no SQL in-place data migration is part of this rename.
* The installer does not ship `appsettings.json`. Runtime database configuration is loaded only from `%APPDATA%\visualtech.dk\MusicLibrary\appsettings.json`. If no connection is configured, startup opens Database Setup before any database connection attempt; the LocalDB string is only a prefilled suggestion.
* Database Setup defaults to Windows Authentication, encrypted transport, and trusting the server certificate. The latter keeps LocalDB and self-signed SQL Server installations usable without certificate administration.
* Installer publishing is intentionally fixed to the self-contained `win-x64` runtime.

Important display/state rules:

* Unknown enum values are internal-only.
* UI should display blank instead of `Unknown` where appropriate.
* View/category names are persisted in UI state and column-width settings, so renaming them requires care.

## Verification

Preferred build after meaningful code changes:

```powershell
dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false
```

Preferred complete non-UI test run after behaviour changes:

```powershell
dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests" /nodeReuse:false -p:UseSharedCompilation=false
```

Warn the project owner and wait until the computer is free before running `Phase2WpfUiAutomationTests` or an unfiltered command that includes them.

If the running app locks output DLLs:

```powershell
dotnet build MusicLibrary.csproj -p:OutDir=C:\Tmp\MusicLibraryBuild\ /nodeReuse:false -p:UseSharedCompilation=false
```
