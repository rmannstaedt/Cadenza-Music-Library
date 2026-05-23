# Post-1.0 Refactor Plan

This plan records the agreed structural follow-up after the post-1.0 export/import and editor-save work.

The current architecture is acceptable. These refactors are not emergency repairs. They are controlled debt reduction intended to keep the next feature work safe and understandable.

## Goals

- Preserve current user-visible behavior.
- Keep MVVM and Clean/Layered Architecture boundaries intact.
- Reduce responsibility pressure in backup/import and editor refresh code.
- Make recurring save, reload, and row-selection behavior harder to regress.
- Keep each step small enough to verify independently.

## Non-Goals

- Do not rewrite the import/export subsystem wholesale.
- Do not move EF, SQL, CSV, JSON, or migration mechanics out of Infrastructure.
- Do not move WPF mechanics into Application or Domain.
- Do not change the native backup file format as part of these refactors.
- Do not change end-user behavior unless a separate product decision asks for it.

## Priority Order

1. Introduce explicit row identity for browser refresh and selection restoration.
2. Make editor save completion intent explicit.
3. Extract backup import validation and mapping collaborators.
4. Extract incremental import planning and applying, if still justified after step 3.
5. Reduce duplicated validation rules through shared Application-owned rule helpers.

## Refactor 1 - Library Row Identity

### Current Problem

`LibraryBrowserViewModel.ReloadRowsAndSelectAsync` currently creates a synthetic `LibraryViewRow` with blank display fields to carry only `DiscId` and `TrackId` identity through reload.

This works, but it obscures intent and contributed to stale selected-row behavior after save-and-close flows.

### Proposed Shape

Start with the smallest local refactor:

- Add a private `readonly record struct LibraryRowIdentity(int DiscId, int? TrackId)` inside `LibraryBrowserViewModel`.
- Replace synthetic `LibraryViewRow` identity markers with `LibraryRowIdentity`.
- Change `rowToSelectAfterReload` and related helpers to use identity directly.
- Keep `LibraryViewRow` unchanged unless the identity type proves useful outside `LibraryBrowserViewModel`.

If later needed, promote the identity type to Application near `LibraryViewRow`.

### Verification

- `EditorSelectionChangeRuleTests`
- selection restore tests around reload and delete
- `dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false`

## Refactor 2 - Explicit Editor Save Completion

### Current Problem

`DiscEditorWorkspaceViewModel` has multiple save routes:

- save while changing selected row
- save from OK
- save from editor-window close confirmation
- save and start another track/disc

The current behavior is correct, but route-specific save methods make it easy for a future path to save without refreshing the browser.

### Proposed Shape

Smallest safe option:

- Rename current public save helpers so their intent is unmistakable:
  - `SaveCurrentForSelectionChangeAsync` -> `SaveCurrentWithoutBrowserReloadAsync`
  - `SaveCurrentAndReloadAsync` -> `SaveCurrentAndReloadBrowserSelectionAsync`

If another save route is added, consider replacing route-specific methods with:

- `EditorSaveCompletionBehavior`
- one explicit save method that performs the requested completion behavior.

### Verification

- `EditorSelectionChangeRuleTests`
- editor save/cancel tests in `Phase1DEditorViewModelTests`
- manual check: OK save updates the view; Escape > Save updates the view; selection-change save keeps editor state coherent.

## Refactor 3 - Backup Validator And Mapper

### Current Problem

`MusicLibraryBackupService` now owns:

- JSON export
- JSON replacement import
- CSV replacement dispatch
- incremental preview
- incremental apply
- backup validation
- backup DTO to domain mapping
- legacy backup genre normalization
- EF transactions

The layer is correct, but the class has too many reasons to change.

### Proposed Shape

Extract internal Infrastructure collaborators first, without changing the public `IMusicLibraryBackupService` contract:

- `MusicLibraryBackupValidator`
  - validates document structure
  - validates replacement rows
  - validates incremental import plans
  - owns duplicate `DiscIndex` / `TrackIndex` checks
- `MusicLibraryBackupMapper`
  - maps backup DTOs to `Disc` / `Track`
  - normalizes optional strings
  - normalizes supplied `LastModified`
  - assigns missing track indexes for full replacement import
  - preserves legacy `Other` to `SoundsOther` normalization for native backups

Keep orchestration, EF context creation, execution strategy, and transactions in `MusicLibraryBackupService` during this first extraction.

### Verification

- `MusicLibraryBackupServiceTests`
- replacement import from JSON and CSV
- incremental preview and import from JSON
- malformed/invalid backup tests
- `dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false`

## Refactor 4 - Incremental Import Planner And Applier

### Current Problem

Preview and apply both build the same incremental import plan inside `MusicLibraryBackupService`. The logic is correct, but it mixes comparison, validation, SQL entity references, and result counting.

### Proposed Shape

Only do this after Refactor 3, and only if the class still feels heavy.

- `IncrementalMusicLibraryImportPlanner`
  - compares backup rows with existing SQL state
  - produces an internal `IncrementalImportPlan`
  - computes add/update/skip counts
- `IncrementalMusicLibraryImportApplier`
  - applies a validated plan to a `MusicLibraryDbContext`
  - handles added discs, updated discs, added tracks, updated tracks

Keep `MusicLibraryBackupService` responsible for:

- opening the EF context
- execution strategy
- transactions
- preserving supplied timestamps
- high-water mark updates

### Verification

- same as Refactor 3
- explicitly test that preview does not mutate SQL
- explicitly test that apply preserves `LastModified`

## Refactor 5 - Shared Validation Rules

### Current Problem

Editor save validation and import validation intentionally live in different layers, but they share some field rules:

- field lengths
- required genre
- composer/performed-by requirement, except for `Sounds & Other`

Keeping the rules duplicated risks future drift.

### Proposed Shape

Add a small Application-owned rules helper, for example `MusicLibraryFieldRules`, containing pure rule constants and predicates:

- maximum field lengths
- `CanOmitComposerOrPerformer(TrackGenre genre)`
- possibly field display names if that stays useful

Use it from:

- `MusicLibraryValidation`
- Infrastructure backup/import validators

Do not move import-specific checks into Application:

- duplicate backup `DiscIndex`
- duplicate backup `TrackIndex`
- required incremental `TrackIndex`
- missing `LastModified` skip behavior
- legacy backup compatibility rules

### Verification

- editor save validation tests
- CSV and JSON replacement validation tests
- incremental import validation tests

## Rollback Strategy

Each refactor should be a small, behavior-preserving commit.

If a refactor destabilizes behavior:

- revert only that refactor slice
- keep the current working feature changes
- rerun the focused tests before continuing

## Recommended Next Step

Start with Refactor 1 and Refactor 2. They are small and directly protect the save/view-refresh behavior that recently regressed.

Then run a code review before extracting backup validator/mapper code.
