# Decisions

This file records durable architectural and implementation decisions for Cadenza.

It should not become a general architecture guide or progress log.

Use this file for decisions that future sessions should preserve, revisit carefully, or understand before changing related code.

For current architecture, see:

* `.agents/context/architecture.md`

For stable architecture rules, see:

* `.agents/standards/architecture-principles.md`

For detailed WPF result-grid, scrolling, column, and typed-jump mechanics, see:

* `.agents/standards/ui-mechanics.md`

## Decision Format

Each decision should usually include:

* decision
* rationale
* tradeoffs or implications
* related files/areas, where useful

Do not record every small implementation detail here.

## Layer Boundaries

Decision:

* Domain stays dependency-free and contains entities/enums only.
* Application owns use-case abstractions, validation, DTOs/edit models, options, and `LibraryViewProjector`.
* Infrastructure owns EF Core, SQL Server, migrations, CSV import, repositories, and database migration.
* Presentation owns MVVM view models, commands, navigation catalog, grid layout policy, and UI settings storage.
* The WPF executable owns composition and WPF-only mechanics.

Rationale:

This keeps business/application rules testable and prevents persistence/UI details from leaking inward.

Implications:

* Application must not depend on Infrastructure or Presentation.
* Domain must not gain EF, SQL, WPF, or UI dependencies.
* WPF code-behind may contain view mechanics, but not business, persistence, validation, projection, import, or repository logic.

Related:

* `.agents/standards/architecture-principles.md`
* `.agents/context/architecture.md`

## View Projection Belongs In Application

Decision:

`LibraryViewProjector` owns the rules that turn persisted domain data into `LibraryViewRow` records.

Rationale:

View projection rules are application behaviour, not repository/persistence behaviour. The repository should retrieve persisted data; it should not decide how library browsing views are grouped, filtered, or displayed.

Tradeoffs:

* Application contains some user-visible view logic.
* Infrastructure remains simpler and persistence-focused.
* If projection rules continue expanding, strategy extraction may eventually become appropriate.

Related:

* `LibraryViewProjector`
* `DiscRepository`
* `architecture-review` skill
* `refactor-planning` skill

## Repositories Stay Persistence-Focused

Decision:

Repository implementations should remain focused on persistence access and persistence-shaped mapping.

Rationale:

Putting UI grouping, display formatting, column rules, or browse-view behaviour into repositories would blur Application/Infrastructure boundaries and make later changes harder.

Implications:

* Filtering/grouping for user-facing views belongs in Application projection or Presentation state, depending on ownership.
* Live-search text matching belongs above repositories because it follows editor-visible fields and UI display semantics.
* EF and SQL concerns stay in Infrastructure.
* Repositories should not become general-purpose application services.

Related:

* `DiscRepository`
* `Cadenza.Infrastructure`
* `Cadenza.Application`

## Result Grid Columns Are Rebuilt Per View

Decision:

The result grid rebuilds its columns for each selected view instead of mutating one long-lived column set.

Rationale:

WPF `DataGridColumn` objects can retain visual/state details across visibility, order, and width changes. Rebuilding avoids stale column state leaking between views.

Tradeoffs:

* Column creation remains WPF code-behind mechanics.
* Layout policy still lives in Presentation through `LibraryColumnLayoutViewModel` and `LibraryGridLayout`.
* Rebuilding columns is acceptable because the number of visible columns is small.

Related:

* `MainWindow.xaml.cs`
* `LibraryColumnLayoutViewModel`
* `LibraryGridLayout`
* `.agents/standards/ui-mechanics.md`

## Column Width Persistence

Decision:

Result-grid widths are persisted per view in `%APPDATA%\visualtech.dk\Cadenza\column-widths.json`.

Rules:

* Save usable absolute widths only.
* Ignore widths below `LibraryGridLayout.MinimumStoredColumnWidth`.
* Do not reapply persisted widths during every layout property change.
* Treat view/category names as persisted keys.
* Publish column-width and UI-state JSON through a sibling temporary file and atomic replacement; a failed replacement preserves the preceding complete file.

Rationale:

Broad reapplication fights WPF resize gestures and can prevent the user from shrinking columns. Persisting per view preserves useful layout customisation without mixing layout policy into persistence or domain logic.

Tradeoffs:

* Renaming view/category keys can invalidate saved column widths.
* Column-width behaviour must be tested across startup, view switching, manual resizing, and reload.

Related:

* `JsonUserSettingsStore`
* `LibraryGridLayout`
* `LibraryColumnLayoutViewModel`
* `.agents/standards/ui-mechanics.md`

## Header Sorting Preserves Groups

Decision:

Result-grid column headers are clickable. Header clicks sort rows by the clicked column inside the current category/subcategory grouping instead of letting WPF replace the view's grouping or flatten the result set.

Rationale:

Users need quick ad hoc sorting within a selected view, but the navigation/category structure remains part of the view definition. View ordering belongs to `LibraryBrowserViewModel`, not ad hoc `DataGrid` header state.

Implications:

* Sorting and grouping remain ViewModel-owned.
* WPF code-behind only routes the clicked column and displays the sort direction.
* Group keys stay ahead of row sort keys so categories and subcategories remain intact.
* The result grid behaves as a controlled browser/selector rather than a spreadsheet.

Related:

* `LibraryBrowserViewModel`
* `MainWindow.xaml`
* `MainWindow.xaml.cs`

## Result Grid Is Row-Oriented

Decision:

The result grid uses:

* full-row selection
* no row headers
* suppressed cell focus rectangles

Rationale:

The app is a browsing/editing selector, not a spreadsheet. Cell focus was visually confusing and could leave stale focus rectangles.

Implications:

* Keyboard navigation should remain row/view oriented.
* UI mechanics should preserve row selection semantics.

Related:

* `MainWindow.xaml`
* `MainWindow.xaml.cs`
* `.agents/standards/ui-mechanics.md`

## Automated Test Stack

Decision:

Use `Cadenza.Tests` as the dedicated automated test project with xUnit v3, FluentAssertions, Microsoft.NET.Test.Sdk, xunit.runner.visualstudio, FlaUI UI automation, and performance smoke tests.

Rationale:

This gives normal Test Explorer and `dotnet test` support without requiring manual Visual Studio extensions. FlaUI covers WPF behaviours that cannot be meaningfully tested through view models alone.

Tradeoffs:

* UI automation tests are slower and more timing-sensitive than unit tests, so keep them focused on user-visible workflows.
* Performance tests use regression thresholds rather than strict user-experience targets to avoid flaky failures.
* The WPF executable has a test composition path guarded by `CADENZA_UI_TEST_MODE`; keep it isolated from normal runtime behaviour.

Related:

* `Cadenza.Tests`
* `UiTestServices.cs`
* `docs/business-rules.md`
* `docs/ui-behaviour.md`
* `docs/quality-requirements.md`

## Disc Index Editing And Disc Deletion Are Explicitly Constrained

Decision:

The editor keeps the user-visible `DiscIndex` read-only until the user invokes `Edit disc ID`. This permission is independent from ordinary `Edit disc` state and from Edit Selection mode. The editor exposes track deletion only; the existing track-delete operation automatically deletes a disc when every remaining track on that disc is selected for deletion.

Rationale:

Changing a catalog identity should require deliberate intent and must not become available merely because several tracks are selected. A separate delete-disc action is unnecessary and easier to invoke too broadly when the safer track-based operation already prevents orphaned empty discs and presents the complete confirmed impact.

Implications:

* Presentation uses `Edit disc ID` as user-facing text while Domain and Application retain the established `DiscIndex` terminology.
* Ordinary disc metadata and Disc index have independent editor enablement state.
* The editable Disc index field accepts at most five characters.
* Changing Disc index for a saved single track uses the same atomic destination-disc move path as Edit Selection, including simultaneous Title and Opus changes; it does not attempt to renumber the whole source disc.
* Disc index editing is unavailable in New track mode because that unsaved track does not yet have a stable move identity.
* The move transaction deletes each source disc for which every track was moved away, while preserving source discs that retain any track. Existing empty rows created before this rule are cleaned manually by the project owner.
* Deleting the final track or final selected set of tracks on a disc removes that disc atomically through `CadenzaDeleteService`.
* Application-level delete-disc capabilities are not part of the editor surface and may remain available for internal or future workflows.

Related:

* `DiscEditorWorkspaceViewModel`
* `CadenzaDeleteService`
* `EditorWindow.xaml`
* `docs/ui-behaviour.md`

## Editor Is A Detached Window

Decision:

The editor is a separate application window rather than an embedded pane.

Rationale:

This satisfies the UI requirement that users can continue viewing and browsing the main window while editing. The editor supports New disc, New Music, and Edit Music workflows through view-model state rather than separate persistence paths.

Implications:

* WPF window activation belongs in the executable.
* Reloading the already-open editor from main-window browsing must not activate it or steal keyboard focus from the view pane.
* Save validation and persistence remain in Application services.
* Selection-change and unsaved-change rules remain testable through view models and focused UI automation.

Related:

* `EditorWindow.xaml`
* `DiscEditorWorkspaceViewModel`
* `docs/ui-behaviour.md`

## Compound Editor Saves Are Atomic Persistence Batches

Decision:

Edit Selection saves selected track changes, related disc metadata changes, and optional destination-disc creation through one repository batch operation. New track saves that also edit disc metadata update the disc and insert the track through one repository operation.

Rationale:

Each user-facing editor save should behave as one save. It should not leave disc metadata changed if a selected-track update, destination move, or new-track insert fails partway through.

Tradeoffs:

* `IDiscRepository` has specialized methods for the selection batch and disc-plus-new-track persistence boundaries.
* Infrastructure owns the EF transaction and rollback behaviour.
* Application still owns deciding which fields are changed and which tracks/discs participate.

Related:

* `CadenzaEditingService.UpdateTrackSelectionAsync`
* `CadenzaEditingService.UpdateDiscAndAddTrackAsync`
* `IDiscRepository.UpdateDiscsAndTracksAsync`
* `IDiscRepository.UpdateDiscAndAddTrackAsync`
* `DiscRepository.UpdateDiscsAndTracksAsync`
* `DiscRepository.UpdateDiscAndAddTrackAsync`
* `DiscRepositoryTransactionTests`
* `docs/business-rules.md`

## DiscIndex Allocation Uses A Persisted High-Water Mark

Decision:

Normal application-created discs allocate `Disc.DiscIndex` from an Infrastructure-owned `CatalogState.NextDiscIndex` value stored in SQL Server. Deletes do not decrement or recompute it. Complete CSV replacement import resets it to `MAX(imported DiscIndex) + 1`.

Rationale:

`DiscIndex` is a user-visible catalog number, and normal deletes should not make old catalog numbers silently reusable. CSV replacement import is a deliberate clean recreate of the catalog, so it should make the imported CSV numbering authoritative.

Tradeoffs:

* Infrastructure stores a small piece of persistence bookkeeping that is not a Domain entity.
* Creating a disc allocates the next number in a transaction before saving the disc.
* Failed validation should happen before allocation so invalid new-disc saves do not consume a catalog number.

Related:

* `DiscRepository.AllocateNextDiscIndexAsync`
* `DiscIndexAllocator`
* `CatalogState`
* `CadenzaEditingService.CreateDiscWithTrackAsync`
* `docs/business-rules.md`

## Explicit EF Retries Use Fresh Contexts

Decision:

Every explicit EF Core execution-strategy attempt creates a fresh `CadenzaDbContext`. Insert and replacement operations also use a fresh entity graph for each attempt. Operations that can observe an uncertain successful commit recognize the persisted catalog outcome before replaying work that could duplicate data.

Rationale:

EF tracking state and generated identifiers are mutated by `SaveChanges`. Reusing that state after a transient or uncertain commit can skip work, duplicate inserts, or report a false result.

Tradeoffs:

* Retryable operations may perform an extra outcome query.
* A catalog-number allocation whose first commit succeeded but was reported as transient may leave a harmless unused number; it must never return a possibly duplicated number.
* Repository and backup operations retain ownership of transaction and idempotency rules; the shared retry helper owns only fresh-context creation.

Related:

* `DbContextRetryExecutor`
* `CatalogEntityCloner`
* `DiscRepository`
* `DiscIndexAllocator`
* `CadenzaBackupService`
* `DiscRepositoryTransactionTests`

## Empty Catalog Startup Import Prompts For An Import File

Decision:

When startup import is enabled and the SQL catalog has no discs after migration, the app prompts the user for a native JSON backup or CSV file instead of silently importing a configured default file. Cancelling the prompt opens the app with an empty catalog; if the catalog remains empty, startup prompts again next time.

Rationale:

CSV remains seed/recovery input only, but first startup should let the user choose the source file deliberately. Keeping the prompt at the WPF executable boundary preserves Application/Infrastructure separation.

Related:

* `CadenzaInitializer`
* `IStartupImportFilePathProvider`
* `WpfStartupImportFilePathProvider`

## Database Setup Uses A Per-User Override

Decision:

The installed application does not ship or read an app-local `appsettings.json` file at runtime. It reads the per-user configuration at `%APPDATA%\visualtech.dk\Cadenza\appsettings.json`. If no SQL connection is configured, startup opens Database Setup before any database connection attempt. If startup migration/import cannot connect to SQL Server, the WPF executable opens the same dialog, tests SQL login reachability, writes the chosen connection string to the per-user file, rebuilds the host, and retries startup. The same setup dialog is available through `--configure-database` so a working connection can still be changed intentionally.

Rationale:

The installer should not require LocalDB, assume a developer machine SQL Server name, or install a connection string. Users should be able to configure SQL Server, SQL Server Express, LocalDB, or another reachable SQL Server instance without editing files under `Program Files`. The LocalDB connection string is only a setup-dialog suggestion, not an automatic fallback.

Tradeoffs:

* Database setup is a WPF executable concern because it is first-run UI and configuration composition.
* WPF owns the setup dialog. The Infrastructure SQL probe and configuration resolver are usable before an interactive database host is configured.
* The setup test verifies login/server reachability through `master`; database creation and migration still happen through EF Core startup migration.
* Windows Authentication remains the default. New remote endpoints use encryption with certificate validation. LocalDB and existing explicit settings retain their setup behavior. A self-signed server needs an explicit trust selection on a new endpoint.
* SQL passwords use Windows current-user DPAPI protection in the per-user file. The resolver verifies a staged rewrite before removing legacy plaintext from the current file. This preserves ordinary startup and keeps the separate legacy file available under the existing upgrade contract.

Related:

* `App.xaml.cs`
* `DatabaseSetupWindow.xaml`
* `UserConfigurationWriter`
* `installer/Cadenza.iss`
* `docs/INSTALLATION.md`

## Installer Targets Windows X64

Decision:

The installer build script has one supported runtime: self-contained `win-x64`. It does not expose a runtime-selection parameter, and Inno Setup permits only x64-compatible installation targets.

Rationale:

Cadenza is currently installed only on Windows x64 computers. A configurable publish runtime combined with a fixed x64 Inno source directory could package stale or incorrect binaries.

Related:

* `installer/build-installer.ps1`
* `installer/Cadenza.iss`
* `InstallerPackagingTests`

## Filed Under Belongs To Disc

Decision:

`Filed under` is disc-level catalog metadata. It is stored on `Disc.FiledUnder`, edited through the disc editor model/view model, projected and searched from the disc, exported on native backup discs, and populated from Lotus Notes CSV `FiledAs` at disc level.

Rationale:

The field describes how a disc should be cataloged. Treating it as track metadata created unnecessary duplication and made multi-track discs vulnerable to inconsistent values.

Implications:

* Migration `MoveFiledUnderToDisc` moves the first non-empty track value per disc, ordered by `TrackIndex` and `Id`, before removing `Tracks.FiledUnder`.
* Native backup format version 4 writes `FiledUnder` on discs.
* Replacement import still accepts version 3 backups and converts legacy track-level `FiledUnder` values to the disc.
* Selection edit treats `Filed under` as a disc field.

Related:

* `Disc.FiledUnder`
* `TrackSelectionEditModel.ApplyDiscFiledUnder`
* `CadenzaBackupDocument`
* `CsvMusicImportService`
* `docs/business-rules.md`

## Media And Audio Format Metadata Belong To Disc

Decision:

`Media` and optional audio-format metadata are disc-level catalog metadata. `Media` is stored on `Disc.Media`, defaults to `CD`, and may be `CD`, `BluRay`, or `File`. Format and sample rate are meaningful for both `File` and `BluRay`. Lossless media may also retain bit depth; lossy media may instead retain codec and bit rate.

Rationale:

Media type describes the carrier or source for the disc-level catalog entry, not an individual track. Keeping it on `Disc` avoids duplicated track values and matches the editor's disc/track separation.

Implications:

* Native backup format version 5 writes media and audio-format metadata on discs.
* JSON and CSV replacement import honor explicit media values.
* Notes-based `download`/`FLAC` inference only applies when imported media is missing or blank, and infers `File` + `Lossless`.
* Explicit `File` and `BluRay` media may retain an unknown Format. Unknown Format clears and hides all dependent audio metadata.
* Switching between `File` and `BluRay` preserves compatible metadata.
* Changing media from `File` or `BluRay` to `CD` clears all audio-format metadata.

Related:

* `Disc.Media`
* `Disc.FileFormat`
* `CadenzaBackupDocument`
* `CsvMusicImportService`
* `docs/business-rules.md`

## Classic Genre Is Normalized To Classical

Decision:

The former `Classic` genre is now `Classical` in the domain enum, UI, and newly written data. Imports and editor input accept both `Classic` and `Classical`, but normalize to `Classical`.

Rationale:

`Classical` is the correct user-facing category name. Accepting both spellings keeps native JSON backups, Lotus Notes-compatible CSV imports, and user-entered values tolerant during the transition.

Implications:

* No SQL data migration converts existing rows in place; full replacement import is the intended refresh path.
* EF materialization accepts legacy `Classic` string values and maps them to `TrackGenre.Classical`.
* Legacy UI state keys for `Music: Classic` are mapped to `Music: Classical` when selected views or column widths are loaded.

Related:

* `TrackGenre.Classical`
* `EnumDisplay.TryParseTrackGenre`
* `LibraryViewCatalog`
* `JsonUserSettingsStore`
* `CsvMusicImportService`
* `CadenzaBackupMapper`

## User-Selectable Track Genres Are Canonical

Decision:

The editor genre list and library navigation genre selectors use one fixed user-facing genre catalog:

* `Baroque`
* `Christmas`
* `Classical`
* `Classical Compilations`
* `Ethnic`
* `Folk`
* `Gregorian`
* `Heavy Metal`
* `Jazz & Neo`
* `Modern`
* `Modern Compilations`
* `Musical & Plays`
* `Neoclassical`
* `New Age`
* `Russian`
* `Singer-Songwriter`
* `Sounds & Other`
* `Techno`

Rationale:

The editor must not expose obsolete enum values such as `Romantic`, `Contemporary`, `Opera`, `Vocal`, or `Chamber`, and user-facing genre names must match the navigation selectors.

Implications:

* `EnumDisplay.TrackGenreDisplayNames()` returns the canonical sorted user-selectable list, not raw enum declaration order.
* Internal enum member names such as `ClassicCompilations`, `Compilations`, and `MusicalPlays` are preserved to avoid a database or backup migration.
* Legacy display aliases and persisted keys such as `Classic Compilations`, `Musical`, `Music: Musical`, and `Music: Compilations` are still normalized or preserved so older saved UI state and old import/backup values remain readable.
* Cleaning existing wrong or obsolete SQL data is an external catalog-maintenance action, not an app migration in this change.

Related:

* `TrackGenre`
* `EnumDisplay`
* `CadenzaFieldRules`
* `LibraryViewCatalog`
* `docs/business-rules.md`

## CSV Import Supports Headered And Headerless Legacy Shapes

Decision:

CSV replacement import accepts both the headered Lotus Notes-compatible CSV shape and the headerless Cadenza v1 SQL export shape.

Rationale:

Cadenza still needs to seed or recover catalogs from legacy exports. Some v1 SQL exports have no header row, so treating the first row as a header causes the `CDkey` lookup to fail. Supporting the shape explicitly keeps initial import robust without weakening native JSON backup as the preferred future format.

Implications:

* Headerless v1 rows are interpreted as `CDkey;composer;opus;title;conductor;orchestra;genre;notes;FiledAs;artist;LastModified`.
* Literal SQL `NULL` field values are treated as empty.
* Headered CSV remains the normal Lotus Notes-compatible path and still supports optional columns such as `media`.

Related:

* `CsvMusicImportService`
* `CadenzaBackupService.ReplaceFromImportFileAsync`

## Native Full-Library Backup Uses Versioned JSON

Decision:

Cadenza exports complete library backups as versioned JSON files with the `.cadenza.json` extension. The backup contains catalog data and, from corrected format version 6, configured audio roots plus last-known disc-folder and physical-file observations. It does not copy the audio files themselves or include window position, selected view, column widths, search text, or other local UI settings.

Rationale:

The SQL library needs a self-contained backup path independent of the legacy Lotus Notes CSV shape. JSON preserves the disc-with-tracks structure, supports future schema/version evolution, and avoids flattening catalog data back into a legacy import format.

Implications:

* `ICadenzaBackupService` defines the Application contract.
* `CadenzaBackupService` in Infrastructure owns SQL reads, JSON serialization, JSON replacement, CSV replacement dispatch, and incremental JSON import.
* Native export reads all payload tables inside one `Serializable` transaction owned by one fresh-context retry attempt. The exported document therefore represents one SQL state without requiring database snapshot-isolation configuration.
* Native export writes a same-directory staged file and only then replaces the selected destination, preserving an existing backup if staging or final replacement fails.
* Settings `Export library backup...`, `Replace library from file...`, and `Import new or modified library data...` are active.
* Replacement import accepts native JSON or Lotus Notes-compatible CSV files. It uses the selected file type, not a specific filename.
* JSON replacement import validates the backup before replacing SQL data. CSV replacement uses the existing CSV parser and replacement rules.
* Format 7 incremental import compares portable identities and timestamps. A changed Disc ID or reassigned track requires manual handling. An occupied track number does not identify a track. Legacy matches to existing rows require explicit confirmation and exact re-review. Rows without a modification timestamp are skipped.
* Corrected format version 6 is the first supported filepath payload and associates physical files only with their recognized disc folder. The rejected pre-release version-6 track/file association shape is intentionally unsupported.
* An approved incremental import applies reviewed observations in the same transaction as its catalog changes and durable receipt. Unresolved identities withhold dependent inventory changes. A receipt allows a retry to report the committed counts without replaying changes.
* Replacement and incremental import are SQL-only. They never enumerate, verify, move, rename, create, overwrite, or delete audio files on disk.

Related:

* `Application/Abstractions/ICadenzaBackupService.cs`
* `Application/Models/CadenzaBackupDocument.cs`
* `Infrastructure/CatalogBackup/CadenzaBackupService.cs`
* `docs/business-rules.md`

## Physical Audio Inventory Is Disc-Owned

Decision:

Cadenza associates recognized audio folders with a catalog disc through the folder's unique `DiscIndex`. Every descendant FLAC under the nearest recognized disc folder belongs only to that disc-folder occurrence. Physical files never store or infer a relationship to a catalog `Track`, because catalog tracks represent works/compositions and one work may span several physical files.

Rationale:

Disc 0907 demonstrates the mismatch directly: seven catalog entries describe seven works/composers, while the ripped disc has thirteen FLAC files and Krol's single catalog work spans five of them. Filename number, ordering, title, composer text, tags, or similarity cannot provide a reliable general mapping.

Implications:

* SQL uses normalized storage-root, `DiscFolderLocations`, and `AudioFileLocations` tables. `AudioFileLocations` has no `TrackId` or preferred-file flag.
* Migration `RenameDiscFileLocationsToDiscFolderLocations` renames the existing table and audio-file foreign key without recreating either table or losing observations. The corrected version-6 JSON property remains `DiscFileLocations` for backup compatibility.
* An optional leading physical track number is retained only for display and ordering; unnumbered FLAC files are still part of the disc inventory.
* Several disc-folder occurrences, staging overlap, split suffix folders, duplicate physical numbers, and several files for one work are normal rather than conflict states.
* Folder Tree groups FILES and MISSING by catalog disc and relative folder. NEW's Unknown tab lists the physical intake independently of catalog IDs.
* A missing configured genre directory beneath a reachable storage parent is a successful empty scan and is never created by Cadenza. An unreachable parent or enumeration failure remains an unavailable-root result.
* Scan issues belong to FILES for the affected role or combined projection. An unavailable root contributes its warning in place of cached rows.
* The editor lists all retained disc-folder paths and never displays a physical-file path for its selected catalog track.
* Manual refresh is disc/root scoped. Opening Folder Tree, switching tabs, or opening the editor reads the shared SQL snapshot and initiates no scan; the independent once-per-startup scan may already be running.
* The corrective migration removes only the rejected provisional location observations, creates the disc-owned audio-file table, and preserves the catalog, configured roots, and all on-disk files.

Related:

* `Application/Filesystem/AudioFilesystemModels.cs`
* `Infrastructure/Persistence/AudioFileLocationRepository.cs`
* `Infrastructure/Filesystem/WindowsAudioFilesystemReader.cs`
* `Presentation/ViewModels/FolderTreeWorkspaceViewModel.cs`
* `docs/business-rules.md`
* `docs/ui-behaviour.md`

## Folder Name Transformation Must Pass A Read-Only Planning Gate

Decision:

Folder Tree first implements selected-folder inspection and a read-only conversion preview. Application policy generates a stable plan between leading `dddd[a] <title>` and trailing `<title> #dddd[a]`; Infrastructure only inspects Windows paths; Presentation only selects, reports, and displays the plan. No executor or mutation command exists until the preview model and manual behavior are separately accepted.

Rationale:

The audio library is authoritative, externally synchronized data. A folder rename must not be inferred from selected file rows, stale SQL, ambiguous tokens, changed descendants, collisions, reparse points, or unsafe Windows paths. Separating planning from execution makes every rejected condition visible and gives a later journaled executor an exact entry identity and inventory fingerprint to revalidate.

Implications:

* Selected rows are deduplicated by physical disc folder. The preview begins with no folder selected and displays all descendant physical files grouped beneath their Disc ID/source folder. In this all-folder state, the per-folder detail form is hidden and replaced by neutral selection guidance; it must not show empty warning, blocked, execution, or fingerprint labels. Selecting a folder filters the evidence to that folder and reveals explicit ready/blocked planning state; clicking the selected folder again clears the selection and restores the complete grouped inventory.
* Known and unverified folders may be ready. Unknown, conflict, stale, missing, ambiguous, excluded, unavailable, and already-target entries are blocked with an explicit explanation.
* Only leading `dddd[a] <title>` and trailing `<title> #dddd[a]` are recognized. Parenthetical numbers are ordinary title text and never folder identity.
* Stage 4's accepted preview had only Close and truthfully stated that nothing changed. Stage 5 adds journaled execution without weakening that planning gate; merely preparing or closing a preview remains read-only.

Related:

* `Application/Filesystem/AudioFolderTransformationPlanner.cs`
* `Infrastructure/Filesystem/WindowsAudioFolderTransformationInspector.cs`
* `FolderTransformationPreviewWindow.xaml`
* `docs/business-rules.md`
* `docs/ui-behaviour.md`

## Folder Name Transformation Execution Is Serialized, Journaled, And Recovery Never Replays A Rename

Decision:

The Folder Tree selection and ready/blocked preview define the batch. Ready and blocked are system-validation outcomes, not user acceptance choices, and every blocked entry displays its reason. The preview footer explains revalidation, fail-fast behavior, collision protection, journaling/reversal, and the need to pause FreeFileSync and close programs using the folders. `Perform rename` is the single explicit execution action: it submits every ready entry directly and excludes blocked entries. No redundant per-entry checkbox or second confirmation dialog is required. Application revalidates the entire ready set before mutation, executes same-parent renames in deterministic fail-fast order, verifies the target inventory, and only then asks Infrastructure to reconcile the SQL location within the journal-entry transaction. A unique SQL operation/entry journal exists before mutation. Execution and recovery are serialized, and an incomplete journal blocks another rename.

Recovery verifies the original enabled root binding, exact source and target paths, catalog disc, and file inventory. It may finalize a verified completed move or establish a verified no-move outcome. Unavailable or ambiguous evidence remains pending. Recovery reconciles SQL only. A reverse requires a new separately approved preview.

The former parenthetical compatibility parser and enum value were removed after the owner confirmed all such folders had already been renamed. A data-only migration removes any remaining reproducible SQL location observations carrying that obsolete format; it never accesses or changes the audio filesystem.

Rationale:

The filesystem is authoritative and may be changed by other tools, while SQL is last-known state. Preflight cannot make a multi-folder rename atomic, so the durable journal must truthfully distinguish completed, failed, interrupted, and not-started entries and must never turn uncertainty into automatic replay.

Related:

* `Application/Services/AudioFolderTransformationExecutionService.cs`
* `Infrastructure/Filesystem/WindowsAudioFolderMutationAdapter.cs`
* `Infrastructure/Persistence/AudioFolderOperationRepository.cs`
* `FolderTransformationPreviewWindow.xaml`
* `docs/business-rules.md`
* `docs/ui-behaviour.md`

## LastModified Is Stamped By Persistence

Decision:

`Disc` and `Track` have a `LastModified` date/time field. `CadenzaDbContext` stamps added entities whose timestamp has not already been set with UTC time. For normal modified entities it uses UTC time when that is later than the retained value, otherwise the retained value plus one tick, guaranteeing strict per-entity advancement without a clock-resolution delay. Native backup restore and incremental import may set the timestamp explicitly so restored catalog metadata is preserved.

Rationale:

The timestamp is persistence housekeeping rather than user-facing editor behavior. Centralizing it in the EF context keeps normal saves, selection edits, and future write paths consistent while still allowing backup import paths to preserve existing timestamps.

Related:

* `Disc.LastModified`
* `Track.LastModified`
* `CadenzaDbContext`

## Progressive Row Loading Keeps Preview Rows Visible

Decision:

For large result views, the browser shows preview rows quickly, yields a render pass, and then loads the complete result set in a small first batch followed by larger batches. Status text must continue to indicate that loading is still in progress until completion.

Rationale:

The app should reach a usable state quickly and must not flash to an empty grey grid while the full data set is being loaded.

Tradeoffs:

* `LibraryBrowserViewModel` depends on the Presentation-owned `IUiRenderScheduler` abstraction instead of WPF dispatcher statics.
* `WpfUiRenderScheduler` keeps dispatcher-priority knowledge in the WPF executable.
* `LibraryRowsLoader` owns preview/full loading, streaming batches, cache, and preload so `LibraryBrowserViewModel` can keep navigation, search text, grouping, and selection state.
* The ViewModel still applies row updates because it owns WPF `ICollectionView` grouping and observable presentation state.
* A newer view, search, or reload cancels the preceding request-specific preview/query/projection work. Expected supersession cancellation is silent; current-request checks still guard every publication and cache boundary.
* Shared catalog preload is not canceled merely because one view stops waiting for it.

Related:

* `LibraryBrowserViewModel`
* `LibraryRowsLoader`
* `IUiRenderScheduler`
* `WpfUiRenderScheduler`
* `Phase1BProjectionSearchTests.Preview_rows_are_not_cleared_to_an_empty_grid_before_full_rows_arrive`
* `.agents/standards/ui-mechanics.md`
* `docs/quality-requirements.md`

## Complete Catalog Results Supersede Visible Preview And Partial Batches

Decision:

Ordinary catalog loads now publish one complete current result after loading finishes. The former
visible preview query and first streamed batch are no longer part of the UI path. Background
catalog/cache preload remains because it does not publish rows. For non-`ALL` views,
`LibraryRowsLoader` remembers the complete candidate identity set returned for the visible request
plus the subset admitted by disc membership and filename confidence. A later filepath snapshot
notification re-evaluates only those requested-view candidates and reloads the grid only when their
visible subset changed.

Rationale:

With current startup and query performance, the preview and partial batch were visible for only a
fraction of a second between the filepath-loading surface and the complete result. They no longer
made the application meaningfully usable sooner and instead created visual noise. Startup scan
completion also produced a second redraw after roughly one scan duration even when its SQL
reconciliation did not change the selected scope.

Tradeoffs:

* A very slow catalog query leaves the truthful loading/previous surface visible longer before any
  new rows appear.
* Scope membership comparison is set-based and happens only over the immutable SQL snapshot; it
  does not inspect the filesystem or eagerly match unrelated catalog tracks.
* A genuine PRIME/NEW/2nd SORT membership change still invalidates caches and reloads the current
  catalog view.
* A redundant notification does not cancel an in-flight current load.

This decision supersedes the visible-publication behavior in `Progressive Row Loading Keeps
Preview Rows Visible`; the older entry remains as design history.

Related:

* `LibraryRowsLoader`
* `LibraryBrowserViewModel.RefreshDataScopeMembershipAsync`
* `Phase1BProjectionSearchTests`
* `.agents/standards/ui-mechanics.md`
* `docs/ui-behaviour.md`
* `docs/quality-requirements.md`

## Navigation Category Opens Default Index View

Decision:

Clicking a navigation category selects and opens that category's `index` child view.

Rationale:

Category nodes are meaningful navigation targets, and `index` is the default view for a category.

Implications:

* The navigation tree remains the source of selected views.
* Category selection must preserve visible selected-row feedback even when focus moves away.

Related:

* `LibraryBrowserViewModel`
* navigation tree mechanics
* `.agents/standards/ui-mechanics.md`

## Typed Jump Navigation

Decision:

Typed jump is handled at the window level, except in text-entry controls.

Rules:

* Buffer letters/digits.
* Jump only after `max(500ms, Windows keyboard repeat delay)`.
* Grouped views match `LibraryViewRow.Category`.
* Flat views match the first visible column.
* Each completed typed prefix searches from the beginning of the current result set rather than from the current selection.
* A successful jump focuses the result grid so Enter and subsequent browsing keys apply to the matched row.
* Grouped positioning uses measured previous-row anchoring so group headers remain visible.
* Folder Tree applies the same anchor contract to `List files`, establishes the exact target selection/current cell before final placement, and adds UI-only trailing extent to the virtualizing items panel only for that command so a short final group can align at the viewport top without adding fake inventory rows. A data-row margin is not sufficient because WPF's virtualizing panel does not include it in the usable scroll extent.

Rationale:

Keyboard browsing should work after startup or after selecting a view without requiring an extra click in the result grid.

Tradeoffs:

* Window-level handling requires careful filtering so text-entry controls behave normally.
* Grouped views require measured WPF positioning rather than simple `ScrollIntoView`.

Related:

* `MainWindow.xaml.cs`
* `LibraryViewRow`
* `LibraryColumnLayoutViewModel`
* `.agents/standards/ui-mechanics.md`

## Keyboard Commands Are Scoped By Window

Decision:

Main-window command shortcuts are routed at window level before focus-specific browsing handling, while editor shortcuts remain scoped to the detached editor window.

Rules:

* Main window: `Ctrl+F` focuses Search, `Ctrl+D` starts a new disc, `Ctrl+T` starts a selected-row track, and `Ctrl+E` edits the selected track. In ordinary catalog views, `Ctrl+P` plays the selected disc from its preferred retained occurrence, `Ctrl+L` lists that disc's files in Folder Tree, and `Ctrl+O` opens its folder. In Folder Tree, `Ctrl+P` plays the exact selected FLAC and `Ctrl+O` opens the selected folder/file location; `Ctrl+L` remains unassigned there. Media play/pause invokes that same contextual playback only while the main window is active.
* Editor: `Ctrl+N` saves and starts another track, `Ctrl+D` saves and starts a new disc, `Ctrl+E` enables disc editing, `Ctrl+Enter` saves and closes, and Escape uses the prompted close workflow.
* Plain Enter or Tab accepts the current choice in an open editable dropdown; `Ctrl+Enter` remains available to save and close.

Rationale:

Frequent catalog work should be keyboard-operable immediately after startup, without requiring a preparatory click, while text-entry and editor behaviors remain predictable within their own window.

Related:

* `MainWindow.xaml.cs`
* `EditorWindow.xaml`
* `EditorWindow.xaml.cs`
* `QuickReferenceWindow.xaml`
* `docs/ui-behaviour.md`

## WPF Scroll Positioning Must Be Measured

Decision:

Do not rely on `ScrollIntoView` placement for precise row positioning.

Use measured realized visuals where possible:

* row viewport top
* realized anchor row position
* realized anchor row height

Rationale:

`ScrollIntoView` guarantees visibility, not top alignment. Grouped typed-jump behaviour needs predictable positioning so category/subcategory headers remain visible.

Implications:

* Downward jumps continue from actual layout and item-container generation events because virtualization/realization may not have completed.
* Fixed dispatcher-pass counts or elapsed delays are not accepted as proof of placement.
* Exact-target `RequestBringIntoView` suppression may retain a completed measured placement until a newer selection, positioning operation, unload, cancellation, or direct pointer interaction supersedes it.
* Hardcoded header heights should be avoided when measured visuals are available.
* Changes to scrolling should be manually tested in grouped and flat views.

Related:

* `MainWindow.xaml.cs`
* `.agents/standards/ui-mechanics.md`

## Editor Viewport Follow Is Visibility-Governed

Decision:

When a single-disc editor opens while at least one row from that disc intersects the ordinary result-grid viewport, the WPF executable may follow that disc for the editor session. User navigation retains follow while any row from the disc remains visible and permanently ends follow once a user-originated change settles with no disc row visible. Application-controlled reload and virtualization are not user takeover.

On a followed save, the exact saved row is selected and the viewport is positioned to maximize visible rows from that disc, preferring later rows when equivalent windows exist. The existing view, scope, search, sorting, and grouping remain authoritative. A newly created disc may receive follow only after its persisted internal identity is present in the current projection.

Rationale:

The editor is a separate window, so keeping the edited disc visible reduces mistakes when adding or reviewing tracks. Visibility is the user's takeover signal; fixed elapsed delays and transient collection state are not reliable proof on different machines.

Implications:

* `Disc.Id`, `Track.Id`, and the editor session version identify save/reload work; `DiscIndex` is never used as runtime identity.
* `MainWindow` owns user-input observation and session coordination, while `LibraryRowsGridViewManager` owns measured WPF visibility and positioning.
* `LibraryBrowserViewModel.RowsLoaded` is the observable projection-completion boundary for takeover settlement.
* The feature never changes search, scope, view, sort, grouping, or row order to reveal an absent disc.
* Closing the editor invalidates the follow session and late save positioning.

Related:

* `EditorViewportFollowSession.cs`
* `LibraryDiscViewportWindow.cs`
* `LibraryRowsGridViewManager.cs`
* `MainWindow.xaml.cs`
* `docs/ui-behaviour.md`

## Double-Click And Media-Key Behavior Are Remembered Local Interaction Settings

Decision:

Ordinary catalog row double-click is a remembered per-user choice between `Open in editor` and
`Play disc`. Missing or invalid state defaults to `Play disc` for compatibility. Folder Tree
double-click remains exact-file playback. The media play/pause key invokes the active browsing
surface's same playback command as `Ctrl+P`.

Native `WM_APPCOMMAND/APPCOMMAND_MEDIA_PLAY_PAUSE` is consumed at the active main-window boundary
in both modes. Successful handling returns Win32 `TRUE` so the command is not forwarded to the
shell or another media application. Standard mode additionally accepts WPF `Key.MediaPlayPause`;
the optional `Alternate media key handling` mode disables that supplementary WPF route and is
native-only. All routes mark input handled only after the contextual command can execute. Settings
store stable symbolic names, not enum ordinals.

Rationale:

Editing-oriented and listening-oriented workflows can choose their preferred ordinary-row
gesture without changing Folder Tree's physical-file meaning. An explicit alternate Windows
message route accommodates keyboard/driver differences without risking double execution or
system-wide interception.

Related:

* `Presentation/ViewModels/LibraryInteractionSettingsViewModel.cs`
* `Presentation/Services/UserInteractionSettings.cs`
* `MediaKeyInputRouting.cs`
* `MainWindow.xaml.cs`
* `docs/business-rules.md`
* `docs/ui-behaviour.md`
* `docs/quality-requirements.md`

## Column Virtualization Remains Disabled For Result Grid

Decision:

Column virtualization remains disabled for the result grid unless there is a measured reason to re-enable it.

Rationale:

The app has few visible columns, and dynamically rebuilt view-specific columns previously interacted badly with stale virtualized visuals.

Tradeoffs:

* Disabling column virtualization may be theoretically less optimal for very wide grids.
* In this app, the reliability and simplicity tradeoff is currently preferable.

Related:

* `MainWindow.xaml`
* result-grid mechanics
* `.agents/standards/ui-mechanics.md`

## Build Verification With Running App

Decision:

When the running WPF app locks output DLLs, compile to a temporary output path:

`dotnet build Cadenza.csproj -p:OutDir=C:\Tmp\CadenzaBuild\`

Rationale:

This verifies compilation without requiring the user to close the running app.

Implications:

* Normal full-solution build remains preferred when possible.
* Temporary-output builds are acceptable for compile verification when the running app locks DLLs.

Related:

* `README.md`
* `AGENTS.md`
* `.agents/standards/coding-standards.md`

## Folder Tree Uses One Workspace Per Canonical Genre

Decision:

Every canonical music genre exposes `folder tree` after `index`, backed by its own reusable four-pane workspace and three seeded storage roots. Panes use the canonical `MUSIC`, `LESS GOOD`, `CD-RIP`, `Unknown` order; `MUSIC` is the initial default, while later explicit selections and column widths are persisted per genre. The former `CD-RIP` default is migrated once and legacy Neoclassical settings remain readable.

Rationale:

The disc-owned filesystem model is genre-independent. Reusing one scope catalog and one workspace implementation avoids divergent behavior while preserving each genre's independent browsing state and keeping ordinary startup responsive.

## Text Size Is A Semantic Additive Offset

Decision:

Local UI settings persist one integer text-size offset from `-2` through `+4`. WPF applies it to semantic text resources (`Small` through `Title`) and the library row-height resource. Button labels scale; fixed icon glyphs do not.

Rationale:

An additive offset preserves meaningful relative differences between existing text roles and gives the owner a predictable increase/decrease control without treating WPF device-independent units as literal pixels.

## External Actions And Managed Notes Remain Explicit Folder-Side Workflows

Decision:

File-manager reveal and external playback launch only from explicit commands on retained physical targets. Reveal shell-opens a selected disc folder or a physical file's containing folder through Windows and does not promise exact file highlighting. Folder Tree playback accepts the exact selected FLAC. An ordinary catalog row identifies its disc rather than a physical file. `Play disc` and `List files` preserve the user's selected scope: `PRIME`, `NEW`, and `2nd SORT` score only active files in `MUSIC`, `INCOMING`, or `LESS GOOD`, respectively, without cross-role fallback; `ALL` scores files across every retained role. In `ALL`, role priority (`MUSIC`, `LESS GOOD`, then `INCOMING`) breaks equal scores and determines the first-file fallback only. They choose the earliest strongest credible candidate and fall back to the first eligible FLAC when no candidate is credible. The optional initial physical-track digit run is verified against `PhysicalTrackIndex` and removed with every following non-alphanumeric separator; it never participates in work matching. Structured numeric components ignore insignificant leading zeroes. Explicit work identifiers recognize numeric and case-insensitive letter-first forms such as `C1` and `f1`. A later bare number is work-number evidence only when it immediately follows the same work-type token that anchors a labeled catalog number, such as `Sonata 20` for `Sonata no. 20`; arbitrary and movement numbers remain unrelated. Catalogue-number parsing preserves punctuation and adjacency for numeric and Roman values. Whitespace may separate a scheme from its first value, but whitespace after that value ends the identity; an attached suffix, directly attached punctuation separator—including decimal-style comma as in `op.20,6`—or explicit subnumber label may extend it. `no`/`nr`/`number` labels are case-insensitive, singular or plural, and accept optional periods. For the default opus scheme, an explicit label permits omission of `op`/`opus`, while unlabeled whitespace remains unrelated. A plural labeled numeric range contains each catalog subnumber within its inclusive bounds. This keeps `10.1`, `20,6`, `12_2`, `23-2`, `6 nr. 7`, and `Op 6 Nos 7-9` structured while excluding separated movement markers in `D 959 I.` and `Hob. XV - I.`. Stored `Hob. XV 7` therefore compares as the catalogue identity `Hob. XV`, while the title's `Piano Trio no. 7` supplies the separate work number. A close work-title suffix inside a compound filename token is supporting evidence only with at least two matching structured work-number/opus/key signals. A definite work-number, opus, or musical-key conflict disqualifies a candidate; missing evidence remains neutral. Key comparison normalizes German `B-Dur`/`B-Moll` to English B-flat and German `H` to English B-natural. The score and result are never persisted and do not claim that the selected catalog work maps to the file or that the player queues the rest. `Open folder` remains occurrence-oriented and uses the first preferred eligible folder. Cadenza stores no file-manager or player executable. Physical paths shorter than 260 characters retain the ordinary Windows shell handoff, which is successful when Windows returns without an exception even if an existing application is reused and no new `Process` wrapper is returned. Because that handoff can falsely appear successful when a legacy player rejects a long path, paths of 260 characters or more resolve the current file-association executable at invocation time and start it directly with the untouched physical path as one structured argument; the association is never persisted or changed, and association/process-start failure is reported truthfully. Direct executable launches require a process wrapper. Managed `Cadenza Notes.md` files require a complete preview and explicit write, use a versioned marker, block unmanaged collisions, revalidate immediately before same-directory atomic publication, and stop a batch at its first failure.

Rationale:

SQL paths are last-known observations and catalog tracks are works rather than physical-file identities. A confidence-gated, read-only filename choice improves the usual playback starting point without inventing durable identity. Restricting scoped modes to the role represented by the selected tier preserves their meaning; allowing `ALL` to compare every retained role preserves its meaning and supports split collections whose best match is not yet in `MUSIC`. Keeping scoring in Application, occurrence selection in Presentation, and Windows launch validation in Infrastructure preserves those boundaries and prevents implicit I/O, unsafe overwrite, or a false catalog-track/file association. Presentation may expose typed credible-match/fallback and multi-active-role metadata from that same transient resolution. In `PRIME`, `NEW`, and `2nd SORT`, ordinary selection reports uncertainty only when a scattered disc has no confident target in the selected role; `ALL`, single-role discs, and confident matches retain ordinary selection status. Successful Play using deterministic fallback reports that the first available file was selected before the Windows handoff result, while launch failure remains controlling.

## Interactive Cadenza Is Single-Instance

Decision:

Acquire a named mutex before constructing the application host. A second normal interactive launch reports that Cadenza is already running and exits before database, import, recovery, or filesystem initialization. UI automation uses a separate mutex identity.

Rationale:

Several in-process coordinators and caches assume one interactive owner. Enforcing that topology is safer and clearer than distributing synchronization across persistence, snapshots, and filesystem workflows.

## Audio Root Paths Are One Workstation's Configuration

Decision:

One Windows-local workstation profile claims each writable SQL catalog before startup migration or catalog mutation. The profile stores up to three optional tier paths and the SQL roots keep their stable logical keys. A blank tier excludes its roots and retains history. A physical remap retires previous observations as stale. Transfer uses a native backup restored into a fresh catalog after the current owner resolves journaled work. The shared workstation lease covers scans, transformations and recovery, root remaps, cleanup, import, and catalog changes that can change location identity.

Rationale:

Physical paths describe the current workstation rather than catalog content. Stable keys preserve portable observation identity without allowing a backup or shared SQL history to overwrite local path configuration.

## Durable Mutation And Read-Snapshot Publication Are Separate Outcomes

Decision:

Repositories and backup persistence do not refresh `AudioLocationSnapshot`. Application orchestration invokes `AudioLocationSnapshotPublisher` only after durable mutation/import completion. A failed or cancelled publication is reported as a nonfatal warning and never causes the committed operation to be retried or described as unsaved. Warning observers are invoked independently; one observer failure cannot escape publication or prevent later observers from receiving the warning.

Rationale:

The snapshot is a derived read model. Treating its refresh as part of persistence could produce false failure and unsafe retry after a successful commit.

## Presentation Construction And Shared Grid Mechanics Stay Narrow

Decision:

Use separate Folder Tree and disc-editor workspace factories, a dedicated editor lookup-suggestion collaborator, and separate WPF action roles for backup, workstation settings, help/about, and update checking. Share stable result-grid browsing mechanics through `DataGridRowsViewManagerBase<TRow>` and its composed pure `DataGridVerticalNavigation` resolver: standard vertical targets, missing-selection origin, page clamping, positioning generations, current-cell completion, viewport measurement, and first/last-row placement have one owner. Derived managers retain only genuine differences such as catalog range/horizontal behavior, catalog grouping policy, Folder Tree nested grouping, and the command-specific verified group-at-top `List files` workflow.

Rationale:

This reduces dependency clusters and prevents ordinary and Folder Tree keyboard behavior from drifting without inventing a generic workspace model or forcing distinct grid semantics into one abstraction. Command-specific trailing scroll extent may support `List files`, but shared End/PageDown/Down boundary placement must compensate for it and leave the final row at the viewport bottom.

## Historical NEW Intake

The earlier NEW-only intake used a separate read of the staging base's `-incoming-` folder. The Explicit Audio Sources decision supersedes that behavior.

## Folder Tree Shows Missing Audio By Scope

Decision:

Every scope has FILES for recorded locations from a successful scan. MISSING shows confirmed missing files and previously found files under unavailable roots in the selected tier and genre. The display uses `missing (root unavailable)` for previously found files while SQL retains their last-known status. Unverified and stale evidence stays in SQL pending local reconciliation. Successful reconciliation can retire a complete missing disc inventory when the same Disc ID has one known inventory with exactly the same unique physical track numbers. Either inventory can span folders with distinct split suffixes across enabled and available roots. Per-file reconciliation also retires a confirmed missing observation when the same catalog `Disc.Id` has a `Known` file elsewhere whose basename and extension match under case-insensitive Windows semantics. Per-file matches keep every unmatched missing file. Within a currently verified disc folder, the owner approved automatic cleanup when each missing file has a distinct current match by normalized work and movement and compatible performer credits. A missing parent folder is removed only when no retained child evidence remains. `Forget selected...` in MISSING confirms SQL-only cleanup of eligible confirmed missing observations. A missing folder is removed with its child observations, and a missing child under a known folder can be removed independently. The repository revalidates every target in the same transaction.

Rationale:

Showing confirmed missing files in their actual storage scope keeps routine browsing focused on available audio and gives operators a specific place to investigate absences. Exact filenames for the same disc provide sufficient evidence for individual moves after a successful scan confirms absence. Matching the complete numbered inventory across the split parts covers a move with renamed files under the owner's convention that copies receive new Disc IDs. An unavailable root contributes its warning to FILES. Showing its last-known files in MISSING keeps these paths visible until recovery while preserving the earlier observations in SQL. A subsequent scan can rediscover an observation removed by a manual forget operation.

## General Music Aggregates Folder Trees And Startup Scans Once

Decision:

General `Music` has its own stable `folder tree` view immediately after `index`. It aggregates all 18 genre roots in the selected tier and all enabled roles under ALL. Every location row keeps its concrete root key for refresh, transformation, reveal, playback, notes, and cleanup. General Music keeps its `AllMusic` persisted key. Under NEW it shares the same intake as each genre.

After the main window is shown, the interactive role starts the same executable as a private low-priority worker. A bounded versioned same-user pipe carries root summaries and issues. Parent and child verify peer process IDs. The parent assigns a kill-on-close Windows job before granting the admitted SQL connection and writer profile. The worker verifies the existing claim and runs Application root reconciliation. Progress is coalesced on the parent dispatcher. Verified terminal or confirmed partial reconciliation triggers one parent snapshot publication. The first desktop filepath read can run while the worker is active. Snapshot and reconciliation SQL transactions take a shared and exclusive lock on the same catalog-scoped resource before touching tables. The lock ends with the transaction. This preserves a consistent read while preventing the two transactions from deadlocking over their table locks.

Restoring Folder Tree at startup does not make filepath preparation a startup prerequisite. Browser initialization completes first, the selected workspace is captured for contained background preparation, and snapshot loading runs outside the WPF dispatcher. Its indeterminate loading surface remains non-modal and accessible; navigation stays available, and late completion never changes the user's selected view.

Rationale:

The collection-wide workspace removes the need to inspect 18 genres separately without flattening concrete filesystem identity. Starting the scan after window publication keeps startup responsive while making newly missing/stale evidence appear without a required first manual refresh. A worker thread is sufficient for Folder Tree snapshot preparation, but production acceptance proved that physical enumeration and SQL reconciliation must be isolated from the WPF process itself. Idle process priority makes interaction dominant; deferred reconciliation and one parent snapshot load bound database/materialization cost. Capturing the workspace prevents delayed preparation from overriding newer navigation. Manual-refresh gating prevents duplicate reconciliation and preserves truthful command/status state.

Presentation dispatches each filepath-location notification to the captured UI context at most once,
then enters a separate contained handler. `SynchronizationContext` object identity is not a valid
UI-thread-affinity test: WPF may provide a different context instance on the same dispatcher thread,
and recursively redispatching on reference inequality can starve the dispatcher indefinitely.

Running startup progress is distinct from filepath-location publication. It is coalesced at WPF
`Background` dispatcher priority so input wins, applies only newly added cumulative root results,
and never rebuilds bound Folder Tree rows. Terminal worker state causes one parent snapshot refresh
and one location-change projection.

## Library Browsing Uses A Persistent SQL-Snapshot Data Scope

Decision:

The main-window selector always begins with `ALL`; configured limiting tiers follow in the visual order `PRIME | NEW | 2nd SORT`. `PRIME` means active
`Known` `MUSIC` membership; `2nd SORT` means active `LESS GOOD`; `NEW` means active
staging plus catalog discs with no active location anywhere; and `ALL` means the complete catalog.
Staging is displayed as `INCOMING`, while internal `CD-RIP` identities, stable keys, configuration,
backup compatibility, migrations, and physical paths remain unchanged.

Application first classifies immutable snapshot data by `Disc.Id`. A separate pure Application
confidence index groups active known filename candidates by disc/role and reuses the playback matcher.
Candidate sets are prepared lazily only when a requested-view track encounters their disc/role;
filename normalization, key/work-number evidence, and per-scheme catalog-number parsing are then reused
for every comparison against that set. No tier result or catalog-track/file identity is persisted.
Within a limiting ordinary view, no current-tier confidence plus confidence elsewhere excludes the
track; current-tier confidence includes it even when another tier matches; no confidence anywhere
keeps it as uncertain; and `ALL` remains complete. Presentation applies this track refinement only to
ordinary catalog rows returned by the requested view, rather than pre-matching the complete catalog,
while Folder Tree remains disc-based. Presentation caches the resulting rows and their complete
requested-view candidate/visible identity sets by scope and rejects superseded publication. When a
newer filepath snapshot arrives during an older visible load, Presentation awaits that load before
comparing the latest membership. Unchanged membership publishes nothing again; changed membership
retains the complete current rows until their atomic replacement is ready. A direct ordinary-catalog scope change carries the outgoing selected
row identity into the destination: exact identity wins; if only the `Disc.Id` survives, the first
visible entry for that disc is selected; and if the disc is absent, selection is cleared and the view
is reset to the top with a truthful status message. Because `ALL` is the complete catalog, a row
arriving from a limiting tier must restore exactly there. Folder Tree uses FILES and conditional MISSING for each storage scope.
NEW also shows Unknown for the shared intake of physical FLACs.
Scoped
catalog Play/List/Open uses only the selected storage role; `ALL` Play/List compares all retained roles while role preference breaks equal matches and determines fallback. A still-visible uncertain scattered-disc row may report that the current tier lacks confidence without changing scope or targeting. Backup,
restore, import, settings, editing, editor lookup suggestions, and editor file locations remain
global. Switching scope performs no filesystem scan. A blank configured tier path removes its selector and physical evidence from the shared UI snapshot, including `ALL` physical matching, but never removes catalog rows or retained SQL observations. A persisted selection for a disabled tier normalizes to `ALL`.

Rationale:

The SQL filepath snapshot already provides a stable shared source for role membership and transient
track-confidence evidence without turning navigation into filesystem I/O. Keeping global query
services unchanged protects editing and transfer workflows, while separate pure disc-membership and
track-confidence policies keep Folder Tree semantics distinct from ordinary row refinement without
duplicating filename rules. The `NEW` fallback keeps unfiled and unresolved catalog material visible
for sorting and cleanup without misclassifying a disc that still has any active role.

## Official Windows Releases Use Ordinary ReadyToRun

Decision:

Publish official `win-x64` releases as self-contained, single-file, ordinary non-composite
ReadyToRun builds. Keep `PublishReadyToRunShowWarnings` enabled in both the Visual Studio publish
profile and repository installer script. Do not infer approval for Composite ReadyToRun, trimming,
Native AOT, or tiered-compilation changes from this decision.

Rationale:

The owner observed roughly a half-second startup improvement with the experimental ReadyToRun
build against the real catalog and accepted the measured size tradeoff: approximately 10.65%
larger published payload and 12.33% larger installer. Ordinary ReadyToRun reduces startup JIT work
without changing application behavior or architecture. Keeping both release entry points aligned
and warnings visible prevents silent packaging drift. This is an accepted release configuration,
not a guarantee of a fixed speedup on every machine.

## Cadenza Naming And Legacy Compatibility

Decision (2026-10-02):

The owner requested the entire repository use Cadenza: projects, assemblies, namespaces/types, filenames, resources, XAML, tests, scripts, publish profiles, and documentation. This supersedes the narrower 2026-09-30 branding phase, which kept MusicLibrary internal identities. The checkout is D:\Visual Studio\Cadenza; open/build Cadenza.slnx.

Canonical settings live under %APPDATA%\visualtech.dk\Cadenza. WPF startup copies only missing configuration/UI files from the legacy profile through Presentation UserSettingsDirectory; complete copies are atomically published and never replace current files. WPF configuration reads MusicLibrary/MusicLibraryImport as legacy aliases, with explicit Cadenza values taking precedence. Saving a connection writes the canonical key without changing its SQL database value. New setup suggestions use Cadenza.

No SQL database, catalog/view key, table, column, or EF migration ID is renamed. Native backup JSON stays at the same schema/version; new exports identify Cadenza and use .cadenza.json, while old .musiclibrary.json/generic JSON remains readable. New managed notes use the Cadenza filename/marker; old filenames/markers are recognized and existing files are updated in place after explicit preview/write. Changing the preferred target between preview and execution blocks the write. Both filename/temporary-file generations stay outside audio rename inventory.

Normal Cadenza startup acquires current and legacy production mutexes before host/configuration work so older installations cannot run concurrently. UI-test/worker identities use Cadenza and remain independent. Inno AppId is unchanged; upgrades keep their directory and clean only known legacy program files/shortcuts. Official publishing starts from a verified fresh output directory, retaining historical installers/hashes.

Exact old installer names/hashes in historical release records, Git metadata/remotes, third-party licenses, and catalog input files remain evidence/data rather than active product names.

Related: CadenzaConfiguration.cs, Presentation/Services/UserSettingsDirectory.cs, SingleInstanceApplicationGate.cs, Application/Filesystem/ManagedNotesModels.cs, Infrastructure/Filesystem/WindowsManagedNotesFileStore.cs, installer/Cadenza.iss, and .agents/implementation-plans/completed/2026-10-02-complete-cadenza-rename.md.


## Performer Selection Deletion (2026-10-02)

A live Windows .NET Runtime crash record confirmed ArgumentOutOfRangeException (substring length -1) in the performer-line completion method. Removing the initial selected performers while leaving their trailing separator creates a leading CRLF with caret zero. The previous backward search included character zero and calculated lineStart greater than the caret.

The WPF-only PerformerTextCompletion collaborator now ignores pure removal and undo/redo, requires a positive in-range caret before searching backward, and preserves the bound Text property with SetCurrentValue. Its reentrancy guard always resets in finally. EditorWindow retains keyboard-focus gating and delegates only this text mechanic; metadata templating, persistence and application rules are unchanged.

Native Delete and Backspace reproduced the exact old exception in windowless STA regression tests. Twelve fix cases cover selected/whole/character deletion, surviving leading newlines, insertion and suffix selection, middle-line editing, continued two-way binding, and deletion in a new track templated from an existing disc without mutating its source track. Full desktop automation and connected-editor native undo remain outside this non-UI verification.

Focused review also reproduced a culture-sensitive prefix match whose displayed name is shorter than the typed prefix (case differences plus an ignorable Unicode soft hyphen). The completion rejects shorter matches before calculating suffix selection length. A Danish-culture routed-text regression confirms that the original text is preserved without an exception.

Final verification: Debug and Release solution builds are clean with 0 warnings/errors; complete non-UI suite passes 717/717. Version 2.4.6 is packaged in artifacts/installer/CadenzaSetup-2.4.6.exe with SHA-256 4D1E672B07B0ED709B8661850ED522250CB07BCDD5FB0E3E8F721697A08C0354. No installer was launched or installed; owner desktop acceptance remains pending.

## Repository Source Layout (2026-10-02)

The owner requested a tidy checkout after moving it to D:\Visual Studio\Cadenza Music Library. Keep Cadenza.slnx, Directory.Build.props, the tool manifest, and entry-point documentation at the root. Group production projects under src and automated tests under tests; group the executable's source files by responsibility inside src/Cadenza. This preserves all existing layer boundaries, namespaces, assembly identities, version metadata, and runtime C# code.

App.xaml remains at the executable project root. Window XAML lives under Windows and uses /Cadenza;component/Assets/Icons/Cadenza.ico so the same icon resolves from any nested view. The shared FolderTreePane lives under Controls. Mechanics, Services, Configuration, and Startup hold their existing executable-owned collaborators. Project default item globs are now isolated from the other layers and tests, so the former root project's blanket exclusions are unnecessary.

Solution/project references and the source-inspecting test paths are explicit. The tooltip contract test searches the complete executable tree and asserts that both main/editor windows and the reusable pane are included. Source inspection and compiled-resource checks confirm all ten views/controls, App.baml, and the icon remain included. Current build/run/EF commands use the new project paths; Visual Studio and script publishing continue to target the repository-root artifacts directory.

Verification: clean Debug and Release builds (0 warnings/errors), complete non-UI suite 717/717, all six solution projects/references resolved, PowerShell scripts parsed, publish profile destination evaluated, and isolated self-contained x64 ReadyToRun/Inno packaging succeeded. Validation installer: artifacts/validation/repository-layout/installer/CadenzaSetup-2.4.6-layout-check.exe (54,763,471 bytes; SHA-256 C93DCCFC40621885FD32ACA3BFFA055AA1E8CE844025B9E8262A5C511CE00117). Its 12-file publish payload totals 174,757,862 bytes and contains no appsettings.json or legacy-named binary. The original release installer is preserved at its existing recorded hash; validation packaging is not a replacement release.

The source baseline and layout-manifest.json are saved at C:\Users\Ruben\AppData\Local\Temp\Cadenza-Layout-Baseline-113eb9c0130d4b30920a1d2f0cfbf782. All 342 relocated source files matched their original hashes before path edits; runtime C# across all five production projects remains byte-identical. Existing earlier uncommitted work, Git metadata/remotes, Visual Studio caches, import data, settings, SQL, and audio folders are retained. Generated project bin/obj directories were cleared with in-repository and reparse validation, then recreated inside src/tests. Reopen the root solution in Visual Studio after this physical layout change.

## Main Window Display Name And 2.4.7 Packaging (2026-10-02)

The owner renamed the main-window title to Cadenza Music Library and requested a new installer containing it. Preserve that display title and the owner's solution filename Cadenza Music Library.slnx. Keep the existing Cadenza executable/project/assembly identities and installer AppId. Patch version 2.4.7 distinguishes this packaged build from the preserved 2.4.6 installer.

The XAML source-inspection tests identify the repository using the shared Directory.Build.props marker rather than a specific solution filename. Current documentation commands quote the solution's spaces. The previous layout cleanup's malformed documentation-only layer/icon paths are corrected; no production C# behavior was changed for this release.

Debug and Release builds are clean and the full non-UI suite passes 717/717. The compiled MainWindow BAML in both Release outputs contains the requested title. Official self-contained win-x64, single-file, ordinary ReadyToRun packaging succeeds through installer/build-installer.ps1. The new artifact and hash are recorded in progress/HANDOFF; installation and visible owner title acceptance remain manual.

## Catalog Genre After a Folder Move (2026-11-24)

After verifying every enabled genre root in one scan batch, Cadenza can update the catalog tracks for a recognized Disc ID found in a single configured genre. This also aligns previously scanned moves whose old locations have cleared. All parts of a split disc must be accounted for. A conflicting or ambiguous Disc ID, a retained missing split part, an incomplete scan, or mixed catalog genres preserves the existing genre assignments.

The configured root keys determine the physical genre. SQL revalidates the current root bindings, completed scan timestamps, and catalog identity under the filepath snapshot lock before applying the change. The startup worker and explicit refresh use the same synchronization policy. An editor refresh limits updates to its selected discs. Browser caches reload after a committed genre change, and an editor save preserves a genre its user did not edit. See BR-14.18 and UI-33.21.

A scoped Folder Tree refresh uses newly absent or retained missing disc folders and differing physical genres to identify the affected Disc IDs. It reuses the active pane's scan evidence and checks those identifiers in the remaining enabled roots within the same batch. The shared snapshot publishes the source and destination together. A selected filesystem scan reads audio files beneath requested folders and respects nested recognized disc ownership. See BR-14.19.

## Folder Tree Double-Click Opens Edit Music (2026-11-24)

A double-click on a catalog-linked file in a docked or detached Folder Tree opens Edit Music. Cadenza chooses the strongest unique credible filename match on the linked disc and uses the first catalog track when the filename is inconclusive. The editor uses its existing unsaved-changes prompt. Explicit Play and playback shortcuts target the selected physical file. The editor groups its read-only paths under a single Disc filepaths heading, with the field spanning the area beside Open folder. See BR-17.5, UI-33.7, and UI-37.8.

## Code Review Remediation (2026-11-24)

Enabled SQL bindings have unique normalized paths. An inactive binding keeps its stable key and observations while another tier uses that path. Startup reads back the committed roots and uses them for tier controls, scans, intake, and path actions. The main-window panel persists unresolved storage failures and offline warnings. The previous 2.5.0 reader rejects repeated root paths even in native v7.

Full replacement prepares an immutable payload before confirmation and checks its digest and relevant SQL bindings before writing. Readable native backups with reconstructible identities restore repairable catalog values and isolated filepath evidence. The existing version 7 record fields carry original values during re-export. SQL persists local verified move evidence for destination projection and receipts for ambiguous commit recovery. A later successful local scan can verify a move after restore or repair. SQL downgrade guards protect evidence the earlier schema cannot represent.

## Manage Genres (2026-11-25)

The SQL catalog owns genre definitions with stable keys, Composition or Disc view types, and a per-genre credit rule. The existing genre names and storage associations are the initial definitions. Music is the combined view. Sounds & Other uses the standard Disc rules. The earlier fixed-genre decision describes the historical baseline.

Explicit full-path sources can share a tier. A reviewed path handover creates a fresh active binding and retains the previous observation history. Nested scanning follows the most specific source. Deleting a genre requires either a replacement genre or Unassigned and deactivates its sources.

Format 8 exports genre definitions and associated sources. Full restore keeps recoverable genre errors for repair, retains foreign sources as inactive, and leaves local preferences in their existing files. Incremental import preserves existing definitions and presents conflicts in review.

## Explicit Audio Sources and Tier-Wide Unknown (2026-11-26)

Manage Genres commits all audio sources through reviewed full paths and tiers. Existing SQL bindings carry forward. Startup adopts the former intake once when its ownership is clear, and a new catalog begins with its historical placeholders inactive. Recovery uses the committed binding and journal evidence. Sources without a genre retain the saved genre of recognized discs.

Normal scans reconcile loose FLACs and unmatched numbered paths together with known observations. Folder Tree shows Unknown only when the current tier has unmatched rows. ALL combines enabled sources, and each physical path has one current owner. Failed scans retain prior evidence. Format 8 retains optional source associations and keeps foreign descriptors inactive. Unmatched inventory is rebuilt after replacement.

## Manage Genres Configuration (2026-11-26)

Tier labels and navigation order belong to the SQL catalog. Stable storage roles, genre keys, and spacer identities survive display edits. Music stays first. The workstation stores the Manage Genres size with its UI state.

A configuration CSV supplies the complete active source folder list through TierName, GenreName, and SourcePath. The receiving catalog supplies genre and tier definitions. Unfamiliar tier names require an explicit mapping before review. Arrange Genres sets menu order independently of the file. Import reviews folder additions, reassignments, and deactivations. The original preset uses the three fixed F: base paths and the ordinary NEW intake. Reset covers the complete configuration and requires a surviving destination or Unassigned for tracks in each retiring genre. Import and reset preserve displaced source history.

Full native backup replacement can restore optional version 8 presentation settings. A readable backup with missing or unusable settings can still restore its catalog. Incremental import preserves the receiving presentation choices.


## Genre Navigation Follows Tier Sources (2026-11-28)

Music is available in each enabled tier. ALL shows every active genre. A limiting tier lists the genres with an enabled assigned source there, including offline sources. The saved Arrange Genres order continues to place the visible genres and spacers.

Startup uses the verified source bindings already loaded before the window opens. Closing Manage Genres refreshes from the committed inventory after an edit or CSV import. If an open view disappears, Music opens the equivalent view or Index. Music Folder Tree carries files from sources without a genre.

## Actionable Audio Folder Warnings (2026-11-28)

An automatic missing-source warning requires a saved audio-file reference under that source, including unmatched audio files. The main-window error panel, Folder Tree FILES, and the startup issue count use the same condition. Explicit refresh and configuration review display their availability details. The persistent error panel uses read-only text that supports native selection and copy.
