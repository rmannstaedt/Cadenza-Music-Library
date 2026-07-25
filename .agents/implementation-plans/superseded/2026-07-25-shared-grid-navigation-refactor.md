# Shared Grid Navigation Refactor

- Status: Superseded
- Created: 2026-07-25
- Last updated: 2026-07-25
- Owner/context: Music Library 2.3.3 production use; Folder Tree boundary navigation exposed duplicated ordinary/catalog grid mechanics and command-specific scroll extent leaking into normal browsing
- Related standards: `AGENTS.md`, `.agents/standards/architecture-principles.md`, `.agents/standards/coding-standards.md`, `.agents/standards/ui-mechanics.md`
- Related behavior docs: `docs/ui-behaviour.md`
- Related decisions: `.agents/context/decisions.md` section `Presentation Construction And Shared Grid Mechanics Stay Narrow`
- Skills: `architecture-review`, `refactor-planning`, `code-review`, `ui-review`, `documentation-refresh`
- Supersedes: `.agents/implementation-plans/superseded/2026-07-25-folder-tree-boundary-navigation.md`
- Superseded by: `.agents/implementation-plans/active/2026-07-25-timing-correctness-hardening.md`

## Refactor Verdict

Refactoring is justified. `LibraryRowsGridViewManager` and `FolderTreeRowsGridViewManager` are valid separate derived managers, but their shared base stops below fundamental vertical-navigation semantics. Duplicated key interpretation, target calculation, positioning generations, boundary placement, and main-window key lists have already produced visible behavioral drift and hidden routing errors.

## Goal

Make standard row browsing use one shared WPF grid-navigation contract while retaining only genuine catalog and Folder Tree differences. Home/End must behave consistently: the first row remains at the start with its available group context, and the last row is shown at the bottom without an artificial blank viewport. Identify and correct other confirmed manifestations of the same duplicated-mechanics problem.

## Non-goals

- Do not merge the two grid managers into one broad class.
- Do not move WPF mechanics into Presentation, Application, or Domain.
- Do not change catalog grouping, Folder Tree grouping, sorting, filtering, data projection, persistence, or filesystem behavior.
- Do not weaken `List files`: it must still position the requested Disc ID/folder context at the top, including for a final group.
- Do not force ordinary catalog range selection, horizontal scrolling, Folder Tree typed jump, or asynchronous `List files` verification through one generic policy.
- Do not perform general code cleanup outside the inspected grid-navigation and visual-positioning boundary.

## Assumptions

- The existing generic base is the correct ownership location for stable mechanics shared by both WPF `DataGrid` managers.
- Derived hooks are preferable to view-type conditionals, downcasts, or boolean mode flags in the base.
- The last-row trailing reserve is a `List files` positioning aid, not part of normal browsing semantics.
- Current durable UI requirements are authoritative where they explicitly define navigation from a missing selection and standard Home/End placement.

## Current Problem And Audit Findings

### Confirmed

1. Both managers independently interpret Up/Down/Page Up/Page Down/Home/End and independently clamp targets.
2. Both managers independently own positioning-generation counters despite the completed architecture-remediation plan naming that as shared mechanics.
3. Folder Tree permanently marks its final physical row with nearly one viewport of bottom margin so `List files` can align the final group at the top. Driving the ScrollViewer to its endpoint therefore places the final row near the top and leaves a large blank area.
4. The superseded Folder Tree-only endpoint patch tests only that the row is somewhere visible; it does not assert bottom placement and therefore misses the owner-observed regression.
5. UI-14.3 says a missing selection behaves as the topmost displayed data row. The catalog manager's `GetMissingSelectionNavigationOrigin` and Folder Tree's independent target switch instead make plain Up jump to the final item. The existing mechanics test encodes this contradictory behavior.
6. `MainWindow` duplicates the supported-key lists before calling each manager. In Folder Tree, unhandled keys from the navigation tree can fall through to the hidden catalog-grid manager; modified Home/End and Left/Right are especially exposed.
7. Folder Tree duplicates visual-tree ScrollViewer discovery already available through the shared WPF mechanics boundary.

### Intentionally Separate

- Catalog Shift-range selection and horizontal browsing.
- Catalog flat versus grouped context positioning.
- Folder Tree nested Disc/folder grouping and bounded stable-alignment verification.
- Folder Tree numeric typed jump, because it is pane-owned and must also work in detached windows.
- `List files` command positioning, because it intentionally aligns a whole group at the viewport top rather than performing ordinary browsing.

### Review-Only Candidates

- Main-window and Folder Tree typed-jump buffering/key parsing are similar, but have different ownership and accepted input. Consolidate only if implementation proves a small stable collaborator removes duplication without coupling detached panes to the main window.
- Repeated generic visual-ancestor/descendant helpers outside grid navigation are low-risk duplication. Do not broaden this refactor unless a changed path needs them.

## Desired End State

- One shared vertical-navigation request calculation defines Up/Down/Page Up/Page Down/Home/End and Ctrl+Home/Ctrl+End targets, modifier acceptance, page clamping, and missing-selection origin.
- Both managers use the same topmost-visible-row fallback when the selected item is absent from the displayed result set.
- The shared WPF base owns positioning generations and standard boundary realization/edge placement.
- Plain End and Ctrl+End put the final physical/catalog row at the bottom of the viewport. Folder Tree's trailing `List files` allowance cannot alter that result.
- Plain Home and Ctrl+Home reveal the beginning while retaining available first-group context.
- Main-window routing asks only the active manager whether it handles a key; it does not maintain a second key map or route Folder Tree keys into the hidden catalog grid.
- Folder Tree `List files`, typed jump, direct/docked/detached surfaces, selection restoration, search, and conversion workflows remain unchanged.

## Behavior-Preserving Boundary

Preserve all catalog data and physical inventory; all view membership, grouping, sorting, filtering, row identity, multi-selection commands, editor interaction, persisted view state, and filesystem behavior. Preserve the documented `List files` group-at-top result and catalog Shift selection. Preserve text-entry native keys and Folder Tree's intentional exclusion of Left/Right from its global navigation route.

## Intentional Behavior Corrections

- Folder Tree End changes from absent/stationary selection or top-heavy blank layout to the last row visibly placed at the bottom.
- Missing-selection navigation follows UI-14.3 instead of jumping to the nearest collection edge.
- Folder Tree navigation-tree keys no longer affect the hidden catalog grid.
- Ctrl+Home/Ctrl+End use the active grid consistently from browsing focus and reset horizontal offset to the left as documented.

## Affected Areas

- `DataGridRowsViewManagerBase.cs`
- `LibraryRowsGridViewManager.cs`
- `FolderTreeRowsGridViewManager.cs`
- `MainWindow.xaml.cs`
- `FolderTreePane.xaml.cs`
- `FolderTreePane.xaml`
- `FolderTreeBottomScrollReserveConverter.cs`
- `Presentation/ViewModels/FolderTreePaneViewModel.cs`
- `Presentation/ViewModels/FolderTreeRowViewModel.cs`
- `MusicLibrary.Tests/WpfViewPaneMechanicsTests.cs`
- `MusicLibrary.Tests/ArchitectureBoundaryTests.cs`
- `MusicLibrary.Tests/FolderTreeWpfMechanicsTests.cs`
- `MusicLibrary.Tests/Phase2WpfUiAutomationTests.cs`
- relevant UI/architecture docs and context

No schema, migration, application version, or installer change is included.

## Risks And Mitigations

- **Highest risk:** changing shared keyboard mechanics can regress catalog multi-selection or group-context scrolling. Characterize target calculation separately and keep derived selection policies explicit.
- Virtualized boundary rows may not be realized on the first pass. Use bounded dispatcher retries tied to the shared positioning generation.
- Removing or bypassing trailing reserve can break final-group `List files`. Retain a command-specific path and verify both behaviors in the same deep fixture.
- Visual position assertions can be DPI-sensitive. Assert semantic viewport edges with a small control-chrome tolerance rather than exact pixels.
- Stale callbacks can overwrite newer navigation. Every delayed positioning pass must reject an obsolete shared generation.
- Active user worktree changes must remain intact. Replace only the superseded boundary hunks and directly related documentation.

## Stages

### Stage 1 — Characterize shared semantics and finish the divergence audit

- Status: Completed
- Type: Test / architecture and code review
- Goal: Lock down the common navigation contract and classify adjacent duplication as confirmed, intentional, or out of scope.
- Affected: both managers, main-window/pane routing, current mechanics/UI automation tests, UI-14/UI-33, architecture decision and completed remediation plan.
- Steps:
  1. Add pure target-calculation tests for every supported vertical key, empty rows, boundaries, page clamping, modifiers, and missing selection.
  2. Replace the contradictory nearest-edge test with the topmost-visible-row contract.
  3. Strengthen the deep Folder Tree test so End must place the final row at the viewport bottom.
  4. Retain a separate deep `List files` assertion that the final group remains at the top.
  5. Record all duplicated routing/positioning paths and explicitly exclude unrelated helpers.
- Must remain unchanged: current production code until characterization is defined.
- Verification: focused non-UI mechanics tests; Phase 2 cases deferred until explicit desktop-free confirmation.
- Risk: codifying accidental current behavior. Resolve conflicts against durable UI requirements and owner screenshots.
- Rollback: test/plan-only changes.
- Stop criteria: shared versus derived behavior is explicit and no unresolved design decision remains.
- Documentation impact: plan only.
- Follow-on: Stage 2.
- Automatic continuation: Yes.

### Stage 2 — Move standard navigation into the shared base

- Status: Completed
- Type: Behavior-preserving refactor plus specified corrections
- Goal: Establish one shared vertical-navigation request and positioning-generation contract.
- Affected: base and both derived managers; focused tests.
- Steps:
  1. Move positioning-generation ownership and current-generation validation into the base.
  2. Add one shared vertical request resolver for ordinary and Ctrl boundary keys.
  3. Add shared topmost-visible-row discovery for missing selection and shared page-size calculation.
  4. Keep derived origin hooks only where catalog extended selection needs them.
  5. Route shared boundary requests through one realization/viewport-edge path; keep ordinary non-boundary group-context positioning as derived policy.
  6. Avoid row-type inspection and mode flags in the base.
- Must remain unchanged: range selection, grouping, typed jump, horizontal behavior, command surfaces.
- Tests: Stage 1 target tests plus existing mechanics/architecture tests.
- Verification: focused tests and clean build.
- Risk: base becomes a broad policy class. Stop if view-type conditionals or derived-model knowledge appear; prefer a narrow composed request calculator instead.
- Rollback: base/manager commit boundary.
- Stop criteria: both managers consume the shared contract and no duplicate standard vertical target switch/generation counter remains.
- Documentation impact: architecture ownership after implementation.
- Follow-on: Stage 3.
- Automatic continuation: Yes.

### Stage 3 — Isolate command-specific group positioning and correct routing

- Status: Completed
- Type: WPF implementation
- Goal: Prevent `List files` scroll allowance and duplicated outer routing from affecting ordinary browsing.
- Affected: Folder Tree manager/pane/XAML/view model/converter as justified; `MainWindow.xaml.cs`.
- Steps:
  1. Make standard End bottom-align the realized final row independently of any `List files` trailing extent.
  2. Keep final-group top alignment available only to the explicit `List files` selection operation.
  3. Remove main-window supported-key duplication; route to only the active manager and trust its handled result.
  4. Ensure Ctrl+Home/Ctrl+End work from window/navigation-tree/grid focus and preserve/reset horizontal offset per UI-14.
  5. Consolidate ScrollViewer discovery at the existing WPF mechanics boundary where directly touched.
- Must remain unchanged: docked/detached pane behavior, typed jump, tab routing, text-entry behavior, final-group `List files`.
- Tests: routing contracts, deep Folder Tree boundary and final-group `List files`, existing ordinary navigation/range cases.
- Verification: focused non-UI, build, then desktop UI automation after approval.
- Risk: changing trailing extent destabilizes saved offsets or final-group alignment. Prefer measured boundary correction over removing the reserve unless a transient command-scoped reserve is demonstrably simpler.
- Rollback: routing and reserve/positioning changes are separate reviewable hunks.
- Stop criteria: no hidden-grid routing; both owner screenshots' expected placements are satisfied; `List files` remains stable.
- Documentation impact: UI mechanics and durable behavior.
- Follow-on: Stage 4.
- Automatic continuation: Yes.

### Stage 4 — Deep review, verification, and documentation

- Status: In progress
- Type: Review / verification / documentation
- Goal: Prove the refactor did not merely move duplication or create new mismatches.
- Steps:
  1. Run `code-review` over both full managers, base, routing callers, tests, and changed visual mechanics.
  2. Run `ui-review` for keyboard consistency, focus, selection truth, virtualization, blank-space layout, accessibility, and detached panes.
  3. Run focused `architecture-review` against the narrow-base decision and the composition fallback.
  4. Fix confirmed in-scope findings and rerun focused checks.
  5. Run required build and complete non-UI suite.
  6. Warn the owner and wait for explicit desktop-free confirmation before focused/full Phase 2 UI automation.
  7. Refresh architecture, decisions, UI mechanics, UI behavior, progress, and handoff truthfully.
- Verification:
  - `dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false`
  - `dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false`
  - focused Phase 2 navigation/List-files cases after explicit desktop-free confirmation
- Risk: UI automation timing or desktop interference. Do not run without approval; use observable state and bounded waits.
- Rollback: last verified stage/commit boundary.
- Stop criteria: reviews have no unresolved in-scope findings, automated gates pass, and owner acceptance instructions are ready.
- Documentation impact: required.
- Follow-on: mandatory owner test.
- Automatic continuation: No; desktop approval and owner acceptance are gates.

## Smallest Safe First Step

Introduce and test a pure shared vertical-navigation request calculation before moving either manager's visual positioning. This exposes semantic differences without simultaneously changing virtualization behavior.

## Alternatives Considered

1. **Another Folder Tree-only End patch** — rejected; it caused the blank-viewport regression and deepens duplicated semantics.
2. **One unified grid manager** — rejected; range selection, flat/grouped catalog positioning, nested Folder Tree grouping, and `List files` stable verification are genuinely different.
3. **Replace inheritance with composition immediately** — not selected. The existing base represents a stable WPF grid-manager relationship and the owner explicitly expects fundamental behavior there. Reconsider only if the base needs view-type switches or broad virtual policy hooks.
4. **Remove the trailing reserve outright** — premature; it may break final-group `List files`. Prefer measured standard-boundary placement or a proven command-scoped replacement.

## Overall Verification Strategy

Use pure tests for navigation requests and missing-selection semantics; focused mechanics/architecture tests for ownership and routing; deep FlaUI fixtures for real grouped virtualization and geometry; existing catalog range-selection and Folder Tree `List files` cases for regression protection; then the required build and complete non-UI suite. Manual owner testing remains mandatory because exact WPF scrolling behavior depends on the production-scale collection and real desktop rendering.

## Documentation Impact

Update `.agents/context/architecture.md` and `.agents/context/decisions.md` only after the final ownership boundary is implemented. Correct `.agents/standards/ui-mechanics.md` and `docs/ui-behaviour.md` so ordinary End means bottom placement while `List files` remains the sole group-at-top exception. Update progress/handoff and close/supersede plan state truthfully.

## Decision Points / Open Questions

None. The owner has explicitly requested the refactor and consistent fundamental behavior. Durable UI rules already define missing-selection and Home/End semantics.

## Final User Test Instructions

Prerequisites:

- Use the corrected build with a large ordinary grouped view and a large Folder Tree pane.

Actions:

1. In an ordinary composer view, select a middle row and press End; confirm the final row is selected at the bottom.
2. In Folder Tree, select a middle physical row and press End; confirm the final physical row is selected at the bottom with no large blank viewport below it.
3. Press Home in both views; confirm the first row and available group context are visible.
4. Repeat Home/End and Ctrl+Home/Ctrl+End with focus on the result grid, navigation tree, Folder Tree tab header, and command chrome.
5. With a search hiding the previously selected row, press Up/Down/Page Up/Page Down and confirm navigation begins from the topmost displayed physical/catalog row rather than jumping to the far end.
6. Invoke `List files` for a distant final catalog disc; confirm its Disc ID and folder headings remain at the top above the exact selected physical file.
7. In a Folder Tree search box, confirm Home/End still move the text caret and do not navigate rows.
8. Confirm Shift+Up/Down and Shift-click still extend catalog selection, and Left/Right still scroll only ordinary catalog columns.

Expected safety result: no data, database, folders, files, filtering, sorting, or view membership changes.

Cleanup/reset: None.

**Post-completion user test: mandatory.**

## Completion Log

- 2026-07-25: Replacement refactor plan created after owner screenshots proved the Folder Tree-only endpoint patch selected the correct row with incorrect viewport placement.
- 2026-07-25: Initial architecture/code audit confirmed duplicated vertical target switches and generations, a permanent command-specific trailing reserve leaking into standard End, a no-selection rule contradiction, and outer routing that can fall through to the hidden catalog manager.
- 2026-07-25: Stage 1 completed. Pure target tests cover all shared vertical keys, boundary clamping, Ctrl semantics, unsupported modifiers, empty results, and missing displayed selection. The deep Folder Tree automation contract now requires End to put the final physical row at the bottom, and the formerly contradictory catalog-search expectation follows durable UI-14.3.
- 2026-07-25: Stage 2 completed. `DataGridVerticalNavigation` is the single pure target resolver; `DataGridRowsViewManagerBase<TRow>` owns topmost-visible discovery, page sizing, positioning generations, single-selection/current-cell completion, shared viewport geometry, and bounded boundary realization. Both derived managers consume it without row-type switches.
- 2026-07-25: Stage 3 completed. Folder Tree's trailing reserve remains solely for explicit group-at-top `List files`; standard boundary positioning measures past that reserve and puts the final row at the bottom. Main-window key maps were removed and routing can no longer fall from Folder Tree into the hidden catalog manager. The catalog flat-row top calculation now reuses the same base viewport primitive. Boundary retries also own horizontal preservation/reset so plain Home/End retain the current offset and late Ctrl+Home/Ctrl+End passes cannot undo the leftmost offset.
- 2026-07-25: Deep review found no second command-specific viewport reserve or independent standard vertical-key implementation. Preview-window grids use native WPF navigation and do not participate in main browsing semantics. Catalog range/horizontal behavior, Folder Tree nested/group-at-top retry, detached-pane numeric jump, and pane scroll-offset persistence remain separate by design. The pane-local ScrollViewer traversal and redundant WPF preview routes are low-risk mechanics, not competing navigation policy, so they were not broadened into this refactor.
- 2026-07-25: Stage 4 automated gates are green: normal solution build and isolated app build have zero warnings/errors; focused mechanics/architecture passes 70/70; complete non-UI passes 503/503; `git diff --check` is clean; no test-created process remains. Focused Phase 2 UI automation and owner acceptance remain gated.
- 2026-07-25: Production owner testing caught a delayed regression the original automation still allowed: End placed the final Folder Tree row correctly for roughly 0.1 seconds, then WPF moved it back to the top above the trailing reserve. Root cause is delayed `DataGrid` bring-into-view work queued by selection/current-cell completion after alignment, not target calculation or startup-scan progress. Boundary selection now completes before final alignment and requires two stable ContextIdle passes; the deep UI assertion waits another 500 ms before accepting the geometry. The normal build and complete 503-test non-UI suite remain green; focused Phase 2 rerun is required.
- 2026-07-25: Superseded before final acceptance. The repository-wide timing audit showed that bounded dispatcher passes and the 500 ms automation observation window still use timing as proof of correctness. The replacement timing-hardening plan preserves Stages 1–3 and replaces the remaining verification stage with event/state-driven positioning plus repository-wide timing remediation.
