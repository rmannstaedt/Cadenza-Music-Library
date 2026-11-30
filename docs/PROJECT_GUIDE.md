# Cadenza Project Guide

## Architecture Overview

Cadenza is a WPF .NET 11 desktop application using MVVM with Clean/Layered Architecture and SOLID design principles. Building from source requires the .NET 11 SDK.

The solution and all source projects, assemblies, namespaces, type names, XAML references, automation IDs, assets, publish profiles, scripts, and test identifiers use Cadenza. The executable project src\Cadenza\Cadenza.csproj builds Cadenza.exe with RootNamespace=Cadenza. WPF startup copies only missing legacy settings through Presentation UserSettingsDirectory, then reads canonical configuration with legacy-key fallback. Normal startup acquires both current and legacy production mutexes. New backups identify Cadenza and use .cadenza.json; the JSON schema, SQL tables/columns/migration IDs, and persisted catalog/view identities stay unchanged. Managed notes accept both marker/filename generations and revalidate the chosen target path before publication. The installer AppId remains stable.

These are project requirements. Keep the design simple, explicit, and resistant to drift. Classes should have clear responsibilities, dependencies should point inward, and WPF mechanics should not become business logic.

## Checkout Layout

Open Cadenza Music Library.slnx at the repository root. Visual Studio groups production projects under src and the test project under tests. Source project directories are src/Cadenza, src/Domain, src/Application, src/Infrastructure, and src/Presentation; tests live under tests/Cadenza.Tests.

The executable project keeps App.xaml at its root and groups files by responsibility: Windows for window XAML/code-behind, Controls for FolderTreePane, Mechanics for input/grid/viewport helpers, Services for WPF adapters, Configuration for local configuration helpers, and Startup for process/startup composition collaborators. Assets/Icons and Properties/PublishProfiles remain project-relative.

The root Directory.Build.props still supplies the shared version metadata to all six projects. Build/run/EF commands below use repository-relative project paths. Installer and Visual Studio publishing both target the root artifacts directory. Reopen the solution after a checkout move so Visual Studio reloads project locations.

## Documentation Map

- `README.md`: short repository overview, structure, and build command.
- `AGENTS.md`: concise entry point for coding agents.
- `docs/PROJECT_GUIDE.md`: human-facing project guide.
- [Architecture guide](ARCHITECTURE.md) for project boundaries, the catalog model, and runtime workflows.
- `docs/USER_GUIDE.md`: end-user guide for browsing, searching, editing, deleting, importing, and database setup.
- `docs/INSTALLATION.md`: installation guide, SQL Server setup notes, and installer build instructions.
- `docs/business-rules.md`: stable catalog, persistence, import/export, and delete rules.
- `docs/ui-behaviour.md`: user-visible WPF behaviour requirements.
- `docs/quality-requirements.md`: performance and quality requirements.
- `.agents/context/*`: architecture, durable decisions, compact status, and handoff context for AI-assisted work.
- `.agents/standards/*`: project standards for architecture, coding, and UI mechanics.
- `.agents/prompts/onboarding.md`: onboarding prompt for future AI-assisted sessions.
- `.agents/skills/*`: task-specific local workflows for documentation, review, planning, architecture review, and handoff generation.

For the current architecture decision summary, see `.agents/context/architecture.md`.

Projects:

- `Cadenza.Domain`: domain entities and enums only.
- `Cadenza.Application`: use-case services, abstractions, validation, options, and application DTOs.
- `Cadenza.Infrastructure`: EF Core SQL Server persistence, migrations, CSV/native backup import, filesystem enumeration, and repository implementation.
- `Cadenza.Presentation`: WPF view models, commands, UI state persistence, layout helpers.
- `Cadenza`: WPF executable project and composition root, producing `Cadenza.exe`. It wires dependencies and owns `App.xaml`, `MainWindow.xaml`, and code-behind for view-specific behavior.
- `Cadenza.Tests`: automated tests using xUnit v3, FluentAssertions, FlaUI UI automation, and performance smoke tests.

Dependency direction:

- Domain depends on nothing else in the solution.
- Application depends on Domain.
- Infrastructure depends on Application and Domain.
- Presentation depends on Application and Domain.
- The WPF executable may reference all layers because it is the composition root.

## Coding Conventions

- Keep Domain persistence-agnostic. Do not add EF attributes or WPF/UI dependencies to Domain entities.
- Keep Application independent from Infrastructure and Presentation.
- Put repository interfaces and service abstractions in Application.
- Put EF Core, SQL Server, CSV parsing, migrations, and external implementation details in Infrastructure.
- Put WPF-specific types and view behavior in Presentation or the WPF executable.
- Prefer small, bounded classes with one clear reason to change.
- Prefer composition over inheritance unless shared behavior is concrete and narrow.
- Keep interfaces narrow and use-case focused.
- Add abstractions only when they clarify ownership, isolate dependencies, or remove real duplication.
- Before adding or moving code, identify which layer owns the responsibility.
- Use base classes sparingly. Current accepted base classes:
  - `ObservableObject` for property change notification.
  - `ModelBackedViewModel<TModel>` for editor view models that wrap Application edit models.
  - `DataGridRowsViewManagerBase<TRow>` plus its composed `DataGridPositioningCoordinator<TRow>` and pure `DataGridVerticalNavigation` resolver for stable selection/current-cell, viewport measurement, layout/container-driven realization, standard vertical navigation, request generation/cancellation, and first/last-row mechanics shared by the ordinary and Folder Tree grids. View-specific grouping, catalog range/horizontal behavior, and Folder Tree's verified `List files` group-at-top workflow remain in the derived managers.

## Design Drift Checks

Before accepting a change, check:

- Does each changed class still have one clear reason to change?
- Did any dependency start pointing outward across the intended layer boundary?
- Did WPF code-behind gain business, validation, persistence, or projection logic?
- Did repositories gain UI grouping/display behavior?
- Did Application gain EF, SQL Server, WPF, or file-system UI state details?
- Did a new abstraction make the code simpler, or only more indirect?

## Important Invariants

- `Disc.Id` is the internal database primary key.
- `Disc.DiscIndex` is the required unique catalog number shown as `CD`.
- `Disc.FiledUnder` is disc-level catalog metadata.
- `Disc.Media` and audio-format metadata are disc-level catalog metadata; the format-dependent audio fields apply when media is `File` or `BluRay`, while `CD` clears them.
- `Track.DiscId` references `Disc.Id`, not `Disc.DiscIndex`.
- Normal application-created disc numbers are allocated from a persisted high-water mark and are not reused after deletes.
- Full replacement import is the exception: it recreates the SQL catalog from JSON or CSV and resets the next disc number from the imported catalog.
- Unknown enum values are internal only; UI should display blank instead of `Unknown`.
- Active SQL genre definitions supply editor choices and library navigation. Stable genre keys preserve track associations and saved view preferences across renames.
- CSV import is seed/import input only. SQL Server is the persistence store.
- CSV source encoding is Windows-1252.
- Disc genres usually show one data row per disc.
- Composition genres usually show track-level rows.
- The navigation tree is the source of selected views.
- The default experience is overview-first; the editor window opens only via edit commands.

## Subsystem Summaries

### Domain

Contains:

- `Disc`
- `Track`
- `DiscQuality`
- `DiscMedia`
- `DiscFileFormat`
- `TrackGenre`

Domain currently uses simple entities. Avoid adding persistence or UI behavior here.

### Application

Contains:

- Service abstractions: repositories, import, database migration, query/edit services.
- `IDiscReader` supplies catalog reads to browse, managed-notes, and startup checks. Editing workflows use `IDiscRepository` for aggregate reads and writes. The interactive host binds both contracts to the same `DiscRepository` instance.
- DTOs and edit models.
- Validation.
- Import options.
- `CadenzaEditingService`, the editor use-case facade for save, lookup, selection-edit, and delete workflows.
- `CadenzaDeleteService`, which owns delete planning and execution rules.
- `AudioLocationSnapshotPublisher`, the post-commit publication boundary that refreshes the shared read snapshot without turning publication failure into persistence failure.
- `CatalogRepairIssueProjector` turns captured catalog fields and pending genre placements into repair issues. Native restore shares its disc metadata checks.
- `LibraryViewProjector`, which turns persisted domain data into view rows.

Application owns view projection rules because those rules are business/application behavior, not SQL behavior.

### Infrastructure

Contains:

- `CadenzaDbContext`
- EF Core migrations.
- `DiscRepository`
- `CsvMusicImportService`
- EF database migrator.

`DiscRepository` should stay persistence-focused. Avoid putting UI grouping, column, or display rules here.
`AudioFileLocationRepository` captures roots, catalog fields, physical observations, and restore and move evidence in one serializable transaction under the shared filepath lock. After commit, it decodes the captured SQL evidence and passes it to the Application repair projector.
Selection editing uses a repository batch update so selected track changes, related disc metadata updates, and optional new destination disc creation are committed or rolled back together.
Adding a track while disc editing is enabled likewise uses one repository save boundary so the disc update and track insert cannot commit separately.
`DiscIndexAllocator` owns `CatalogState`, the Infrastructure-owned persistence bookkeeping for the next user-visible `DiscIndex`; it is not a Domain entity because it is not music catalog content.

### Presentation

Contains:

- MVVM view models.
- UI commands.
- UI settings persistence.
- Grid layout and navigation catalog helpers.
- UI render scheduling abstraction used by view models that need render/batch coordination.

Current main view model split:

- `MainWindowViewModel`: coordination shell.
- `LibraryBrowserViewModel`: navigation, selected view, live search text/debounce, grouping, selected-row state, and exact-row/same-disc/absent-disc selection handoff across data-scope changes.
- `LibraryRowsLoader`: complete-result row loading, atomic visible publication, disc/track scope-projection comparison, row cache, and background preload.
- `LibraryColumnLayoutViewModel`: result grid column visibility, order, width, indentation.
- `DiscEditorWorkspaceViewModel`: detached editor open/close, selected disc/track loading, multi-track selection editing, new/edit modes, and save/close/edit commands.
- `EditorLookupSuggestionsViewModel`: mutable lookup/suggestion state and filtering for the editor's free-form dropdowns.
- `FolderTreeWorkspaceFactory` and `DiscEditorWorkspaceFactory`: cohesive construction policy for the two workspace families. `MainWindowWorkspaceFactory` composes those two roles for the main coordination shell.
- Narrow action contracts separate backup, workstation settings, help/about, and update checking; the WPF executable supplies one concrete implementation per role.

### WPF Executable

Contains:

- `App.xaml.cs`: selects the runtime role, owns WPF startup/shutdown, and invokes the configured use cases. `CadenzaHostFactory` composes the interactive, UI-test, setup, replacement, and encoding-diagnostic hosts.
- `MainWindow.xaml`: WPF view.
- `MainWindow.xaml.cs`: view-specific behavior such as window bounds, DataGrid column resize plumbing, typed jump, browsing-key routing, and main-window command shortcuts.
- `DatabaseSetupWindow.xaml`: startup database setup dialog used when the configured SQL connection cannot be reached.
- `EditorWindow.xaml`: detached editor window for new/edit music workflows, including multi-track selection editing and visually separated disc/track field sections.
- `QuickReferenceWindow.xaml`: modeless, single-instance keyboard and workflow reference opened from the wheel menu.
- `WpfUiRenderScheduler.cs`: WPF dispatcher implementation of Presentation render-yield scheduling.
- `UiTestServices.cs`: UI-test composition path enabled only by `CADENZA_UI_TEST_MODE`.
- `UiTestAudioFolderTransformationExecutionService` records completed fixture approvals in memory so the desktop test host can preview the corresponding reverse rename. The test and production executors share approval validation and ordering through `AudioFolderTransformationPlan`.
- `SingleInstanceApplicationGate`: host-level named-mutex ownership acquired before host/database/filesystem initialization. A second interactive launch reports that Cadenza is already running and exits.
- Separate WPF implementations for backup dialogs, workstation settings, help/about, and update checking.

Code-behind is acceptable for WPF-only view mechanics. It should not contain application logic.

The interactive role acquires the session instance gate and admits the workstation profile before migration, recovery, or root synchronization. Replacement maintenance uses the same writer admission. Setup probes the server and saves workstation settings. Encoding verification reads SQL samples without creating a writer claim. UI automation uses fake user settings, repositories, and external actions. The startup worker is a private child role of the interactive executable. It receives an admitted profile and connection over authenticated local IPC, verifies the existing claim, and builds only its scan/reconciliation dependencies.

## Current Result View Behavior

The left navigation tree is the source of selected views. Selecting a category opens its default `index` child view. The selected tree row remains visibly selected when focus moves away, and clicking the blank area of a tree row selects that row. Display labels may omit redundant prefixes such as `Music:`, but internal view/category keys remain stable.

The result grid is a row-oriented browsing surface:

- Selection is full-row, not cell-based, and supports multi-selection for selection editing.
- Header-click sorting is available for visible columns; sorting/grouping belongs to `LibraryBrowserViewModel` and preserves category/subcategory grouping.
- Keyboard navigation, first-match typed jump, Enter-to-edit, and main command shortcuts work from the startup/default browsing focus state without an extra click inside the grid.
- Columns are view-specific and remember user-resized widths.
- Live search updates as search text changes and can be cleared to restore the unfiltered view.
- Large views publish rows once, after the complete current result is available. Background cache warming never publishes transient rows.

Detailed WPF/DataGrid mechanics, including typed jump positioning and column handling lessons, are maintained in `.agents/standards/ui-mechanics.md`.

## Build Commands

Build full solution:

```powershell
dotnet build "Cadenza Music Library.slnx" /nodeReuse:false -p:UseSharedCompilation=false
```

Build installer:

```powershell
.\installer\build-installer.ps1
```

Regenerate the original application/installer icon after editing its SVG master:

```powershell
.\scripts\Build-CadenzaIcon.ps1
```

The generator reads `src\Cadenza\Assets\Icons\Cadenza.svg`, uses installed Microsoft Edge or Google Chrome for one transparent vector render, and writes the 256-pixel PNG preview plus a ten-frame Windows ICO covering 16 through 256 pixels.

Installer shortcuts use an explicit version-named copy of that ICO rather than relying on icon zero from the stable executable path. This prevents Windows Explorer from retaining the previous release's shortcut icon after an upgrade.

Installer publishing is intentionally fixed to the self-contained `win-x64` runtime.

Installer and end-user database setup details are documented in `docs/INSTALLATION.md`.

Build executable project:

```powershell
dotnet build src\Cadenza\Cadenza.csproj
```

Run replacement import from a selected native JSON backup or CSV file:

```powershell
dotnet run --project src\Cadenza\Cadenza.csproj -- --replace-from-file
```

This command prompts for an import file, migrates the database, clears the current SQL catalog, imports the selected file, resets the next `DiscIndex` from the imported catalog, and exits. The legacy `--replace-from-csv` switch is still accepted.

Verify import encoding:

```powershell
dotnet run --project src\Cadenza\Cadenza.csproj -- --verify-import-encoding
```

Import-related configuration keys:

- `CadenzaImport:ImportOnStartupWhenDatabaseIsEmpty`: when `true`, startup prompts for a native JSON backup or CSV file if no discs exist. Cancelling the prompt opens the app with an empty catalog; the prompt appears again on the next startup if the catalog is still empty.
- `CadenzaImport:ReplaceDatabaseFromCsvOnStartup`: when `true`, startup prompts for a native JSON backup or CSV file and performs a full replacement import every time. This is intentionally dangerous and should normally remain unset or `false`.

Runtime database configuration:

- `ConnectionStrings:Cadenza` points to the SQL Server database used as the live store.
- The installer does not ship an `appsettings.json` file and no SQL connection is assumed by default.
- `%APPDATA%\visualtech.dk\Cadenza\appsettings.json` stores the selected per-user connection string.
- The same file can contain an older `AudioStorage:StagingBasePath` value. One-time startup adoption uses it only when needed to identify the previously effective intake. **Manage Genres** commits full source paths and tier assignments to SQL, including sources without a genre.
- The optional `GenrePresentation` SQL row stores the three catalog-wide tier labels and the custom navigation order. Stable role, genre, and spacer identities survive display edits. The workstation settings store only the Manage Genres window size.
- Manage Genres edits tier labels, genre order, and sources through tabs that reload the committed state after each apply. The inactive source summaries group by tier and Windows path while SQL retains the source identities. The CSV exports active source folders as UTF-8 with a BOM and three quoted semicolon-delimited columns, `TierName`, `GenreName`, and `SourcePath`. Import also accepts commas. Application resolves folder assignments against the saved genres and tiers, prompts for unfamiliar tier names, and reviews the complete folder list. Infrastructure rechecks the review under the filepath SQL lock and commits the source changes and receipt together.
- UI settings such as column widths and window state are stored in the same `%APPDATA%\visualtech.dk\Cadenza` folder.
- Runtime startup does not read an app-local `appsettings.json`; remove the per-user file to reset database setup.
- If no SQL connection has been configured, startup opens the database setup dialog with LocalDB shown only as a suggestion.
- If startup cannot connect to the configured SQL Server database, the WPF executable opens the database setup dialog and saves the chosen connection string to the per-user file.
- The `--configure-database` command-line switch opens the same setup dialog intentionally; the installer exposes this through a Start Menu shortcut.

Native library backup:

- `ICadenzaBackupService` is the Application export contract.
- `CadenzaBackupService` in Infrastructure exports the SQL catalog and supported last-known filesystem index to a versioned `.cadenza.json` document, replaces SQL data from native JSON or the catalog from Lotus Notes-compatible CSV files, and imports new/modified rows from native JSON backups.
- Native backup export includes catalog data, portable disc and track identities, disc-owned filepath observations, and original repair evidence. Versions 3–7 remain readable. Format 8 matches usable observations against the receiving SQL source key, path, tier and genre. Observations without a matching local binding remain inert. Optional format 8 tier labels and navigation order apply during full replacement. Incremental import keeps local presentation choices.
- Native backup export writes a same-directory staged file and replaces the chosen destination only after serialization succeeds.
- Format 7 uses immutable portable identities for discs and tracks and keeps their catalog numbers and `LastModified` values. Format 5 introduced disc-level media metadata and corrected version 6 added disc-owned location observations.
- Format 8 preserves active and retired genre definitions, optional source associations, and intentional Unassigned track assignments. Foreign source descriptors are retained as inactive history. Unmatched audio is a local scan cache that can be rebuilt after replacement.
- The Settings menu actions `Export library backup...`, `Replace library from file...`, and `Import new or modified library data...` are active.
- Full replacement prepares a read-only preview and checks its file digest and relevant SQL root bindings before writes. Invalid catalog identities and unreadable input stop replacement. Repairable metadata and isolated paths restore in the same transaction as the catalog. CSV replacement rejects a file with no records.
- CSV replacement import supports an optional `media` column. Explicit media wins; notes-based `download`/`FLAC` inference only applies when media is missing or blank.
- CSV replacement import accepts both headered Lotus Notes-compatible CSV files and the headerless legacy v1 SQL export shape. Headerless v1 rows are interpreted as `CDkey;composer;opus;title;conductor;orchestra;genre;notes;FiledAs;artist;LastModified`, with SQL `NULL` text treated as empty.
- Native JSON, CSV, and editor input accept both `Classic` and `Classical` genres, but new data is normalized to `Classical`.
- Application plans the exact incremental change set, including manual handling for Disc ID changes, track reassignments, and reused-number conflicts. Dependencies on unresolved identities withhold observation updates. A legacy numeric match to a present record needs explicit user confirmation. Rows without `LastModified` are skipped.
- Infrastructure derives field differences from the same mapping used to apply catalog updates and lists exact SQL inventory effects. It verifies the approved file digest and relevant SQL baseline before applying. The transaction commits the approved rows, inventory, and an operation receipt together. A fresh context verifies an uncertain commit and returns the original counts when found.
- Native replacement and incremental import never enumerate or mutate the audio filesystem. Imported current-format locations begin as last-known/unverified SQL data.

Disc-owned audio locations and Folder Tree:

- Application contracts under `src/Application/Filesystem/` describe configured roots, disc identities, scans, observations, and statuses without depending on Windows, EF Core, or WPF.
- `WindowsAudioFilesystemReader` in Infrastructure recognizes disc folders by the unique `DiscIndex` token and retains descendant FLACs under the nearest recognized disc folder. Ambiguous folders keep their issue and cannot attach a FLAC to an outer disc. Files outside recognized folders become loose observations on a whole-source scan. An optional leading filename number is display/order metadata.
- The reader distinguishes an unavailable storage location from an absent legacy genre directory beneath a reachable parent. That legacy directory produces an empty successful scan. An explicit source checks its full path.
- `AudioFileLocationRepository` persists normalized one-to-many storage-root, disc-folder, and physical-file observations. It never stores `TrackId` on a physical file.
- `AudioLocationSnapshot` reads a complete, detached SQL state in one serializable transaction per attempt and atomically publishes an immutable version. Presentation marshals version notifications to the dispatcher. Folder Tree projects captured scope and sort inputs away from blocking UI work. Prepared panes, including detached panes, receive current rows. Opening a view or editor uses this snapshot without starting a scan.
- `AudioFileLocationRepository` takes a shared SQL application lock for snapshot reads and an exclusive lock for scan reconciliation. Both acquire the same catalog-scoped resource before reading or writing the tables. The SQL transaction owns the lock and releases it when the attempt ends. Directory enumeration completes before reconciliation acquires the lock, so the desktop can read while the worker scans folders. [SQL Server application locks](https://learn.microsoft.com/en-us/sql/relational-databases/system-stored-procedures/sp-getapplock-transact-sql)
- `AudioDiscMoveMatcher` compares the recognized physical track numbers across all folders in two inventories for the same disc. The repository supplies confirmed missing and current known evidence from enabled and available roots. Distinct split suffixes identify the parts on each side. An exact match of unique track numbers retires the missing folder group before per-file exact filename reconciliation. Both forms of cleanup run in the scan transaction.
- `AudioWorkAndMovementMatcher` matches confirmed missing and currently known paths within a single disc folder that the scan just checked. It compares exact normalized work and movement text and compatible performer credits independently of track numbering. Every missing path must have one match and every matched path must be distinct. The repository applies the complete result in that scan transaction.
- After `MainWindow.Show()`, `OutOfProcessAudioLocationStartupScanService` launches the private worker at Idle priority when SQL bindings are verified. The worker uses Application root reconciliation and the shared filepath-operation lease. The bounded same-user pipe carries progress, updated and repair-needed counts, and warnings. The parent publishes a fresh SQL snapshot after verified completion or reported partial work, including when a final acknowledgement is lost. A Windows kill-on-close job owns the worker lifetime.
- `AudioLocationSnapshotPublisher` is invoked by Application orchestration only after a durable catalog/import commit. Publication failure is a nonfatal, user-visible warning; repositories and backup persistence never refresh Presentation state.
- `SqlCatalogWriterAdmission` persists the single writable profile claim in SQL. The workstation operation lease serializes workflows that can change location state or identity. A pending folder entry requires verified evidence from its original root before conflicting operations can resume.
- `AudioStorageRootSeeds` supplies historical migration-model seeds. `AudioSourceAdoptionStore` records a catalog's origin before migration, disables placeholders on fresh catalogs, and preserves existing SQL paths when adopting the former intake. `GenreStore` commits reviewed source and genre changes under the shared filepath lock. `AudioSourceTopology` assigns nested paths to the most specific enabled source. Explicit handovers create a new root key and retain disabled observations.
- `FolderTreeProjector` uses physical locations for filepath views and catalog identity for titles. `AudioDiscGenreSynchronizer` selects affected discs and completes root coverage for scoped refreshes. `AudioDiscGenreRepository` checks bindings, scan timestamps, split evidence, and current catalog metadata under the filepath SQL lock. It commits updated genres or pending repairs and a receipt in one transaction when the operation changes durable state. The snapshot carries destination evidence and catalog repair issues. The Application query projects verified destinations with the saved identities, and Presentation targets affected row caches while retaining intentional editor edits.
- Application's `LibraryDataScopeClassifier` and `CatalogTrackTierConfidenceIndex` derive the ordinary browse scope from immutable SQL evidence. While the shared snapshot is pending, the unsearched Music index can read eligible tracks and the competing-tier filename candidates in one SQL transaction. Application uses the existing confidence matcher and index projection on that result. `LibraryRowsLoader` publishes complete rows, checks their membership against the full snapshot once it arrives, and validates cached rows on subsequent loads. Other scoped views use the shared snapshot. Genre invalidation targets affected views. A scope change retains view, search, and ordering. Exact identity wins, a surviving disc falls back to its first visible entry, and an absent disc clears selection and resets its viewport.
- `MusicIndexTrackPositions` stores derived default Music index positions keyed by track and indexed by disc and position. Catalog write transactions refresh affected positions using the same grouping and natural keys as the view. The interactive and scan hosts supply the grid's comparison culture to SQL contexts. The index query verifies the track revision and comparison version before using the saved order. The browser applies its normal sort when positions need rebuilding, grouping keys compare ambiguously, or the user chooses another sort. Startup fills missing positions in bounded batches after the first workspace load. Native backups carry the catalog data used to regenerate positions.
- `AudioGenreStorageCatalog` preserves the stable keys of the 18 original genre scopes. The filtered SQL index enforces path uniqueness among enabled roots. Folder recovery checks committed bindings against the paths recorded in the journal. Startup verifies SQL bindings before constructing the workspace. These bindings govern active tiers, scans, and filepath actions. Presentation reports storage and repair alerts across the application and keeps complete-catalog browsing available when verification fails.
- Presentation owns one Folder Tree workspace per genre and one `AllMusic` workspace. `FolderTreeProjector` builds FILES and MISSING by concrete root for the selected tier. `ALL` combines enabled roots with the role in the folder grouping. An unavailable root contributes a warning in FILES and projects its last-known files in MISSING with the root-unavailable status. The stored scan observations retain their status. `FolderTreeWorkspaceViewModel` handles asynchronous preparation, scope and snapshot version checks, explicit refresh, startup status, filtering, pane visibility, and NEW detach state. It preserves the existing FILES keys and drops MISSING when the current projection is empty. `FolderTreePaneViewModel` sorts the visible columns within numeric Disc ID and folder-path groups. The WPF executable owns tab, peer-window, drag/drop, modal-preview, and grid-header mechanics.
- `UnmatchedAudioLocations` stores last-seen loose FLACs and unmatched numbered files or empty disc folders by source and relative path. The normal scan updates this cache in the same transaction as known observations. Whole-source scans confirm absence, and failed scans keep prior evidence. The shared snapshot supplies tier-wide **Unknown** rows, including for folders without a genre. **ALL** combines enabled sources. The tab disappears when it has no rows.
- A pending editor insert carries stable portable identities. The repository verifies them in a fresh context before replay. An unconfirmed outcome keeps the submitted draft, and a confirmed outcome returns the original catalog identity.
- `AudioFolderTransformationPlanner` is pure Application policy for forward/reverse naming plans. It rejects unsafe or stale entries; `WindowsAudioFolderTransformationInspector` performs the explicit read-only Windows inspection needed by that policy.
- Folder Tree conversion commands aggregate selected rows into unique disc folders and open `FolderTransformationPreviewWindow`. The preview exposes ready/blocked entries, a labeled reason for every blocked entry, source/target paths, every affected file grouped beneath its Disc ID/source folder, stable entry/fingerprint evidence, path-length effects, and centered execution guidance. It begins unselected with all file groups visible and a neutral inspection instruction; the per-folder detail form is hidden so blank labels cannot imply warnings or prior execution. Selecting a folder filters the evidence and reveals explicit ready/blocked planning and execution state; clicking that selected folder again restores the all-folder view. `Perform rename` submits every ready entry directly to execution and excludes blocked entries; there is no additional confirmation dialog.
- `AudioFolderTransformationExecutionService` owns serialized preflight, deterministic fail-fast execution, verified completion, startup recovery, and reverse-plan eligibility. `WindowsAudioFolderMutationAdapter` performs same-parent `Directory.Move`; `AudioFolderOperationRepository` persists `AudioFolderOperations`/`AudioFolderOperationEntries` and transactionally reconciles `DiscFolderLocations` only after verification.
- The detached editor resolves every retained folder path by saved disc identity from the shared snapshot. It does not infer or display a physical-file path for a catalog track.
- `CatalogAudioFileCandidateMatcher` is pure Application policy over catalog text and retained filename candidates. It strips the initial digit-run physical track prefix after validating it against `PhysicalTrackIndex`, consuming all following non-alphanumeric separators rather than requiring a particular delimiter. It then normalizes case and diacritics, combines composer, title, key, work-number, and opus evidence, compares structured numeric components without insignificant leading zeroes, rejects explicit work-number/opus conflicts and confidently extracted key conflicts, preserves physical order on equal scores, and returns no match below its confidence threshold. Explicit work-number parsing accepts numeric, numeric-suffix, and case-insensitive letter-first forms such as `C1` and `f1`. When the catalog title supplies a labeled work number, its immediately preceding work-type token anchors an equivalent bare filename form (`Sonata no. 20` versus `Sonata 20`); arbitrary and movement numbers remain unstructured. Catalog-number parsing retains filename punctuation and adjacency for numeric and Roman values. Whitespace may follow the scheme (`D 959`, `Hob. XV`) but ends an identity after its value; only an attached suffix, a directly attached `.`, `,`, `_`, `-`, `/`, or `:` separator, or an explicit subnumber label extends it. `no`/`nr`/`number` labels are case-insensitive, singular or plural, and accept an optional period. For the default `op` scheme only, an explicit subnumber label permits the scheme word to be omitted (`6 nr. 7`); an unlabeled whitespace pair remains unstructured. A plural labeled numeric range is containment-aware: `Op. 6 Nos. 7-9` and `6 nos 7-9` match 6.7, 6.8, and 6.9 but conflict with 6.10. Whitespace after a Roman value also terminates catalog-side parsing, so stored `Hob. XV 7` compares as `Hob. XV`; the title's `Piano Trio no. 7` remains the separate work-number evidence. Consequently `op.10.1`, `op.20,6`, `12_2`, and `D 959a` remain structured, while `op.15 - 1`, `D 959 I.`, and `Hob. XV - I.` end before their movement markers. Candidate patterns are cached per selected catalog scheme so an unrelated Roman-looking token cannot consume the real scheme. A close meaningful-title suffix within a longer compound token may contribute only when at least two structured work-number/opus/key signals also match; this admits `sonata`/`Klaviersonate` without making broad substring similarity credible by itself. A single key letter after a work number is not treated as a number suffix when followed by `major`/`minor`/`dur`/`moll`. Key comparison normalizes German `B-Dur`/`B-Moll` to English B-flat and German `H` to English B-natural; a definite conflict is a veto, while missing key evidence remains neutral. `CatalogDiscAudioTargetResolver` resolves ordinary catalog actions from the selected disc and shared SQL snapshot only. `PRIME`, `NEW`, and `2nd SORT` restrict candidates to their selected active role without cross-role fallback. `ALL` supplies every retained role to the matcher; role priority orders equal scores and the no-match fallback but cannot exclude or outrank a stronger candidate in another role. It chooses the earliest strongest credible filename candidate across eligible occurrences in the active scope and falls back to the first eligible FLAC. The resolved target exposes typed credible-match/fallback and multi-active-role metadata so Presentation can report uncertainty without reimplementing matching or storing identity. In a limiting tier, the main status line warns only when a scattered disc has no confident selected-tier target; it checks the other limiting tiers in the same snapshot and names those with a credible target, without changing selection or target. Successful fallback Play identifies the first-file choice before the Windows handoff result. The result is transient and never persists or claims a catalog-work/file relationship. `List files` routes to the matching genre Folder Tree, selects and focuses that same occurrence/file, and aligns its Disc ID/relative-folder context at the top of the physical-row viewport. `Open folder` remains occurrence-oriented and uses the first preferred eligible folder. The WPF executable establishes selection/current-cell state, realizes and measures the preceding physical-row anchor, and continues from actual layout/container-generation events until the exact geometry is true and remains true through an idle confirmation. A narrowly scoped target guard prevents late WPF `RequestBringIntoView` work from undoing completed placement. Selection completion is versioned and awaited across tab activation: the reusable pane replaces its selection subscription when its `DataContext` changes, unload cancels only the current visual attempt, and success is not reported until the exact selected item/current cell and group position are measured. A command-scoped UI-only margin on the virtualizing items panel contributes real trailing scroll extent so the final group can align at the top; it is released before ordinary navigation. Ordinary and Folder Tree result grids share standard Up/Down/Page Up/PageDown/Home/End target and boundary mechanics; Folder Tree keeps only its nested group-context and command-specific `List files` positioning.
- Folder Tree uses the same pane edit command for Enter and double-click in docked and detached panes. `FolderTreeEditorTargetResolver` uses the captured catalog tracks to resolve an exact repair identity or a credible filename match. The first catalog track is the fallback for inconclusive filename evidence. The shell coordinates unsaved changes and opens or activates the resolved editor.
- `IPathRevealService` and `IExternalAudioPlayerService` are Application-owned external-action boundaries. Windows adapters validate only after explicit invocation: file-manager reveal shell-opens the selected disc folder or a selected physical file's containing folder with no arguments. Physical-FLAC playback preserves the workstation's current default `.flac` application: normal paths shell-open the exact file, while paths of 260 characters or more resolve the association executable at invocation time and start it directly with the untouched path as one structured argument. Cadenza neither stores nor changes that association. Catalog views, Folder Tree, and the editor never launch anything on open or selection alone.
- `ManagedNotesService` owns deterministic document rendering, target planning, create/replace/blocked policy, and fail-fast batch truth. `WindowsManagedNotesFileStore` owns streaming inspection, same-directory staging, immediate evidence revalidation, and atomic publication. Managed note files never become SQL audio observations or catalog-track/file associations and are excluded from rename inventory fingerprints.
- `TextSizeSettingsViewModel` persists an additive `-2` through `+4` text offset in local UI state. The WPF executable applies semantic dynamic typography resources application-wide; fixed icon glyph sizes remain outside scaling.

The app and the EF design-time factory generate SQL using compatibility level `150`, preserving the behavior used before EF Core 11. The installed SQL Server version and the catalog compatibility level are independent of this setting.

The 2.5.1 upgrade adds the enabled-root path filter, catalog restore evidence, and verified genre move records and receipts. The earlier schema cannot represent shared paths among retained history or the new evidence tables. Keep a pre-upgrade SQL backup and use the matching executable when rolling back. [SQL backup and recovery](INSTALLATION.md#reconfiguring-the-database)

The 2.5.2 upgrade adds `MusicIndexTrackPositions` and its disc-position index. Cadenza populates the derived positions in the background after the workspace opens. Native backups carry the source catalog fields used to rebuild the positions after restore.

`SqlConnectionSettings` resolves per-user connection settings for each production host. It protects legacy plaintext with Windows DPAPI and verifies the staged settings before publication. The worker uses the parent's resolved connection from its private grant. The EF design-time factory reads its tool-local settings without rewriting them. Only Database Setup probes or saves changed connection details.

EF migration example:

```powershell
dotnet tool run dotnet-ef migrations add MigrationName --project src\Infrastructure\Cadenza.Infrastructure.csproj --startup-project src\Cadenza\Cadenza.csproj --context CadenzaDbContext --output-dir Persistence\Migrations
```

EF database update:

```powershell
dotnet tool run dotnet-ef database update --project src\Infrastructure\Cadenza.Infrastructure.csproj --startup-project src\Cadenza\Cadenza.csproj --context CadenzaDbContext
```

## Naming Rules

- Project names use `Cadenza.LayerName`.
- Application abstractions use interface names such as `IDiscRepository`, `ICadenzaQueryService`.
- WPF view models end in `ViewModel`.
- Application edit DTOs end in `Model`.
- View row DTOs should describe their view purpose, for example `LibraryViewRow`.
- Keep display/view names stable because UI state persistence uses category and view names.

## Dangerous Areas

- Do not delete layer `.csproj` files. Visual Studio and `Cadenza Music Library.slnx` depend on them.
- Do not let the executable `src\Cadenza\Cadenza.csproj` compile layer source folders directly. Its directory is separate from `Application`, `Domain`, `Infrastructure`, and `Presentation` and tests, so its default item globs stay within the executable project.
- Be careful with `bin` and `obj` folders. They are generated and can be deleted, but source/project files in layer folders must remain.
- Be careful changing `DiscIndex`; it is user-visible and unique.
- Be careful changing CSV parsing; the source file uses Windows-1252 and semicolon-delimited quoted fields.
- Be careful changing view/category names; saved UI state and column widths use view keys.
- `LibraryViewProjector` contains important filtering/grouping rules for classical and modern views.

## Dependency Explanations

- EF Core and SQL Server packages belong in Infrastructure and the WPF executable composition root.
- Configuration and hosting packages are used by the WPF executable for startup wiring.
- Presentation uses WPF types and should not leak them into Application or Domain.
- `Microsoft.EntityFrameworkCore.Design` should not copy build host content files into the app output. The executable project excludes `contentfiles` from its `IncludeAssets` to avoid `BuildHost-net472` and `BuildHost-netcore` folders appearing in output.

## Current Test Coverage

Automated tests live in `tests/Cadenza.Tests/`.

Current test stack:

- xUnit v3
- FluentAssertions
- Microsoft.NET.Test.Sdk
- xunit.runner.visualstudio
- FlaUI for WPF UI automation

Compiled-reference architecture tests enforce the project dependency direction and guard snapshot-publication and shared-grid ownership. XAML contract tests retain durable binding, accessibility, command, and layout assertions; tests tied only to private C# method spelling are intentionally excluded.

Run the complete non-UI suite:

```powershell
dotnet test tests\Cadenza.Tests\Cadenza.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false
```

Before running the FlaUI `Phase2WpfUiAutomationTests` or `Phase3PerformanceSmokeTests`, warn the project owner and wait until the computer is free because those tests use the live desktop and may interfere with input or focus.

Coverage currently includes:

- business validation and identity rules for disc/track saves
- selection-edit batch persistence rollback through SQL Server LocalDB
- view projection, search, selection memory, navigation, settings, and column layout behaviour
- editor view-model behaviour, detached editor activation, and unsaved-change selection rules
- WPF UI automation for launch, browsing, search, keyboard navigation, and detached editor workflows
- disc-owned filesystem scanning, SQL reconciliation, migration correction, native backup round trips, and the seven-catalog-entry/thirteen-physical-file Disc 0907 case
- WPF automation for Folder Tree physical inventory, read-only editor disc paths, and detach/reattach
- WPF automation for all-genre Folder Tree routing, live text scaling, file-manager/default-player command eligibility through fakes, and managed-notes preview/write reporting without live external actions
- performance smoke tests with regression thresholds for startup, view selection, cached search, editor open/close, ordinary edit save, and real-scale Folder Tree tab reuse

Known intentional limits:

- SQL Server versus CSV source-of-truth is documented as a business rule, but the architecture/configuration invariant is not prioritised as a normal behaviour test.
- Some WPF visual details, such as exact pixel positioning after virtualization, are covered by focused mechanics tests and manual checklist expectations rather than brittle full-pixel assertions.
- The production executable includes a UI-test composition mode; keep it isolated behind `CADENZA_UI_TEST_MODE`.
