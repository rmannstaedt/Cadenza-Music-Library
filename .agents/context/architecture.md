# Architecture

Cadenza is a WPF .NET 11 desktop application using MVVM with Clean/Layered Architecture and SOLID design principles.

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

`App.xaml.cs` selects the runtime role and owns WPF start and shutdown. `CadenzaHostFactory` composes interactive, setup, replacement, encoding verification, and fake UI-test roles. The worker is a private child without a generic host. It verifies the parent process, job membership, and existing SQL writer claim before scanning. Presentation construction stays divided into `FolderTreeWorkspaceFactory`, `DiscEditorWorkspaceFactory`, and `MainWindowWorkspaceFactory`. Editor lookup filtering belongs to `EditorLookupSuggestionsViewModel`. Backup, workstation-settings, and help/about actions retain separate Presentation contracts.

The WPF executable's `DataGridRowsViewManagerBase<TRow>` owns stable mechanics shared by the ordinary and Folder Tree result grids: single-row/current-cell completion, viewport measurement, topmost-visible-row discovery, page sizing, and measured first/last-row placement. Its composed `DataGridPositioningCoordinator<TRow>` owns request generations, cancellation, layout/container event advancement, idle-state confirmation, exact-target late-`RequestBringIntoView` suppression, and automation-visible completion. The composed pure `DataGridVerticalNavigation` resolver defines the common Up/Down/Page Up/Page Down/Home/End and Ctrl boundary contract. `LibraryRowsGridViewManager` retains catalog range selection, horizontal scrolling, and flat/grouped context policy; `FolderTreeRowsGridViewManager` retains nested physical grouping and the separately verified group-at-top `List files` operation. The latter temporarily adds real trailing extent to the virtualizing items panel rather than to a data row, because recycled row margins are not part of WPF's reliable scroll range.
* inward-pointing dependencies
* WPF code-behind only for WPF-specific mechanics

Practical rule: before adding or moving code, ask which layer owns the responsibility. If the answer is unclear, stop and clarify the design before implementing.

## Layers

SQL catalog admission checks one writable workstation profile. The local operation lease serializes writes that can change filepath truth. An unresolved journal defers those writes until the original root is available and verified. The Windows credential adapter resolves protected settings for the interactive and maintenance roles. The scan worker receives only its admitted connection over the private pipe.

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
* `IDiscReader` supplies browse, managed-notes, and startup reads. `IDiscRepository` extends it with catalog writes and their preflight checks. The interactive host resolves both to one Infrastructure repository.
* `AudioFileLocationRepository` captures catalog, inventory, and repair evidence within one serializable SQL snapshot. Infrastructure interprets stored backup and placement evidence after commit. `CatalogRepairIssueProjector` in Application assigns the current metadata and destination repair diagnostics shared by Folder Tree and the main error box.
* `FolderTreeEditorTargetResolver` owns the choice of a saved track and the diagnostic for a physical file or repair row. `MainWindowViewModel` owns the unsaved-draft decision and the editor window lifecycle.
* `DiscIndexAllocator` in Infrastructure owns persisted `DiscIndex` high-water-mark allocation and reset mechanics.
* `DbContextRetryExecutor` in Infrastructure ensures every explicit EF Core execution-strategy attempt receives a fresh `CadenzaDbContext`; repository and backup operations remain responsible for fresh entity graphs and idempotent outcome handling.
* `LibraryBrowserViewModel` owns selected view, navigation tree state, live search text/debounce, result `ICollectionView` grouping/sorting, selected row, cross-scope catalog-identity handoff, and cancellation of request-specific row work superseded by newer view/search state. A scope change captures the outgoing row identity; exact identity wins in the destination (and must exist in complete-catalog `ALL`), a surviving `Disc.Id` falls back to its first visible entry, and an absent disc leaves selection clear while requesting a WPF viewport reset to the top and publishing a truthful destination-tier message.
* `LibraryRowsLoader` owns complete-result row loading, atomic visible publication, requested-view scope-membership comparison, row cache, and background preload. While the shared snapshot is pending, the unsearched Music index can use `EfCoreLibraryViewRowSource` to read eligible tracks and competing-tier filename evidence from the existing SQL tables. `CadenzaQueryService` reuses `CatalogTrackTierConfidenceIndex` and the Music index projector. Folder Tree preparation publishes the full snapshot. The loader compares the early Music index membership against all catalog tracks in that snapshot. Other scoped views retain complete candidate and visible identities for the same comparison. A newer snapshot waits for older visible scope loads before comparing membership. An unchanged set keeps the current collection. A change replaces the result atomically. Navigation cancels superseded loads through projection and publication, and background preload never publishes visible rows.
* `MusicIndexDisplayOrder` in Application owns the default unsearched Music index keys. Infrastructure stores one derived position per track and replaces affected discs' positions in the catalog transaction. `EfCoreLibraryViewRowSource` joins current track revisions with positions for the requested comparison version, and Presentation reuses verified order when building the default groups. Missing, stale, or ambiguous order evidence uses the normal collection sort. The WPF host schedules the bounded rebuild after workspace initialization. The backup carries the source catalog fields needed to regenerate positions.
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

SQL genre definitions have stable track keys and active or retired state. GenreStore checks reviewed effects under the filepath SQL lock and writes definitions, sources, track reassignment and a receipt atomically. AudioStorageRoots keep their observation identities. GenreSourceBindings associate a source with a genre when assigned. Application derives ownership for nested paths and publishes a catalog snapshot to navigation, editing and Folder Tree.

SQL Server is the persistence store.

CSV import is seed/import input only.

Native full-library format 8 preserves portable disc and track identities, genre definitions, optional source associations, and the supported SQL filepath index. Replacement accepts versions 3–8 and legacy CSV. The Application incremental planner distinguishes content edits from Disc ID changes, track moves, and reused track numbers. Legacy matches to existing catalog numbers need review. Infrastructure verifies the approved input and SQL baseline and commits rows with an idempotent receipt.

Manage Genres owns explicit full source paths and tier assignments. Startup preserves committed bindings and adopts the former intake once when ownership is clear. Fresh catalogs keep historical placeholders inactive. SQL enforces unique paths among enabled sources, and inactive bindings preserve observations across reviewed handovers. The workspace and worker both follow the committed SQL bindings.

SQL also owns catalog-wide tier labels and an optional stable genre/spacer order. Presentation projects those settings into navigation and diagnostics. Limiting tiers project the genres with enabled bindings from the startup inventory or the newest confirmed management inventory. ALL projects the complete catalog. The local UI profile stores the Manage Genres window size. Its tabs reuse the same review and commit paths for tier names, genre order, and sources. Inactive source summaries group by role and Windows path within each genre or the unassigned list. Application resolves CSV folder assignments against the current catalog and prepares the source review. Infrastructure reads and writes the source CSV and revalidates the review under the filepath lock. The shared transaction also lets Reset apply its preset definitions, track dispositions, and presentation settings.

Audio filesystem integration is catalog-adjacent rather than part of the Domain aggregate:

* Application owns storage-root, disc-scan, observation, status, and snapshot contracts under `src/Application/Filesystem/`.
* Infrastructure owns read-only Windows enumeration, folder/file parsing details, normalized SQL persistence, EF migrations, and native-backup mapping.
* `DiscFolderLocations` associates a physical folder occurrence with a catalog disc through parsed unique `DiscIndex`; several occurrences per disc are normal.
* `AudioFileLocations` belongs only to a `DiscFolderLocation`. It has no catalog `TrackId`; an optional filename number is display/order metadata only.
* Every FLAC beneath the nearest recognized disc folder, including subfolders, belongs to that disc occurrence. No title, composer, tag, position, or filename-similarity heuristic may infer or persist a catalog-track association. Application may transiently score retained filename candidates against the selected catalog composer, title, and opus solely to choose an ordinary playback starting point.
* Windows enumeration treats an absent inherited genre directory as an empty scan only when its parent is reachable. Explicit sources use their full paths. Enumeration failures retain the last successful observations.
* `AudioLocationSnapshot` reads a complete SQL state in a serializable transaction and atomically publishes a versioned immutable read model. Infrastructure enters a shared transaction-owned SQL application lock before the first snapshot query. Scan reconciliation enters the same catalog-scoped lock exclusively before its first query. Filesystem enumeration stays outside the SQL lock. Application compares complete sets of unique physical track numbers across split or intact disc folders. Within a currently verified disc folder, Application can also match the complete missing set by work, movement, and compatible performer credits. The SQL reconciliation transaction retires eligible missing path observations after a match. Presentation marshals updates and projects the captured Folder Tree scope outside blocking UI work. Prepared and detached panes receive updates without reopening the views. `FolderTreeProjector` uses catalog identity for disc titles even when physical genre membership differs.
* `AudioLocationSnapshotPublisher` is Application-owned post-commit orchestration. Repositories and `CadenzaBackupService` complete durable work without refreshing the read snapshot. Editors/import coordinators and `AudioLocationMaintenanceService` publish only after commit; publication failure is a nonfatal warning and never turns a saved mutation into a persistence failure or retry. Warning observers are isolated individually so an observer failure cannot escape or suppress later observers.
* `AudioFileLocationRepository` owns transactional cleanup of explicitly selected stale/missing SQL observations. It revalidates stable root/path/observed-Disc-ID evidence and current status inside the transaction; folder deletion cascades to child file observations, while stale/missing children beneath active folders may be removed independently. No cleanup path depends on a filesystem collaborator or deletes catalog rows.
* `LibraryDataScopeClassifier` is pure Application policy over the immutable location snapshot. It resolves Disc.Id membership and selected-role context for PRIME, NEW, 2nd SORT, and ALL. Only Known evidence is active. Catalog discs without an active location fall back to NEW. Unknown is built independently from unmatched audio observations.
* `CatalogTrackTierConfidenceIndex` is separate pure Application policy over the same immutable snapshot. It groups active `Known` file candidates by disc and storage role, prepares each encountered candidate set lazily, and reuses normalized filename, key, work-number, and catalog-scheme evidence across catalog tracks for that disc/role. `CatalogAudioFileCandidateMatcher` remains the single scoring policy and preserves its raw-candidate entry point for one-off playback resolution. The index caches transient confident roles per catalog Track ID, performs no I/O, and creates no persisted catalog-track/file association. A limiting ordinary view omits a track only when confidence exists elsewhere but not in the selected role; selected-role confidence keeps it, no confidence anywhere keeps it uncertain, and `ALL` remains complete.
* Presentation filters only ordinary browsing consumers. `LibraryRowsLoader` carries scope in cache/request identity, constructs/caches the disc-plus-track projection off the WPF dispatcher, filters stream/final/search/count/current-scope preload rows, and remembers complete candidate/visible row identities for each visible load request; background preload cannot establish that baseline. Query services remain global for editing and lookup, and Folder Tree remains disc-based. The loader publishes one complete visible result. A terminal startup-scan notification waits for any older visible scope load, re-evaluates the latest snapshot, skips unchanged membership, and preserves current rows during a necessary replacement. Generation/current-request/cancellation checks prevent old scope or snapshot work from publishing.
* The active SQL genre definitions supply the genre scopes. Presentation owns one Folder Tree workspace per active genre plus `AllMusic`. FILES and MISSING project the concrete roots of the selected tier and genre. `ALL` combines enabled roles, with role identity in folder grouping. A successful scan can confirm missing file observations. An unavailable root places its last-known files in MISSING using the availability recorded in the snapshot or scan issues. A missing root contributes an automatic warning in FILES when the snapshot has a saved audio file under that root. Other scan errors remain visible. The projection retains the stored observations for recovery and confirmed-missing cleanup. Presentation preserves the existing FILES pane keys, shows MISSING only when its projection has rows, and republishes current rows in active or detached workspaces. Startup progress is coalesced on the WPF dispatcher. One terminal SQL snapshot publication rebuilds the active location projection. Dispatcher affinity uses thread identity. WPF code-behind owns peer-window, drag/drop, modal-preview, and grid-header mechanics.
* The regular scan stores loose FLACs and unmatched numbered paths in `UnmatchedAudioLocations` inside the same transaction as known observations. The shared snapshot publishes the last successful evidence for each source. Folder Tree uses it for the conditional tier-wide Unknown tab, with ALL combining enabled sources. Native replacement clears this cache for the next scan to rebuild.
* Application owns explicit file-manager and external-audio-player contracts plus pure catalog-to-filename candidate scoring. Infrastructure validates command-time Windows paths, shell-opens a selected disc folder or a physical file's containing folder with no arguments, and separately invokes Windows shell-open for one exact physical FLAC so the workstation's default `.flac` application is respected. A shell-open call that returns without an exception is a successful Windows handoff even when Windows reuses an existing application and returns no new process wrapper; direct launches remain stricter. Presentation owns selection eligibility, scope-aware retained-occurrence resolution for disc-scoped catalog actions, Folder Tree navigation/selection, and truthful handoff status. Scoped playable catalog actions resolve only within the selected storage role; `ALL` supplies every retained role to candidate scoring. The resolver selects the earliest strongest credible composer/title/opus filename candidate across the active scope; root priority orders equal scores and the first-file fallback. Explicit numeric or letter-first work identifiers and definite musical keys are structured evidence: conflicts veto a candidate, while missing evidence remains neutral. German `B-Dur`/`B-Moll` normalize to English B-flat and German `H` to English B-natural. Its typed target metadata distinguishes credible matching from fallback and reports whether the disc spans active storage roles. The main status line uses that metadata to warn only for uncertain scattered-disc selection in limiting tiers and to identify successful first-file playback fallback. `Open folder` remains occurrence-oriented and uses the first preferred eligible folder. Resolution uses the shared SQL snapshot only, stores no match, and never infers a catalog-work/file relationship; no process starts from open, selection, scan, or editor navigation.
* Application `ManagedNotesService` owns deterministic rendering, create/replace/blocked planning, and fail-fast batch result policy. Infrastructure owns streamed marker/hash inspection, same-directory staging, evidence revalidation, and atomic file publication. Managed notes are folder-side artifacts only: they never enter SQL location entities, native backup payloads, catalog save/import, or catalog-track/file associations.
* Application-wide text scaling is local Presentation/WPF state. `TextSizeSettingsViewModel` persists the additive offset; the WPF composition root updates semantic dynamic resources. Fixed glyph sizes remain explicit.
* `AudioFolderTransformationPlanner` owns pure forward/reverse folder-name planning and fail-closed validation. `WindowsAudioFolderTransformationInspector` supplies read-only sibling, reparse-point, descendant-inventory, timestamp, size, and root-boundary observations through an Application interface.
* Presentation aggregates selected physical rows into unique disc folders, displays ready/blocked evidence with a labeled reason for blocked entries, and submits every ready entry directly through `Perform rename`. The preview ViewModel owns the complete source-folder/file grouping, selected-folder filter, and explicit ready/blocked detail text; XAML hides the per-folder detail form while no folder is selected, and WPF code-behind owns only the repeated-row-click gesture that clears selection. The preview footer contains the execution guidance; there is no additional confirmation service or dialog. Presentation delegates all execution and recovery policy to Application.
* `AudioFolderTransformationExecutionService` owns whole-batch revalidation, deterministic fail-fast execution, verification, recovery, and reverse eligibility. Recovery inspects the original binding, exact paths, catalog identity, and full inventory. Uncertain evidence keeps the journal unresolved and blocks conflicting work. Recovery never moves folders.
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
* Native format 8 adds managed genre definitions, explicit source associations and Unassigned. Format 7 preserves portable disc and track identities. Format 6 stores configured audio roots, disc-folder observations, and disc-owned physical-file observations. Version 5 stores `Media` and audio-format metadata on discs. Version 4 stores `FiledUnder` on discs. Version 3 replacement import is still accepted and converts legacy track-level `FiledUnder` values to the disc.
* Corrected version 6 is the first supported filepath payload. The rejected pre-release version-6 track/file association shape is intentionally unsupported.
* Incremental version-6 import applies one complete filesystem inventory for each disc participating through an added or updated catalog track. Versions 3-5 supply an empty filesystem inventory for participating discs; unaffected discs remain untouched.
* Native JSON and CSV replacement import honor explicit disc media values. Notes-based `download`/`FLAC` inference only applies when media is missing or blank, and infers `File` + `Lossless`.
* The former `Classic` genre is normalized to `Classical` for new data. Import/editor/EF parsing accepts both spellings; no SQL in-place data migration is part of this rename.
* The installer does not ship `appsettings.json`. Runtime database configuration is loaded only from `%APPDATA%\visualtech.dk\Cadenza\appsettings.json`. If no connection is configured, startup opens Database Setup before any database connection attempt; the LocalDB string is only a prefilled suggestion.
* Database Setup defaults to Windows Authentication. A new remote endpoint requires encrypted, certificate-validated SQL. LocalDB and previously saved endpoints retain their configured defaults. The modal session cancels active probes on close and only its verified success can write settings.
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

## Catalog repair and verification

Application owns replacement preparation, destination genre rules, and immutable evidence contracts. Infrastructure commits recoverable restore evidence and genre outcomes alongside the catalog. Native v7 carries original repair values in its existing fields, and restored observations require local verification. Presentation uses the published evidence to scope ERRORS and target genre-cache invalidation. The main-window sidebar combines storage warnings and tier-and-genre repair alerts from the current snapshot independently of navigation. The existing deferred startup load supplies that snapshot even when an ordinary ALL view is active. The private worker protocol carries bounded updated and repair-needed counts with terminal warnings. The desktop derives cache changes from SQL snapshots even if a worker acknowledgement is lost.
