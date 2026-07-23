# All-Music Folder Tree And Startup Scan

**Status:** Completed  
**Created:** 2026-07-23  
**Last updated:** 2026-07-23  
**Owner/context:** Ruben / MusicLibrary follow-up after stale-location reconciliation

## Related Guidance

- `AGENTS.md`
- `.agents/context/architecture.md`
- `.agents/context/decisions.md`
- `.agents/standards/architecture-principles.md`
- `.agents/standards/coding-standards.md`
- `.agents/standards/ui-mechanics.md`
- `docs/PROJECT_GUIDE.md`
- `docs/business-rules.md`
- `docs/ui-behaviour.md`
- `docs/quality-requirements.md`
- Skills: `implementation-plan`, then `code-review`, `ui-review`, and `documentation-refresh`

## Goal

1. Correct ordinary catalog keyboard navigation when the remembered selection is not present in filtered results.
2. Add `Music\folder tree` as one comprehensive four-pane view over the complete collection.
3. Start one complete audio-root scan after the main window opens on every interactive startup.
4. Keep startup responsive and show truthful Folder Tree status while the startup scan is running.
5. Preserve manual `Refresh selected` and `Refresh tab` for explicit mid-session rescans.

## Non-Goals

- Do not implement the deferred PRIME/NEW/2nd SORT/ALL selector.
- Do not rename `CD-RIP` to `INCOMING`.
- Do not add continuous filesystem watching, polling, scheduling, or repeated background scans.
- Do not remove or weaken manual refresh.
- Do not scan before the main window is shown.
- Do not make folder scanning part of catalog/database initialization success.
- Do not introduce a schema change, migration, or backup-format change.
- Do not change folder-transformation, managed-notes, external-player, or file-manager safety rules.
- Do not access live roots from automated tests; filesystem tests use fakes or disposable roots.

## Confirmed Current Behavior

- A retained path becomes newly `Missing` after a successful explicit root refresh no longer observes it. Catalog deletion can mark retained observations `Stale`.
- Therefore, before this plan, newly missing filesystem entries normally require manual refresh before they appear in `Unknown`.
- The requested startup scan will reconcile those entries automatically once its one startup run reaches the relevant root.
- `Refresh tab` remains necessary when files are reorganized after the startup scan or when the user wants an immediate targeted rescan.

## Diagnosed WPF Failure

`Phase2WpfUiAutomationTests.Search_active_keyboard_navigation_starts_at_displayed_results_when_active_selection_is_not_visible`
exposes an application bug:

- the selected `Concerto for Orchestra` row is removed by the `beethoven` filter;
- the grid has no displayed selected row, while the ViewModel can still remember the hidden selection;
- `GetDisplayedSelectedRowIndex()` falls back to index `0`;
- Down then adds `1`, selecting the second displayed result (`Beethoven Piano Sonatas`);
- the intended keyboard contract is that Down begins at the first displayed result (`Beethoven Symphonies`).

The fix belongs in `LibraryRowsGridViewManager` navigation-origin policy, not in the automation expectation.

## Desired End State

- The general `Music` navigation category contains `folder tree` immediately after `index`.
- The general Folder Tree has `MUSIC`, `LESS GOOD`, `CD-RIP`, and `Unknown` panes.
- Each physical pane aggregates its corresponding role across all 18 genre directories while preserving the concrete root key and genre-relative folder evidence on every row.
- General `Unknown` contains catalog gaps and stale/missing evidence across the complete catalog.
- Per-genre Folder Trees retain their existing independent panes, state, filtering, commands, and persisted keys.
- After initialization has completed and the main window has been shown, one background operation scans all configured genre roots.
- Opening any Folder Tree while that operation is incomplete shows a clear startup-scan status and last-known SQL rows.
- Each completed root publishes updated snapshot state; prepared workspaces reproject safely on the UI thread.
- Completion/failure/cancellation remains truthful and never prevents application use.
- Manual refresh remains available after startup scanning and continues to support cancellation.

## Behavior-Preserving Boundary

- SQL remains authoritative for retained observations; filesystem existence is learned only by explicit manual scan or the new once-per-startup scan.
- Root reconciliation rules, stale/missing semantics, exclusions, and absent-category handling remain unchanged.
- The startup scan uses the same `IAudioLocationScanService` and repository reconciliation as manual refresh.
- Catalog browsing and startup readiness do not wait for scan completion.
- Folder Tree row grouping, sorting, virtualization, selection, detach/reattach, transformation preview, notes, reveal, playback, and stale cleanup remain intact.
- Existing per-genre selected-tab and column-width settings remain stable.

## Intentional Behavior Changes

- Down-arrow from a hidden filtered selection selects the first displayed row.
- `Music\folder tree` becomes a persisted public view name.
- Physical roots are scanned once automatically after the main window opens.
- Folder Tree status can display startup scan progress or completion-with-failures.
- Fresh stale/missing evidence may appear without a manual refresh once startup scanning reaches that root.

## Architectural Ownership

- Application owns typed startup-scan lifecycle/state and the once-only orchestration over configured roots.
- Existing Application scan/reconciliation owns each root operation.
- Presentation owns aggregate all-Music projection and user-facing scan status.
- The WPF composition root starts the operation only after `MainWindow.Show()` and passes application-shutdown cancellation.
- WPF code-behind remains limited to existing grid/window mechanics.
- Infrastructure remains responsible only for Windows enumeration and SQL persistence.

## Risks And Mitigations

- **Startup regression:** start only after `MainWindow.Show()` and never await the scan from startup or the main ViewModel.
- **Concurrent manual/background scans:** expose startup running state, disable redundant Folder Tree refresh commands while it runs, and keep root scans serialized through one coordinator/service boundary.
- **Cross-thread collection mutation:** marshal background scan events to the workspace's captured UI synchronization context before changing pane rows/status.
- **Projection collisions across genres:** aggregate by concrete root key and show genre-relative grouping paths from the physical base root.
- **Incorrect mutations from an aggregate pane:** build refresh and transformation targets from each selected row's concrete root key, never the aggregate pane key.
- **Event/projection churn:** publish bounded per-root progress; only prepared workspaces rebuild.
- **Unavailable roots:** continue scanning independent roots, retain root-specific issue evidence, and complete with a truthful failure/issue count.
- **Shutdown:** use host application-stopping cancellation and contain expected cancellation.
- **Persisted-name drift:** add only the explicitly approved general `Music\folder tree` key; do not rename existing category/view keys.
- **Live filesystem safety:** automated tests use fakes/disposable roots; no test touches configured `F:` roots.

## Stage 1 — Keyboard Navigation Correction

**Type:** Bug fix + regression test  
**Status:** Completed

### Steps

1. Change adjacent navigation origin so Down starts before index 0 and Up starts after the last row when no selected identity is displayed.
2. Preserve current behavior when a selected row is displayed and for multi-selection range origins.
3. Add focused manager/ViewModel coverage where a remembered selection is filtered out.
4. Run the focused non-UI mechanics tests and the failing FlaUI case when the desktop is free.

**Rollback:** restore the former origin fallback.  
**Stop criteria:** correction changes visible-selection navigation or grouped-grid movement.  
**Automatic continuation:** Yes.

## Stage 2 — Comprehensive Music Folder Tree

**Type:** Presentation implementation + tests  
**Status:** Completed

### Steps

1. Add `folder tree` immediately after `Music\index` in `LibraryViewCatalog`.
2. Extend Folder Tree workspace scope/pane definitions to support:
   - one concrete genre root per physical pane; or
   - all 18 concrete roots of one storage role in an aggregate pane.
3. Add one all-Music workspace to `FolderTreeWorkspaceFactory`.
4. Route the general Music view to that workspace rather than the former Neoclassical fallback.
5. Aggregate catalog rows without genre filtering and aggregate root panes by storage role.
6. Preserve concrete root identity for refresh, cleanup, reveal, playback, notes, and transformation selections.
7. Display genre-relative grouping paths so identical subpaths from different genres cannot be confused.
8. Persist all-Music selected-pane and column-width state under a new explicit `AllMusic` workspace key.
9. Add catalog/navigation, factory, projection, command-target, and persisted-state tests.

**Rollback:** remove the general view/workspace while retaining per-genre workspaces.  
**Stop criteria:** aggregate commands cannot retain concrete root identity or view-key compatibility would require renaming existing keys.  
**Automatic continuation:** Yes.

## Stage 3 — Once-Per-Startup Background Scan

**Type:** Application orchestration + WPF composition + tests  
**Status:** Completed

### Steps

1. Add typed Application startup-scan status:
   - not started;
   - running with completed/total roots and current root;
   - completed;
   - completed with issues/failures;
   - cancelled.
2. Add a singleton once-only startup scan service that:
   - loads the configured snapshot in the background;
   - scans all configured roots once through the existing scan/reconcile service;
   - continues independent roots after a contained root failure;
   - publishes progress/state events;
   - contains cancellation and unexpected top-level failure.
3. Serialize scan batches/root mutations so startup and manual refresh cannot reconcile concurrently.
4. Start the service after `MainWindow.Show()` using host shutdown cancellation; never await it from startup.
5. Add a UI-test-mode no-op/completed implementation.
6. Expose typed startup state through Presentation.
7. Make prepared workspaces marshal scan events to the UI context, reproject completed roots, and display a truthful in-progress warning over last-known rows.
8. Disable redundant Folder Tree manual refresh while startup scanning is active; restore it on completion/cancellation/failure.
9. Retain manual refresh behavior after startup completion.
10. Add once-only, progress, continuation-after-root-failure, cancellation, non-blocking-start, event-thread, command-state, and status tests.

**Rollback:** remove composition-root start and startup service; manual refresh remains.  
**Stop criteria:** the main window must await scanning, a live-root test would be required, or scan/reconcile cannot be serialized safely.  
**Automatic continuation:** Yes.

## Stage 4 — Cross-Layer Verification, Review, And Documentation

**Type:** Verification + review + documentation  
**Status:** Completed

### Steps

1. Run focused navigation, catalog, Folder Tree, startup-scan, architecture, and XAML tests.
2. Run `code-review` for concurrency, cancellation, error containment, event lifetime, and target identity.
3. Run `ui-review` for progress truthfulness, disabled commands, aggregate labeling, accessibility, and layout.
4. Correct accepted findings and rerun affected tests.
5. Use `documentation-refresh` to update:
   - `docs/business-rules.md`;
   - `docs/ui-behaviour.md`;
   - `docs/quality-requirements.md`;
   - `docs/USER_GUIDE.md`;
   - `.agents/context/architecture.md`;
   - `.agents/context/decisions.md`;
   - `.agents/context/progress.md`;
   - `.agents/context/HANDOFF.md`.
6. Run `git diff --check`.
7. Run the required solution build and complete non-UI suite.
8. With owner confirmation that the desktop is free, rerun the formerly failing FlaUI case, focused Folder Tree startup/all-Music cases, and the complete Phase 2 suite.
9. Inspect and stop only test-created leftover processes.
10. Move this plan to `completed/`.

**Rollback:** review/doc changes are separately identifiable; implementation stages remain test-backed.  
**Stop criteria:** unresolved High/Critical review finding, failed build/non-UI suite, startup delay, unsafe concurrency, or cross-thread WPF mutation.  
**Automatic continuation:** Yes unless a new destructive or durable-key decision appears.

## Verification Strategy

- Unit tests for hidden-selection keyboard origin.
- View catalog/navigation tests for `Music\folder tree` ordering and stable naming.
- Folder Tree projection tests covering all genres, each storage role, catalog-wide Unknown, concrete target root identity, and persisted all-Music UI state.
- Application startup-scan tests with fake roots/scans for once-only behavior, progress, root failure continuation, cancellation, and nonblocking start.
- Presentation tests for startup warning/status and refresh command availability.
- XAML/accessibility contracts for unchanged controls and truthful status.
- Required build:

```powershell
dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false
```

- Complete non-UI:

```powershell
dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false
```

- UI automation only after the owner confirms the desktop is free.

## Decision Points

No blocking decision is currently open.

Accepted implementation interpretation:

- the comprehensive general Music view uses four aggregate panes (`MUSIC`, `LESS GOOD`, `CD-RIP`, `Unknown`), not 54 tabs;
- each physical aggregate pane contains all 18 genre directories for that storage role;
- startup scanning covers all configured genre roots once per application process;
- manual refresh is temporarily unavailable while the startup scan is running to avoid duplicate concurrent reconciliation, then remains fully available;
- completion with some unavailable roots is truthful partial completion and does not block the application.

Any request to scan repeatedly, watch the filesystem, rename persisted existing view keys, or access live roots during tests is a new decision.

## Final User Test Instructions

### Prerequisites

- Use the normal configured audio roots.
- Have at least one safe filesystem change that should be discovered at startup, or note an existing stale/missing observation.
- Close other Music Library instances.

### Test

1. Start Music Library and confirm the main window becomes usable without waiting for the filesystem scan.
2. Immediately open `Music\folder tree`.
3. Confirm four panes appear in order: `MUSIC`, `LESS GOOD`, `CD-RIP`, `Unknown`.
4. While startup scanning is incomplete, confirm the pane status says startup scanning is in progress and that displayed rows are last-known SQL data.
5. Confirm manual refresh is temporarily disabled during the startup scan.
6. After completion, confirm the warning disappears and manual refresh is enabled.
7. Inspect each physical pane and confirm it contains rows from several genres with unambiguous genre-relative folder grouping.
8. Inspect general `Unknown` and confirm it combines catalog gaps plus stale/missing evidence across genres.
9. Open a genre-specific Folder Tree and confirm it still contains only that genre.
10. Reorganize one safe physical folder/file while Music Library remains open; use `Refresh tab` and confirm the targeted pane updates.
11. Restart after another safe change and confirm the startup scan discovers it without manual refresh.
12. In an ordinary catalog search, select a row that disappears under a new filter, focus the results, press Down once, and confirm the first displayed result is selected.

### Expected Safety Result

- Startup is not delayed by filesystem enumeration.
- The scan runs once, not continuously.
- Manual refresh remains available after startup scanning.
- Existing Folder Tree commands act on concrete physical roots even in the aggregate view.
- No automated test or implementation-side startup action renames, moves, creates, or deletes physical audio content.

### Cleanup / Reset

- Undo only the deliberate test filesystem changes if desired.
- Use manual `Refresh tab` to reconcile any cleanup performed while Music Library remains open.

Post-completion user test: mandatory.

## Completion Log

- 2026-07-23: Plan created after diagnosing the failing WPF test as an application navigation-origin bug. Owner requested implementation of all five items in the same task.
- 2026-07-23: Stage 1 completed. Adjacent keyboard navigation now uses the appropriate virtual edge when the remembered selection is absent from the displayed rows: Down reaches the first row and Up reaches the last row. Visible-selection and range-selection fallbacks are unchanged. Added focused regression coverage; all 39 `WpfViewPaneMechanicsTests` pass. No blocking user action.
- 2026-07-23: Stage 2 completed. Added `Music\folder tree` after `index`, a persisted `AllMusic` workspace, four aggregate panes, catalog-wide Unknown projection, genre-prefixed physical grouping, aggregate refresh targeting, and concrete row-root transformation targeting. Existing genre projections remain intact. Focused Folder Tree and main-window projection tests pass. No blocking user action.
- 2026-07-23: Stage 3 completed. Added a once-only Application startup scanner, typed progress/failure/cancellation state, serialized scan batches, post-`Show()` start with shutdown cancellation, a completed UI-test substitute, UI-context event delivery, Folder Tree progress warnings, and temporary manual-refresh disabling. Root failures are contained and independent roots continue. Focused startup, Folder Tree, and main-window tests pass (60 tests). No blocking user action.
- 2026-07-23: Stage 4 completed. Code/UI review found and corrected one missed-update race during concurrent workspace preparation; versioned location changes now force a final projection when needed. Formal docs and durable context now describe the aggregate workspace, startup scanning, progress, and retained manual refresh. Final solution build succeeds with 0 warnings/errors, complete non-UI passes 434/434, and `git diff --check` reports no whitespace errors. The full FlaUI attempt was stopped after an orphaned runner exceeded the normal duration. Its isolated keyboard rerun could not inspect any virtualized grid descendants on the current desktop even though a diagnostic screenshot showed all three catalog rows rendered and status reported `3 rows loaded`; the original UI test was restored unchanged. Live owner acceptance and a clean-desktop FlaUI rerun remain mandatory verification, not implementation blockers.
