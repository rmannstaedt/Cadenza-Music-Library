# Folder Tree Boundary Navigation

- Status: Superseded 2026-07-25
- Created: 2026-07-25
- Last updated: 2026-07-25
- Owner/context: Music Library 2.3.3 production use; plain `End` clears the apparent selection without revealing the final row in large Folder Tree panes, while `Ctrl+End` works
- Related standards: `AGENTS.md`, `.agents/standards/ui-mechanics.md`, `.agents/standards/coding-standards.md`
- Related behavior docs: `docs/ui-behaviour.md`
- Skills: `implementation-plan`; follow with `code-review`, `ui-review`, and `documentation-refresh`

## Goal

Make plain `Home` and `End` reliably select and reveal the first and final physical rows in every Folder Tree surface, including large grouped and pixel-virtualized panes, while preserving the documented group context and global keyboard routing.

## Non-goals

- Do not change catalog-grid navigation.
- Do not change `Ctrl+Home` or `Ctrl+End` native WPF behavior.
- Do not alter Folder Tree grouping, sorting, filtering, selection commands, data projection, persistence, or filesystem behavior.
- Do not redesign the grid or disable virtualization.
- Do not change Up/Down or Page Up/Page Down unless verification exposes the same boundary defect in their existing clamped path.

## Assumptions and Findings

- The defect is in WPF mechanics, not the Folder Tree ViewModel or data.
- Plain boundary keys are intercepted before `DataGrid` class handling so they work from the window, navigation tree, tab strip, command chrome, docked pane, and detached pane.
- Current custom boundary navigation selects the target and calls the ordinary grouped `ScrollIntoView` retry path. That path works for small fixtures but is not a reliable boundary scroll for thousands of grouped, pixel-virtualized rows.
- `Ctrl+End` bypasses the custom no-modifier route and proves that WPF can reach the boundary when the scroll extent itself is driven to the endpoint.
- The existing trailing viewport reserve must remain because it allows the final group headings to stay visible.

## Desired End State

- Plain `End` selects the last filtered physical row and visibly moves the pane to the end.
- Plain `Home` selects the first filtered physical row and visibly moves the pane to the beginning.
- The selection remains visible and current after deferred WPF realization.
- Boundary keys work regardless of whether focus begins in the grid, pane chrome, tab strip, navigation tree, or main window.
- Text-entry controls retain their native key behavior.
- `Ctrl+End` remains native and unchanged.

## Behavior-Preserving Boundary

All data, grouping, filtering, row ordering, commands, focus exclusions, typed jump, and non-boundary navigation semantics remain unchanged. The fix belongs only to executable-owned WPF grid positioning.

## Affected Areas

- `FolderTreeRowsGridViewManager.cs`
- `MusicLibrary.Tests/Phase2WpfUiAutomationTests.cs`
- focused source/mechanics tests if useful
- `.agents/standards/ui-mechanics.md`
- `docs/ui-behaviour.md`
- `.agents/context/progress.md`
- `.agents/context/HANDOFF.md`

No schema, migration, version, or installer change is included.

## Risks and Mitigations

- Virtualized target is not realized on the first layout pass: use bounded dispatcher retries tied to the existing positioning generation.
- Endpoint scrolling loses group context: retain the final-row viewport reserve and verify headings/row visibility in the deep fixture.
- Delayed callback overwrites newer navigation: cancel through the existing generation counter.
- Selection is changed but the current cell/focus is stale: reassert selected item, collection current item, current cell, and grid focus after endpoint realization.
- Regression outside the grid: retain the pane/window routing and text-entry exclusions.

## Stages

### Stage 1 — Characterize the large-pane defect

- Status: Test added; UI run pending
- Type: Test
- Goal: Extend UI automation from the current tiny fixtures to the existing 580-files-per-disc deep Folder Tree fixture.
- Files: `MusicLibrary.Tests/Phase2WpfUiAutomationTests.cs`
- Steps:
  1. Open the large Folder Tree fixture.
  2. Focus a visible early row.
  3. Press plain `End`.
  4. Assert the final physical row is selected and within the grid viewport.
  5. Press plain `Home` and assert the first row is selected and visible.
- Unchanged: Existing small-fixture and startup/global-routing cases.
- Verification: focused Phase 2 UI automation when the owner confirms the desktop is free.
- Risk: UI Automation can be timing-sensitive; wait on observable selection/visibility, not sleeps.
- Rollback: Test-only hunk.
- Stop criteria: The test represents the production-scale failure and passes only after the WPF fix.
- Documentation impact: None yet.
- Automatic continuation: Yes.

### Stage 2 — Add explicit endpoint positioning

- Status: Complete
- Type: Implementation
- Goal: Drive the ScrollViewer to the requested vertical endpoint before final selection/current-cell reassertion.
- Files: `FolderTreeRowsGridViewManager.cs`
- Steps:
  1. Route Home/End through a boundary-specific positioning method.
  2. Select the first/last filtered row by the existing `Items` order.
  3. Move the ScrollViewer to top/bottom, update layout, and realize the target.
  4. Reassert focus, selection, collection current item, and current cell.
  5. Retry at `ContextIdle` only while the current positioning generation remains active.
- Unchanged: Ordinary grouped positioning for arrows, pages, typed jump, and List files.
- Tests: Stage 1 plus existing mechanics and Phase 2 cases.
- Verification: focused non-UI mechanics; focused deep UI case after desktop approval.
- Risk: Endpoint callback races with subsequent navigation; generation guard is mandatory.
- Rollback: Revert boundary-specific method while retaining the regression test.
- Stop criteria: Deep and small Folder Tree navigation cases pass; no stale callback can win.
- Documentation impact: Update the WPF mechanics trap description.
- Automatic continuation: Yes.

### Stage 3 — Review, documentation, and full verification

- Status: In progress; focused UI run and owner acceptance pending
- Type: Review / Documentation / Verification
- Goal: Confirm WPF ownership, accessibility behavior, and regression safety.
- Steps:
  1. Run focused mechanics and presentation tests.
  2. Run the deep Phase 2 case once the desktop is free.
  3. Run `code-review` and `ui-review`.
  4. Refresh durable UI mechanics and handoff/progress documentation.
  5. Run the required solution build and complete non-UI suite.
- Verification:
  - `dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false`
  - `dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false`
  - focused Phase 2 test after explicit desktop-free confirmation
- Risk: Existing uncommitted 2.3.3 work must remain intact; review only feature-specific hunks.
- Rollback: Revert boundary feature hunks and documentation only.
- Stop criteria: Automated gates pass, reviews have no unresolved findings, and the owner test instructions are ready.
- Documentation impact: Required.
- Automatic continuation: Yes.

## Verification Strategy

The key evidence is a real WPF automation case using the deep grouped fixture, because source inspection and small collections do not exercise the failing virtualization boundary. Non-UI verification protects routing declarations, ViewModel behavior, architecture boundaries, and unrelated functionality.

## Decision Points / Open Questions

None. Existing UI requirements already define plain Home/End as first/last-row navigation, and the user confirmed the current production behavior is wrong.

## Final User Test Instructions

Prerequisites:

- Run the corrected build with a large Folder Tree view such as `Music > folder tree > NEW > INCOMING`.

Actions:

1. Select any visible physical file away from the end.
2. Press plain `End`.
3. Confirm the view moves to the final row, that row remains visibly selected, and its grouping context is visible.
4. Press plain `Home`.
5. Confirm the view moves to the first row and it remains visibly selected.
6. Repeat with focus first placed on the Folder Tree tab header, navigation tree, and a Folder Tree command button.
7. Confirm Home/End inside the Search box still performs native text-caret navigation rather than moving grid selection.
8. Confirm `Ctrl+End` still works.

Expected safety result: no filtering, ordering, data, files, or catalog state changes.

Cleanup/reset: None.

**Post-completion user test: mandatory.**

## Completion Log

- 2026-07-25: Plan created from the owner-reproduced 2.3.3 large Folder Tree `End` failure.
- 2026-07-25: Added a deep grouped/pixel-virtualized Home/End UI automation case using approximately 10,000 physical rows.
- 2026-07-25: Home/End now use generation-guarded endpoint positioning that drives the ScrollViewer to top/bottom before reasserting selection, collection current item, current cell, and grid focus.
- 2026-07-25: Focused mechanics/architecture verification passes 55/55; required build is clean; complete non-UI verification passes 487/487.
- 2026-07-25: Code and UI review found no unresolved issue. Focused Phase 2 UI verification awaits explicit desktop-free confirmation.
- 2026-07-25: Superseded after owner testing proved that endpoint scrolling exposes Folder Tree's command-specific trailing reserve and places the final row near the top with a large blank area. The local patch also duplicated fundamental navigation that belongs in the shared grid-manager base. Replacement plan: `2026-07-25-shared-grid-navigation-refactor.md`.
