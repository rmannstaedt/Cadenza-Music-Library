# Cadenza Architecture Guide

Cadenza connects a personal music catalog to the audio folders on a Windows workstation. A catalog track can describe a complete work with its own credits and notes, while the recording can span several FLAC files. Cadenza keeps these details in separate parts of the model so collectors can catalog music at the level they want and still find the audio.

The desktop app uses C# and WPF on .NET 11, with MVVM for presentation and EF Core 11 for SQL Server persistence. The Windows x64 installer carries the .NET runtime. The workstation connects to a reachable SQL Server instance, including LocalDB. [Executable project](../src/Cadenza/Cadenza.csproj) · [Infrastructure project](../src/Infrastructure/Cadenza.Infrastructure.csproj) · [Installation guide](INSTALLATION.md)

## Project boundaries

The **Cadenza** executable is the composition root. Its host connects application interfaces to SQL and Windows implementations and supplies the services used by the view models. The arrows show direct project references.

```mermaid
flowchart TD
    desktop["Cadenza<br/>WPF executable"]
    presentation["Presentation<br/>View models and UI state"]
    infrastructure["Infrastructure<br/>SQL and Windows adapters"]
    application["Application<br/>Use cases and contracts"]
    domain["Domain<br/>Catalog model"]
    desktop --> presentation
    desktop --> application
    desktop --> infrastructure
    presentation --> application
    infrastructure --> application
    presentation --> domain
    infrastructure --> domain
    application --> domain
```

| Project | Owns | Start here |
| --- | --- | --- |
| `Cadenza.Domain` | Disc and track entities, catalog identifiers, and enums | [Disc](../src/Domain/Entities/Disc.cs), [Track](../src/Domain/Entities/Track.cs) |
| `Cadenza.Application` | Queries, editing, validation, view projection, and contracts for persistence and external actions | [CadenzaQueryService](../src/Application/Services/CadenzaQueryService.cs), [CadenzaEditingService](../src/Application/Services/CadenzaEditingService.cs) |
| `Cadenza.Infrastructure` | EF Core mappings, migrations, repositories, import and backup formats, and Windows filesystem adapters | [CadenzaDbContext](../src/Infrastructure/Persistence/CadenzaDbContext.cs), [DiscRepository](../src/Infrastructure/Persistence/DiscRepository.cs) |
| `Cadenza.Presentation` | View models, commands, navigation, row loading, and workstation UI state | [LibraryBrowserViewModel](../src/Presentation/ViewModels/LibraryBrowserViewModel.cs), [LibraryRowsLoader](../src/Presentation/Services/LibraryRowsLoader.cs) |
| `Cadenza` | WPF windows, keyboard and grid mechanics, startup, and dependency wiring | [App](../src/Cadenza/App.xaml.cs), [CadenzaHostFactory](../src/Cadenza/Startup/CadenzaHostFactory.cs), [MainWindow](../src/Cadenza/Windows/MainWindow.xaml.cs) |

Changes to which rows a composer view includes belong in Application projection. Changes to how a selected row comes into view belong in WPF. SQL access stays behind the Application contracts. [Project guide](PROJECT_GUIDE.md) · [Architecture boundary tests](../tests/Cadenza.Tests/ArchitectureBoundaryTests.cs)

## Catalog records and file locations

SQL Server holds the live catalog and the last-known audio locations. A disc holds shared details such as media, audio format, and filing label. Its catalog tracks hold the work title, genre, credits, and notes. These identities serve different purposes. [Entity mappings](../src/Infrastructure/Persistence/CadenzaDbContext.cs) · [Catalog business rules](business-rules.md#br-02--disc-identity-and-disc-number-are-different-concepts)

| Identity | Purpose |
| --- | --- |
| `Disc.Id` | Internal database key used by `Track.DiscId` and linked folder observations |
| `Disc.DiscIndex` | Positive, unique catalog number shown as **CD** and read from recognized folder names |
| `Track.TrackIndex` | Stable number within a catalog disc, used for ordering and legacy import identity |
| `Disc.PortableId` and `Track.PortableId` | Stable cross-catalog identities carried by native backups and used in incremental import |

A folder named `0142 Symphony recordings` can resolve to catalog number `0142`. SQL records the folder occurrence under its source and links it to the disc. Each recognized FLAC belongs to that occurrence. Split folders such as `0142a` and `0142b` can both resolve to the same disc, and filename numbers serve as physical file metadata. [Location mappings](../src/Infrastructure/Persistence/AudioFileLocationModelConfiguration.cs) · [Folder naming and refresh](USER_GUIDE.md#folder-tree-and-audio-filepaths)

**Manage Genres** saves genre definitions, credit requirements, source paths, and tier settings in SQL. Genres have stable keys, which let display names change while retaining catalog assignments. Each source has a tier and can optionally have a genre. Workstation preferences such as column widths and window position live in the local user profile. [Genre configuration store](../src/Infrastructure/Persistence/GenreConfigurationStore.cs) · [Workstation settings store](../src/Presentation/Services/JsonUserSettingsStore.cs)

## Startup and reconciliation

1. **Open the workspace.** Cadenza takes a Windows session instance gate. The configured catalog admits one writable workstation profile, including when SQL Server runs on another machine. Startup can then migrate the schema, check outstanding folder operations, and load the committed source bindings before showing the main window. [Application startup](../src/Cadenza/App.xaml.cs) · [Initializer](../src/Application/Services/CadenzaInitializer.cs) · [SQL writer admission](../src/Infrastructure/Persistence/SqlCatalogWriterAdmission.cs)
2. **Load last-known locations.** Cadenza reads the persisted inventory off the WPF dispatcher and publishes a shared, versioned snapshot. Folder Tree and scoped catalog views can use it while the audio sources are being checked. The repository reads catalog and location evidence in a serializable transaction with a shared SQL application lock. Reconciliation takes that lock exclusively when it applies its observations. [Location repository](../src/Infrastructure/Persistence/AudioFileLocationRepository.cs) · [Location snapshot](../src/Application/Services/AudioLocationSnapshot.cs)
3. **Reconcile the enabled sources.** After the window opens, the app starts a supervised child process for the startup scan. The worker verifies the parent's writer claim, enumerates the enabled sources, and updates SQL. A successful scan can establish that a path is missing. An unavailable source keeps its last successful observations so Cadenza can report what it last saw. [Worker launcher](../src/Cadenza/Startup/StartupAudioScanWorkerLauncher.cs) · [Worker host](../src/Cadenza/Startup/StartupAudioScanWorkerHost.cs) · [File-location business rules](business-rules.md#br-14--physical-audio-files-belong-to-discs-not-catalog-tracks)
4. **Publish the reconciled state.** The desktop receives progress and refreshes the shared SQL snapshot at completion. Explicit filepath refresh commands become available after the startup scan ends. [Startup scan service](../src/Cadenza/Startup/OutOfProcessAudioLocationStartupScanService.cs) · [Folder Tree guide](USER_GUIDE.md#folder-tree-and-audio-filepaths)

## From search to playback

`LibraryBrowserViewModel` tracks the view, search text, tier, and selected row. `CadenzaQueryService` applies search terms to catalog data, and `LibraryViewProjector` produces disc or track rows appropriate to the view. `LibraryRowsLoader` publishes the complete current result and cancels superseded requests. [Query service](../src/Application/Services/CadenzaQueryService.cs) · [View projector](../src/Application/Services/LibraryViewProjector.cs) · [Rows loader](../src/Presentation/Services/LibraryRowsLoader.cs)

**ALL** exposes the complete catalog. Limiting tiers use active location evidence from the shared snapshot. Within an included disc, tier filtering omits a track only when it has confident filename matches exclusively in other enabled tiers. Folder Tree uses the stored physical inventory to show known files, missing or unavailable paths, and audio awaiting a disc match. [Tier confidence index](../src/Application/Services/CatalogTrackTierConfidenceIndex.cs) · [Folder Tree projector](../src/Presentation/ViewModels/FolderTreeProjector.cs)

For a catalog row with eligible audio, **Play disc** and **List files** use composer, title, and opus evidence in filenames to suggest a starting FLAC. The first eligible file is the fallback. This match is computed for the action and the stored file remains linked to its disc folder. **Play** in Folder Tree hands the exact selected FLAC to the Windows default app for `.flac` files. [Filename matcher](../src/Application/Services/CatalogAudioFileCandidateMatcher.cs) · [Windows playback adapter](../src/Infrastructure/Filesystem/DefaultMusicPlayerService.cs) · [Playback business rules](business-rules.md#br-17--external-path-and-audio-actions-are-explicit-and-physical-target-scoped)

## Where changes become durable

| Workflow | Write boundary |
| --- | --- |
| Edit music or a selection | Application validates the edit. The repository saves compound edits, such as an updated disc plus its new track, in one operation. [Editing service](../src/Application/Services/CadenzaEditingService.cs) · [Save rules](business-rules.md#br-08--compound-editor-saves-persist-as-one-operation) |
| Export or import a catalog | Native `.cadenza.json` export captures one consistent SQL state, including supported path observations and portable identities. Import reviews the affected data before it applies SQL changes. Keep separate backups of the audio and workstation settings. [Backup implementation](../src/Infrastructure/CatalogBackup/CadenzaBackupService.cs) · [Incremental import planner](../src/Application/Services/IncrementalCatalogImportPlanner.cs) · [Backup guide](USER_GUIDE.md#library-backups) |
| Rename a disc folder | A reviewed plan is revalidated against current evidence. The executor journals the operation, verifies the renamed folder, and records the resulting SQL paths. Recovery can finish recording a verified rename, and reversing it requires a new review. [Rename executor](../src/Application/Services/AudioFolderTransformationExecutionService.cs) · [Rename business rules](business-rules.md#br-16--audio-folder-name-conversion-is-journaled-verified-and-fail-fast) |

When a committed change needs to refresh the location view, `AudioLocationSnapshotPublisher` handles that step after the write. A refresh failure produces a display warning and the committed write keeps its successful outcome. [Snapshot publisher](../src/Application/Services/AudioLocationSnapshotPublisher.cs) · [Publication tests](../tests/Cadenza.Tests/AudioLocationSnapshotPublisherTests.cs)

## Further reference

- Installation, database setup, and packaging. [Installation guide](INSTALLATION.md)
- Everyday browsing, editing, and audio workflows. [User guide](USER_GUIDE.md)
- Stable rules for catalog identity, imports, and file operations. [Business rules](business-rules.md)
- Build commands, code conventions, and verification. [Project guide](PROJECT_GUIDE.md)
