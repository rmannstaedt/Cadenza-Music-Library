# Architecture

Cadenza is a WPF .NET 10 desktop application using MVVM with Clean/Layered Architecture and SOLID design principles.

The solution, source projects/layer assemblies, namespaces/types, XAML/automation IDs, assets, scripts, publish profiles, and tests use Cadenza. WPF owns startup compatibility orchestration; Presentation UserSettingsDirectory copies only missing legacy configuration/UI files into the canonical Cadenza profile. WPF CadenzaConfiguration reads old connection/import keys with canonical-key precedence, preserving the configured SQL database. Production startup owns both Cadenza and legacy mutexes; UI-test/worker identities remain isolated. Native backup schema and EF migration IDs/tables/columns stay unchanged, while new exports identify Cadenza and use .cadenza.json. Application defines both managed-note marker/filename generations; Infrastructure resolves/revalidates the same target and updates legacy notes only after explicit write. Inno AppId/old-launcher cleanup remain stable; no live database or audio-folder rename is performed.

These are hard design requirements, not preferences. The project should stay simple, explicit, and resistant to design drift.

This file records the current architecture and ownership map. Stable architectural rules and detailed WPF mechanics are maintained separately.

## Repository Layout

Cadenza Music Library.slnx remains at the checkout root and groups all production projects under src and tests under tests. The executable is src/Cadenza/Cadenza.csproj; the other layers retain their own project boundaries at src/Domain, src/Application, src/Infrastructure, and src/Presentation. Automated tests live under tests/Cadenza.Tests.

Executable file organization: App.xaml is at its project root; Windows contains window XAML/code-behind; Controls contains FolderTreePane; Mechanics contains WPF grid/input/viewport helpers; Services contains WPF adapters; Configuration contains local configuration helpers; Startup contains startup/process collaborators. Namespaces and assembly identities remain Cadenza. Window icons use assembly-qualified pack paths because their XAML is nested. Root Directory.Build.props supplies common metadata. Root artifacts retains installer and publish output.

## Related Standards

For stable architecture rules, see:

* `.agents/standards/architecture-principles.md`

For coding conventions, comments, safe editing habits, and verification expectations, see:

* `.agents/standards/coding-standards.md`

For detailed WPF result-grid, navigation tree, scrolling, column-width, and typed-jump mechanics, see:

* `.agents/standards/ui-mechanics.md`

## Architectural Direction

Cadenza uses:

* MVVM
* Clean/Layered Architecture
* SOLID design principles
* explicit ownership

## Runtime And Composition

Normal WPF startup acquires a session-local named mutex before host construction. A second interactive process reports that Cadenza is already running and exits before database migration, root synchronization, recovery, import, or filesystem work. UI automation uses a separate mutex identity so test composition cannot collide with a normal installed instance.

`App.xaml.cs` is the composition root. Presentation construction is divided into `FolderTreeWorkspaceFactory` and `DiscEditorWorkspaceFactory`; `MainWindowWorkspaceFactory` composes only those two roles for `MainWindowViewModel`. Editor lookup filtering belongs to `EditorLookupSuggestionsViewModel`. WPF backup, workstation-settings, and help/about actions implement separate narrow Presentation contracts.

The WPF executable's `DataGridRowsViewManagerBase<TRow>` owns stable mechanics shared by the ordinary and Folder Tree result grids: single-row/current-cell completion, viewport measurement, topmost-visible-row discovery, page sizing, and measured first/last-row placement. Its composed `DataGridPositioningCoordinator<TRow>` owns request generations, cancellation, layout/container event advancement, idle-state confirmation, exact-target late-`RequestBringIntoView` suppression, and automation-visible completion. The composed pure `DataGridVerticalNavigation` resolver defines the common Up/Down/Page Up/Page Down/Home/End and Ctrl boundary contract. `LibraryRowsGridViewManager` retains catalog range selection, horizontal scrolling, and flat/grouped context policy; `FolderTreeRowsGridViewManager` retains nested physical grouping and the separately verified group-at-top `List files` operation. The latter temporarily adds real trailing extent to the virtualizing items panel rather than to a data row, because recycled row margins are not part of WPF's reliable scroll range.
* inward-pointing dependencies
* WPF code-behind only for WPF-specific mechanics

Practical rule: before adding or moving code, ask which layer owns the responsibility. If the answer is unclear, stop and clarify the design before implementing.

## Layers

* `Cadenza.Domain`: domain entities and enums only. No dependencies on other solution projects.
* `Cadenza.Application`: use-case services, abstractions, DTOs/edit models, validation, options, and view projection rules. Depends on Domain.
* `Cadenza.Infrastructure`: EF Core SQL Server persistence, migrations, CSV import, repository implementations, and database migration. Depends on Application and Domain.
* `Cadenza.Presentation`: WPF/MVVM view models, commands, navigation catalog, result-grid layout rules, and UI state persistence. Depends on Application and Domain.
* `Cadenza`: WPF executable and composition root. Wires all layers and owns `App.xaml`, `MainWindow.xaml`, and WPF-only view mechanics in code-behind.
* `Cadenza.Tests`: automated test project. It may reference the application layers and WPF executable for verification, but production projects must not depend on it.

Dependency direction:

* Domain -> nothing
* Application -> Domain
* Infrastructure -> Application, Domain
* Presentation -> Application, Domain
* WPF executable -> all layers for composition

## Ownership

* `LibraryViewProjector` in Application owns persisted-domain to `LibraryViewRow` projection and user-visible view/filtering rules.
* `CadenzaEditingService` in Application is the editor use-case facade for save, lookup, selection-edit, and delete operations.
* `CadenzaDeleteService` in Application owns delete preview/planning and delete execution decisions, including the rule that deleting the last selected track on a disc deletes that disc too.
* `CadenzaInitializer` in Application owns startup migration/import orchestration; the WPF executable supplies the startup import file picker through `IStartupImportFilePathProvider`.
* `ICadenzaBackupService` in Application is the library backup/import contract; Infrastructure owns native JSON backup, incremental import, and SQL catalog replacement mechanics. Native export reads every payload table through one fresh-context retry attempt and one serializable transaction so the document represents a single SQL state.
* `DiscRepository` in Infrastructure remains persistence-focused. Do not put UI grouping, display, or column rules there.
* `DiscIndexAllocator` in Infrastructure owns persisted `DiscIndex` high-water-mark allocation and reset mechanics.
* `DbContextRetryExecutor` in Infrastructure ensures every explicit EF Core execution-strategy attempt receives a fresh `CadenzaDbContext`; repository and backup operations remain responsible for fresh entity graphs and idempotent outcome handling.
* `LibraryBrowserViewModel` owns selected view, navigation tree state, live search text/debounce, result `ICollectionView` grouping/sorting, selected row, cross-scope catalog-identity handoff, and cancellation of request-specific row work superseded by newer view/search state. A scope change captures the outgoing row identity; exact identity wins in the destination (and must exist in complete-catalog `ALL`), a surviving `Disc.Id` falls back to its first visible entry, and an absent disc leaves selection clear while requesting a WPF viewport reset to the top and publishing a truthful destination-tier message.
* `LibraryRowsLoader` owns complete-result row loading, atomic visible publication, requested-view scope-membership comparison, row cache, and background preload. Limiting-tier confidence is evaluated lazily only for rows returned by the requested view; cached membership retains both visible and currently filtered candidate identities so snapshot refresh can detect either direction of change without a catalog-wide match pass. A newer filepath snapshot waits for an older visible scope load to finish before comparing the latest membership; unchanged membership causes no second publication, while changed membership keeps the complete current rows visible until atomic replacement. User navigation still cancels superseded work through full streaming, the final render yield, and publication boundaries; shared catalog preload remains independently owned and never publishes visible rows.
* `LibraryColumnLayoutViewModel` owns result-grid column visibility, order, widths, row indentation, and title header text.
* `LibraryGridLayout` centralizes result-grid layout policy.
* `IUiRenderScheduler` in Presentation abstracts render/background yielding for view models that coordinate complete-result publication.
* `JsonUserSettingsStore` persists UI state and column widths under `%APPDATA%\visualtech.dk\Cadenza` using sibling temporary files and atomic replacement, preserving the previous complete file if replacement fails.
* `LibraryInteractionSettingsViewModel` owns the remembered ordinary-row double-click policy and media-key capture mode; the browser delegates configured double-click execution to its existing editor/play commands.
* `MainWindow.xaml.cs` may contain WPF-only mechanics such as DataGrid column resize plumbing, keyboard and native-window-message routing, hit testing, scroll positioning, dispatcher timing, visual-tree measurement, and double-click/Enter command routing. The executable-owned `WindowResizeHitTarget` extends the native edge/corner hit target for standard resizable windows without replacing their Windows chrome.
* `MainWindow.xaml.cs` must not contain business, domain, validation, projection, import, repository, or persistence logic.
* `DatabaseSetupWindow.xaml` is the WPF startup database setup surface. It collects SQL Server connection settings, tests SQL login reachability, and writes per-user configuration through executable-owned configuration helpers.
* `EditorWindow.xaml` is the detached editor surface for New disc, New Music, Edit Music, and Edit Selection workflows.
* `PerformerTextCompletion` owns WPF performer-line completion mechanics: insertion-only triggering, valid caret/prefix/suffix ranges, preservation of the bound Text property, and exception-safe suppression of its own reentrant edits. EditorWindow owns focus gating; model conversion and new-track templating remain in Presentation.
* `QuickReferenceWindow.xaml` is the modeless WPF-owned keyboard and workflow reference opened from the wheel menu.
* `WpfUiRenderScheduler` is the WPF dispatcher implementation of `IUiRenderScheduler`.
* `UiTestServices.cs` provides a UI-test composition path only when `CADENZA_UI_TEST_MODE` is enabled.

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
* `LibraryRowsLoader`: complete-result loading, atomic publication, scope-membership comparison, cache, and preload.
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
* ordinary result rows publish once, only after the complete current result is available

The navigation tree is the source of selected views. Selecting a category opens its default `index` child view.

Typed jump is handled at window level, ignores text-entry controls, buffers letters/digits, supports grouped and flat views, and uses measured WPF positioning in grouped views so category/subcategory headers remain visible.

For detailed WPF mechanics, pitfalls, and manual test cases, see:

* `.agents/standards/ui-mechanics.md`

## Persistence And Import

SQL Server is the persistence store.

CSV import is seed/import input only.

Native full-library backup uses versioned `.cadenza.json` files. It contains catalog data and, from corrected format version 6, configured audio roots plus last-known disc-folder and physical-file observations. Replacement import accepts native JSON and Lotus Notes-compatible CSV files. Incremental new/modified import is native JSON-only because it depends on `DiscIndex`, per-disc `TrackIndex`, and `LastModified`.

The physical audio base paths are optional per-user/per-workstation configuration for the `PRIME`, `2nd SORT`, and `NEW` tiers. A missing key receives its legacy default; an explicitly blank path disables that tier. Staging is displayed as `NEW`; its internal `CD-RIP` compatibility identity and existing physical path do not change. `AudioGenreStorageCatalog` owns logical scopes/root keys and enabled-scope derivation. `AudioStorageRootSynchronizer` updates SQL paths and root `IsEnabled` state by stable key at startup while preserving IDs, scan timestamps, and observations. `AudioFileLocationRepository` excludes disabled roots and observations from the shared UI snapshot, so scans, Folder Tree, matching, and physical actions see only enabled roots while `ALL` retains the complete catalog. Version-6 backup path values are compatibility metadata only: import resolves observations through local root keys and cannot replace the receiving workstation's paths or create workstation profiles.

Audio filesystem integration is catalog-adjacent rather than part of the Domain aggregate:

* Application owns storage-root, disc-scan, observation, status, and snapshot contracts under `src/Application/Filesystem/`.
* Infrastructure owns read-only Windows enumeration, folder/file parsing details, normalized SQL persistence, EF migrations, and native-backup mapping.
* `DiscFolderLocations` associates a physical folder occurrence with a catalog disc through parsed unique `DiscIndex`; several occurrences per disc are normal.
* `AudioFileLocations` belongs only to a `DiscFolderLocation`. It has no catalog `TrackId`; an optional filename number is display/order metadata only.
* Every FLAC beneath the nearest recognized disc folder, including subfolders, belongs to that disc occurrence. No title, composer, tag, position, or filename-similarity heuristic may infer or persist a catalog-track association. Application may transiently score retained filename candidates against the selected catalog composer, title, and opus solely to choose an ordinary playback starting point.
* Windows enumeration treats a missing configured genre directory as a successful empty category only when its parent storage directory is reachable. It remains read-only and does not create the category directory; an unavailable parent or enumeration failure remains a root failure.
* `AudioLocationSnapshot` supplies one immutable/session-safe last-known SQL snapshot to Folder Tree and the editor. Main-window browser initialization never awaits Folder Tree preparation; filepath snapshot loading is forced off the WPF dispatcher, and preparation captures its workspace so late completion cannot change the selected view. The indeterminate preparation surface remains animated and navigation stays available. Opening either surface performs no filesystem verification. After window publication, the WPF composition root launches the same executable in hidden startup-worker mode at Idle priority. Application `AudioLocationStartupScanService` runs only inside that helper, owns the complete configured-root scan, emits typed progress/failure/cancellation state, and continues independent roots after contained failure. The interactive process uses `OutOfProcessAudioLocationStartupScanService`, coalesces progress below input priority, refreshes its immutable snapshot once after terminal worker state, and kills the worker on shutdown. Presentation disables and rejects every manual filepath refresh while the worker is running.
* `AudioLocationSnapshotPublisher` is Application-owned post-commit orchestration. Repositories and `CadenzaBackupService` complete durable work without refreshing the read snapshot. Editors/import coordinators and `AudioLocationMaintenanceService` publish only after commit; publication failure is a nonfatal warning and never turns a saved mutation into a persistence failure or retry. Warning observers are isolated individually so an observer failure cannot escape or suppress later observers.
* `AudioFileLocationRepository` owns transactional cleanup of explicitly selected stale/missing SQL observations. It revalidates stable root/path/observed-Disc-ID evidence and current status inside the transaction; folder deletion cascades to child file observations, while stale/missing children beneath active folders may be removed independently. No cleanup path depends on a filesystem collaborator or deletes catalog rows.
* `LibraryDataScopeClassifier` is pure Application policy over an immutable `AudioLocationSnapshot`. It returns `Disc.Id` membership for `PRIME`, `NEW`, `2nd SORT`, and `ALL`, selected-role context, and unresolved-evidence eligibility without repositories, filesystem access, WPF, or mutable state. Only `Known` is active; `Unverified`/`Stale`/`Missing` are unresolved; no-known-location catalog discs fall back to `NEW`; all unresolved evidence is available to `NEW > Unknown`.
* `CatalogTrackTierConfidenceIndex` is separate pure Application policy over the same immutable snapshot. It groups active `Known` file candidates by disc and storage role, prepares each encountered candidate set lazily, and reuses normalized filename, key, work-number, and catalog-scheme evidence across catalog tracks for that disc/role. `CatalogAudioFileCandidateMatcher` remains the single scoring policy and preserves its raw-candidate entry point for one-off playback resolution. The index caches transient confident roles per catalog Track ID, performs no I/O, and creates no persisted catalog-track/file association. A limiting ordinary view omits a track only when confidence exists elsewhere but not in the selected role; selected-role confidence keeps it, no confidence anywhere keeps it uncertain, and `ALL` remains complete.
* Presentation filters only ordinary browsing consumers. `LibraryRowsLoader` carries scope in cache/request identity, constructs/caches the disc-plus-track projection off the WPF dispatcher, filters stream/final/search/count/current-scope preload rows, and remembers complete candidate/visible row identities for each visible load request; background preload cannot establish that baseline. Query services remain global for editing and lookup, and Folder Tree remains disc-based. The loader publishes one complete visible result. A terminal startup-scan notification waits for any older visible scope load, re-evaluates the latest snapshot, skips unchanged membership, and preserves current rows during a necessary replacement. Generation/current-request/cancellation checks prevent old scope or snapshot work from publishing.
* `AudioGenreStorageCatalog` defines one storage scope for each of the 18 canonical genres. Presentation owns a reusable Folder Tree workspace per genre plus a distinct `AllMusic` workspace. Aggregate physical panes contain the 18 concrete roots for one storage role; projected rows retain concrete root identity and prefix genre-relative grouping. All panes remain present. Scoped modes publish active physical rows only in the pane matching their selected role; nonmatching physical panes are empty, while `ALL` publishes every role. Scoped `Unknown` combines relevant catalog gaps with eligible `Stale`/`Missing` evidence. Only active or detached prepared workspaces reproject versioned snapshot/scope changes on the UI context. Running startup progress has a separate event from filepath-location changes, is coalesced at WPF background dispatcher priority, and applies only newly completed root results. One terminal location change rebuilds the active projection. Dispatcher affinity uses dispatcher/thread identity rather than `SynchronizationContext` object identity. Root-specific scan issues remain on their physical pane. WPF code-behind owns only peer-window, drag/drop, and modal-preview mechanics.
* Application owns explicit file-manager and external-audio-player contracts plus pure catalog-to-filename candidate scoring. Infrastructure validates command-time Windows paths, shell-opens a selected disc folder or a physical file's containing folder with no arguments, and separately invokes Windows shell-open for one exact physical FLAC so the workstation's default `.flac` application is respected. A shell-open call that returns without an exception is a successful Windows handoff even when Windows reuses an existing application and returns no new process wrapper; direct launches remain stricter. Presentation owns selection eligibility, scope-aware retained-occurrence resolution for disc-scoped catalog actions, Folder Tree navigation/selection, and truthful handoff status. Scoped playable catalog actions resolve only within the selected storage role; `ALL` supplies every retained role to candidate scoring. The resolver selects the earliest strongest credible composer/title/opus filename candidate across the active scope; root priority orders equal scores and the first-file fallback. Explicit numeric or letter-first work identifiers and definite musical keys are structured evidence: conflicts veto a candidate, while missing evidence remains neutral. German `B-Dur`/`B-Moll` normalize to English B-flat and German `H` to English B-natural. Its typed target metadata distinguishes credible matching from fallback and reports whether the disc spans active storage roles. The main status line uses that metadata to warn only for uncertain scattered-disc selection in limiting tiers and to identify successful first-file playback fallback. `Open folder` remains occurrence-oriented and uses the first preferred eligible folder. Resolution uses the shared SQL snapshot only, stores no match, and never infers a catalog-work/file relationship; no process starts from open, selection, scan, or editor navigation.
* Application `ManagedNotesService` owns deterministic rendering, create/replace/blocked planning, and fail-fast batch result policy. Infrastructure owns streamed marker/hash inspection, same-directory staging, evidence revalidation, and atomic file publication. Managed notes are folder-side artifacts only: they never enter SQL location entities, native backup payloads, catalog save/import, or catalog-track/file associations.
* Application-wide text scaling is local Presentation/WPF state. `TextSizeSettingsViewModel` persists the additive offset; the WPF composition root updates semantic dynamic resources. Fixed glyph sizes remain explicit.
* `AudioFolderTransformationPlanner` owns pure forward/reverse folder-name planning and fail-closed validation. `WindowsAudioFolderTransformationInspector` supplies read-only sibling, reparse-point, descendant-inventory, timestamp, size, and root-boundary observations through an Application interface.
* Presentation aggregates selected physical rows into unique disc folders, displays ready/blocked evidence with a labeled reason for blocked entries, and submits every ready entry directly through `Perform rename`. The preview ViewModel owns the complete source-folder/file grouping, selected-folder filter, and explicit ready/blocked detail text; XAML hides the per-folder detail form while no folder is selected, and WPF code-behind owns only the repeated-row-click gesture that clears selection. The preview footer contains the execution guidance; there is no additional confirmation service or dialog. Presentation delegates all execution and recovery policy to Application.
* `AudioFolderTransformationExecutionService` serializes operations and owns whole-batch revalidation, deterministic fail-fast ordering, target verification, recovery decisions, and reverse eligibility. An incomplete journal blocks another rename; recovery may finalize only a fingerprint-verified target and never starts or repeats a rename.
* Infrastructure separates same-parent Windows mutation (`WindowsAudioFolderMutationAdapter`) from durable SQL journal/location persistence (`AudioFolderOperationRepository`). The repository reconciles `DiscFolderLocations` and their `AudioFileLocations` in the same transaction that completes a verified journal entry.
* Backup import changes SQL only and never calls filesystem enumeration or mutation adapters.

CSV source files are:

* Windows-1252 encoded
* semicolon-delimited
* quoted

CSV replacement import supports both headered Lotus Notes-compatible files and headerless legacy v1 SQL export files. Headerless rows are interpreted as `CDkey;composer;opus;title;conductor;orchestra;genre;notes;FiledAs;artist;LastModified`, and literal SQL `NULL` values are treated as empty.

Important identity rules:

* `Disc.Id` is the internal primary key.
* `Disc.DiscIndex` is the unique user-visible catalog number shown as `CD`.
* `Disc.FiledUnder` is disc-level catalog metadata, not track-level metadata.
* `Disc.Media` and audio-format metadata are disc-level catalog metadata. `Media` defaults to `CD`; format/sample-rate plus the applicable lossless bit-depth or lossy codec/bit-rate fields are meaningful when `Media` is `File` or `BluRay`. `CD` clears them.
* `Track.TrackIndex` is a stable per-disc backup/import identity. It starts at 1 for each disc and is assigned by CSV/full replacement import and repository save paths when missing.
* Tracks reference `Disc.Id`, not `Disc.DiscIndex`.
* Normal application-created `DiscIndex` values come from `DiscIndexAllocator`, which maintains an Infrastructure-owned persisted high-water mark in `CatalogState`.
* Normal deletes do not reduce or reuse the next `DiscIndex`.
* Full replacement import resets the high-water mark to `MAX(imported DiscIndex) + 1` for CSV or to the greater of backup `NextDiscIndex` and imported maximum for native JSON.
* `Disc.LastModified` and `Track.LastModified` are persistence metadata stamped by `CadenzaDbContext` on modified discs/tracks and on added discs/tracks when no timestamp was supplied. Native backup restore and incremental import preserve supplied timestamps.
* Native backup format version 6 stores configured audio roots, disc-folder observations, and disc-owned physical-file observations. Version 5 stores `Media` and audio-format metadata on discs. Version 4 stores `FiledUnder` on discs. Version 3 replacement import is still accepted and converts legacy track-level `FiledUnder` values to the disc.
* Corrected version 6 is the first supported filepath payload. The rejected pre-release version-6 track/file association shape is intentionally unsupported.
* Incremental version-6 import applies one complete filesystem inventory for each disc participating through an added or updated catalog track. Versions 3-5 supply an empty filesystem inventory for participating discs; unaffected discs remain untouched.
* Native JSON and CSV replacement import honor explicit disc media values. Notes-based `download`/`FLAC` inference only applies when media is missing or blank, and infers `File` + `Lossless`.
* The former `Classic` genre is normalized to `Classical` for new data. Import/editor/EF parsing accepts both spellings; no SQL in-place data migration is part of this rename.
* The installer does not ship `appsettings.json`. Runtime database configuration is loaded only from `%APPDATA%\visualtech.dk\Cadenza\appsettings.json`. If no connection is configured, startup opens Database Setup before any database connection attempt; the LocalDB string is only a prefilled suggestion.
* Database Setup defaults to Windows Authentication, encrypted transport, and trusting the server certificate. The latter keeps LocalDB and self-signed SQL Server installations usable without certificate administration.
* Installer publishing is intentionally fixed to the self-contained `win-x64` runtime.

Important display/state rules:

* Unknown enum values are internal-only.
* UI should display blank instead of `Unknown` where appropriate.
* View/category names are persisted in UI state and column-width settings, so renaming them requires care.

## Verification

Preferred build after meaningful code changes:

```powershell
dotnet build "Cadenza Music Library.slnx" /nodeReuse:false -p:UseSharedCompilation=false
```

Preferred complete non-UI test run after behaviour changes:

```powershell
dotnet test tests\Cadenza.Tests\Cadenza.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false
```

Warn the project owner and wait until the computer is free before running `Phase2WpfUiAutomationTests`, `Phase3PerformanceSmokeTests`, or an unfiltered command that includes either FlaUI collection.

If the running app locks output DLLs:

```powershell
dotnet build src\Cadenza\Cadenza.csproj -p:OutDir=C:\Tmp\CadenzaBuild\ /nodeReuse:false -p:UseSharedCompilation=false
```
