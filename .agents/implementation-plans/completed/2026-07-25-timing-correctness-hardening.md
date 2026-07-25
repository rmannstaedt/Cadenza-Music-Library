# Timing Correctness Hardening

- Status: Completed
- Created: 2026-07-25
- Last updated: 2026-07-25
- Owner/context: Music Library 2.3.3; repository-wide timing audit requested after production WPF navigation moved a correctly positioned final row roughly 0.1 seconds after apparent completion
- Related standards: `AGENTS.md`, `.agents/standards/architecture-principles.md`, `.agents/standards/coding-standards.md`, `.agents/standards/ui-mechanics.md`
- Related behavior/quality docs: `docs/ui-behaviour.md`, `docs/quality-requirements.md`
- Related decisions: `.agents/context/decisions.md` sections `LastModified Is Stamped By Persistence`, `WPF Scroll Positioning Must Be Measured`, and `Presentation Construction And Shared Grid Mechanics Stay Narrow`
- Skills: `implementation-plan`, `refactor-planning`, `plan-runner`, `code-review`, `architecture-review`, `ui-review`, `documentation-refresh`
- Supersedes remaining work in: `.agents/implementation-plans/superseded/2026-07-25-shared-grid-navigation-refactor.md`

## Refactor Verdict

Refactoring is justified for the WPF positioning path. A recurring visible defect is caused by treating a fixed number of dispatcher turns as proof that selection, virtualization, layout, and delayed `BringIntoView` work have settled. Increasing the count or elapsed delay would move the failure threshold without establishing correctness. The test and persistence findings require smaller targeted fixes rather than structural redesign.

## Goal

Remove machine-speed and scheduler-order assumptions from functional correctness in the audited production and test paths:

1. Make ordinary and Folder Tree row positioning complete from observable WPF state and prevent late selection-driven `BringIntoView` from undoing a completed placement.
2. Make Folder Tree trailing scroll reserve exist only for the explicit `List files` group-at-top operation and never leak into ordinary browsing.
3. Replace functional test sleeps and short observation windows with input-processed signals, explicit operation gates, state predicates, and centralized monotonic timeout circuit breakers.
4. Guarantee strictly increasing normal `Disc.LastModified` and `Track.LastModified` values without sleeping.
5. Restore a realistic SQL connection timeout for Database Setup.

## Non-goals

- Do not change typed-jump buffer duration, live-search debounce, tooltip duration, startup-worker lifecycle, EF provider retry policy, or intentional artificial test-mode scan delay.
- Do not remove documented Phase 3 performance thresholds or pretend they are hardware-independent functional requirements.
- Do not merge the ordinary and Folder Tree grid managers or move WPF mechanics into Presentation/Application.
- Do not change catalog projection, data scope, filesystem scanning, database schema, backup format, installer version, or physical files.
- Do not make tests wait forever. Timeouts remain centralized diagnostic/failure boundaries; they are not accepted as proof of success or stability.

## Assumptions

- Completed shared-navigation target calculation and routing from the superseded plan remain correct and are preserved.
- `List files` is the only workflow that needs trailing extent sufficient to align a final short group at the viewport top.
- A guarded target whose selection/current cell and measured geometry satisfy the requested invariant may complete immediately because later matching `RequestBringIntoView` work will be suppressed until a newer user/positioning operation supersedes it.
- SQL Server’s normal 15-second connection timeout is an appropriate setup default; explicit cancellation and busy feedback already remain available through the setup dialog.
- `datetime2` persistence supports a one-tick monotonic increment when `UtcNow` is equal to or earlier than the row’s retained timestamp.

## Current Problem And Findings

### Production WPF

- `DataGridRowsViewManagerBase` uses six boundary attempts and two delayed stable dispatcher passes.
- `FolderTreeRowsGridViewManager` independently uses six attempts and two delayed stable passes for grouped selection.
- `LibraryRowsGridViewManager` uses one-shot `Loaded`, `Render`, and `ContextIdle` callbacks; several paths align first and select afterward, allowing selection to queue a later viewport change.
- Folder Tree permanently grants the final row nearly one viewport of bottom margin. That command-specific extent gives delayed selection work enough legal range to move ordinary End from bottom alignment to a top-heavy viewport.
- The recent UI automation check waits 500 ms and can still false-pass if the regression occurs later on a slower or busier machine.

### Functional Tests

- Fixed `Thread.Sleep`, short finite `Task.Delay`, one-second `SpinWait`, duplicated two-second polling helpers, and wall-clock polling occur across UI automation and unit tests.
- Positive assertions can false-fail when expected work is slow.
- Negative/stability assertions can false-pass when forbidden or regressive work occurs after the observation window.
- Process cleanup deadlines and performance thresholds are legitimate circuit breakers/budgets but should be clearly separated from functional proof.

### Persistence And Setup

- A repository test sleeps 20 ms so a second `DateTime.UtcNow` stamp is probably later. Production stamping itself does not guarantee strict increase if the clock is equal or moves backward, while incremental import compares timestamps with `>`.
- Database Setup hard-codes a five-second SQL connection timeout, which can reject a valid cold or remote server prematurely.

## Desired End State

- One WPF-owned positioning coordinator observes actual container generation/layout/scroll state, cancels obsolete generations, and exposes truthful completion.
- Positioning selects/current-cells before final alignment and retains a narrowly scoped routed-event guard so delayed target `RequestBringIntoView` cannot alter a completed viewport.
- No functional WPF path declares success because a fixed number of dispatcher turns elapsed.
- Folder Tree enables trailing extent only for an active/completed `List files` target and releases it before ordinary navigation or a superseding interaction.
- UI automation waits for input processing and explicit positioning/status completion; unit tests coordinate through task/event gates and predicate waiters.
- Shared test waits use `Stopwatch`, a centralized configurable timeout multiplier, and diagnostic exceptions.
- Normal persistence stamps an updated row with `max(UtcNow, previous LastModified + one tick)`.
- Database Setup uses a 15-second connection timeout.

## Behavior-Preserving Boundary

Preserve all catalog and filesystem data, view membership, grouping, sorting, search, selection identity, keyboard mappings, horizontal behavior, range selection, detached panes, startup scan behavior, import/export formats, and existing `List files` group-at-top semantics. Preserve performance tests as explicit performance tests. No physical or database migration work is authorized.

## Intentional Behavior Corrections

- End/Home and grouped jumps remain at their documented position regardless of delayed framework callbacks or machine speed.
- A `List files` trailing reserve no longer remains part of normal Folder Tree scrolling after a newer ordinary interaction.
- Very fast consecutive saves receive strictly increasing `LastModified` values.
- Database Setup may wait up to 15 seconds rather than five for connection establishment.

## Affected Areas

- WPF grid mechanics: `DataGridRowsViewManagerBase.cs`, a new narrow WPF positioning collaborator if justified, `LibraryRowsGridViewManager.cs`, `FolderTreeRowsGridViewManager.cs`, `FolderTreePane.xaml`, `FolderTreePane.xaml.cs`, and the reserve converter/attached state.
- WPF tests: `WpfViewPaneMechanicsTests.cs`, `FolderTreeWpfMechanicsTests.cs`, `ArchitectureBoundaryTests.cs`, `Phase2WpfUiAutomationTests.cs`.
- Test synchronization: affected `MusicLibrary.Tests` files containing fixed functional delays/spins/pollers and a shared test-only waiter.
- Persistence/setup: `MusicLibraryDbContext.cs`, `DiscRepositoryTransactionTests.cs`, `DatabaseSetupWindow.xaml.cs`, and focused tests.
- Documentation/context listed above.

No schema, migration, application version, or installer change is included.

## Risks And Mitigations

- **Highest risk:** routed-event suppression could block legitimate later navigation. Restrict it to the exact target row/current operation and clear it on a superseding position request, selection change, unload, or direct user pointer interaction.
- Layout events can be noisy. Re-enter only when the operation is active, prevent recursive advancement, and perform work only when relevant container/geometry state changes.
- An impossible target could otherwise remain pending. Fail immediately if the target leaves the displayed items; cancel on unload/new generation/cancellation. Retain external timeouts only in callers/tests as diagnostic boundaries.
- Command-scoped reserve changes could regress final-group `List files`. Verify the same deep fixture for both group-at-top and subsequent End-at-bottom.
- Centralized test timeouts could hide performance regressions if used indiscriminately. Keep Phase 3 thresholds unchanged and do not apply timeout scaling to measured performance budgets.
- Monotonic timestamp clamping must not rewrite supplied backup/import timestamps. Preserve `PreserveSuppliedLastModified`.

## Stages

### Stage 1 — Replace dispatcher-count positioning with observable WPF state

- Status: Completed
- Type: Refactor / WPF bug fix / tests
- Goal: Remove fixed attempt/stable-pass correctness from ordinary and Folder Tree positioning.
- Affected: shared base, both derived managers, Folder Tree pane/reserve mechanics, focused mechanics and architecture tests.
- Steps:
  1. Introduce one narrow executable-owned positioning operation/coordinator that subscribes to container-generation/layout changes, owns generation/cancellation, and advances only while its target remains current.
  2. Add an exact-target `RequestBringIntoView` guard during and after successful placement; clear it on superseding interaction.
  3. Express start/end boundary, grouped top, and grouped-context completion as measured predicates rather than pass counts.
  4. Complete selection/current-cell before alignment on every selection-changing path.
  5. Make Folder Tree reserve an explicit grid operation state enabled only for `List files`; release it before standard navigation and superseding interaction.
  6. Expose truthful WPF automation item status for positioning so UI automation can wait on completion rather than elapsed time.
- Must remain unchanged: shared target calculation, key routing, catalog range/horizontal behavior, grouping, detached-pane behavior, and `List files` result.
- Tests: coordinator cancellation/generation/guard contracts where feasible; XAML/reserve ownership; existing navigation and Folder Tree mechanics.
- Verification: focused non-UI mechanics tests and solution build.
- Risks: over-broad suppression or event-loop reentrancy.
- Rollback: Stage 1 WPF files and tests form one isolated boundary.
- Stop criteria: no fixed attempt/stable-pass constant remains in functional grid positioning and all completion paths are state-based.
- Documentation impact: required in Stage 4.
- Automatic continuation: Yes.

### Stage 2 — Replace timing-based functional test proof

- Status: Completed
- Type: Test infrastructure / verification
- Goal: Remove arbitrary sleeps and short observation windows from functional tests across the repository.
- Affected: shared test helper plus every functional test identified by the audit; Phase 3 only for helper/circuit-breaker clarity, not threshold changes.
- Steps:
  1. Add a test-only monotonic predicate waiter with centralized default timeout, polling interval, diagnostics, cancellation, and optional environment timeout multiplier.
  2. Replace FlaUI input sleeps with `Wait.UntilInputIsProcessed`, UI state/automation predicates, and the Stage 1 positioning status.
  3. Replace positive `SpinWait` and copied async pollers with the shared waiter or explicit task/event gates.
  4. Replace negative finite delays with explicit in-flight/completion gates, input-processed acknowledgement, or deterministic state transitions. Remove or rewrite any assertion whose only proof is that “nothing happened for N ms.”
  5. Keep process-exit timeout as cleanup policy and Phase 3 thresholds as performance budgets; use `Stopwatch` rather than wall-clock deadlines.
- Must remain unchanged: tested product behavior and performance budgets.
- Tests: the changed tests themselves; focused non-UI suite before the full suite.
- Verification: `rg` audit showing no unexplained functional `Thread.Sleep`, short finite correctness `Task.Delay`, or duplicated polling helper remains.
- Risks: replacing a sleep with a waiter that still observes the wrong condition. Require predicates that represent completed behavior.
- Rollback: shared helper and per-test conversions are independently reviewable.
- Stop criteria: remaining finite waits are classified and justified as UX simulation, intentional blocker, performance budget, or cleanup circuit breaker.
- Documentation impact: test/quality guidance in Stage 4.
- Automatic continuation: Yes.

### Stage 3 — Harden persistence timestamps and SQL setup timeout

- Status: Completed
- Type: Persistence and setup bug fix / tests
- Goal: Remove real-clock sleeping from timestamp correctness and prevent premature SQL setup failure.
- Affected: `MusicLibraryDbContext`, repository tests, Database Setup connection-string construction/tests.
- Steps:
  1. Stamp modified discs/tracks with UTC now when later, otherwise previous value plus one tick.
  2. Preserve supplied timestamps exactly when `PreserveSuppliedLastModified` is active and preserve existing added-entity behavior.
  3. Remove the 20 ms repository-test delay and prove immediate consecutive updates are strictly ordered.
  4. Set Database Setup connection timeout to 15 seconds through a named policy constant or focused connection-string builder.
  5. Add focused verification for authentication/connection-string preservation and timeout.
- Must remain unchanged: schema, backup format, import timestamp preservation, authentication defaults, encryption, and certificate settings.
- Verification: focused persistence/setup tests, solution build, complete non-UI suite.
- Risks: accidental timestamp alteration during restore/import.
- Rollback: timestamp and setup hunks are independent.
- Stop criteria: deterministic timestamp test passes without delay; connection strings retain all existing options with the new timeout.
- Documentation impact: decisions/setup documentation in Stage 4.
- Automatic continuation: Yes.

### Stage 4 — Review, full verification, and documentation

- Status: Completed
- Type: Review / verification / documentation
- Goal: Verify the fixes across the whole audited scope and record durable mechanics accurately.
- Steps:
  1. Run `code-review` across all changed production/test paths and re-audit repository timing constructs.
  2. Run focused `architecture-review` and `ui-review` for the coordinator boundary, routed-event guard, command-scoped reserve, focus, accessibility, and WPF truthfulness.
  3. Fix confirmed in-scope findings and rerun focused checks.
  4. Run required solution build and complete non-UI suite.
  5. Warn the owner and wait for explicit desktop-free confirmation before focused/full Phase 2 UI automation; keep Phase 3 separate and run only with the same approval.
  6. Refresh architecture, decisions, UI mechanics, UI behavior, quality requirements, project guide, progress, and handoff where behavior/ownership changed.
  7. Move this plan to `completed/` only after automated gates are recorded; owner acceptance remains mandatory post-completion.
- Verification:
  - `dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false`
  - `dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false`
  - focused/full Phase 2 after explicit desktop approval
  - Phase 3 only as a separate approved performance run
  - `git diff --check`
- Risks: desktop automation interference and latent production-scale virtualization behavior.
- Rollback: last green stage.
- Stop criteria: reviews have no unresolved in-scope findings, automated gates pass or a precise blocker is recorded, and owner instructions are current.
- Documentation impact: required.
- Automatic continuation: No when desktop approval is required; otherwise continue through non-UI documentation gates.

## Alternatives Considered

1. **Increase dispatcher attempts or sleep duration** — rejected; this only raises the machine/load threshold.
2. **Wait for two or more idle/layout passes** — rejected as success proof; event ordering does not guarantee no later `BringIntoView`.
3. **Remove Folder Tree reserve entirely** — rejected because final-group `List files` needs extra extent.
4. **Keep permanent reserve and repeatedly repair End** — rejected; command-specific layout remains able to leak into ordinary browsing.
5. **Inject a clock solely for the timestamp test** — insufficient by itself; normal production stamps would still not be strictly increasing. Monotonic clamping is the smaller correctness rule.
6. **Make every timeout user-configurable** — rejected as unnecessary complexity. Only deployment-sensitive setup timeout changes; test timeout scaling remains test-only.

## Verification Strategy

Use pure/mechanics tests for navigation targets and positioning ownership, event-driven UI automation for actual virtualization/geometry, deterministic gates for async state-machine tests, isolated SQL integration tests for timestamps, and focused connection-string tests for setup policy. Build and the complete non-UI suite remain mandatory. UI automation remains desktop-gated. Phase 3 remains an explicitly hardware-sensitive performance suite rather than functional proof.

## Decision Points / Open Questions

None. The owner explicitly requested planning and implementation of all audit findings. The changes preserve documented behavior and use the review’s recommended defaults.

## Final User Test Instructions

Prerequisites:

- Use the corrected build with the normal production catalog.
- Allow startup scanning to run normally; testing need not wait for it to finish.

Actions:

1. Open a large ordinary grouped view, press End, wait naturally, and confirm the final row remains selected at the bottom.
2. Open a large Folder Tree view, press End immediately and again after startup scanning completes; confirm the final physical row remains at the bottom with no blank viewport.
3. Use `List files` for a distant final disc; confirm its Disc ID/folder context remains at the top above the exact selected file.
4. After that `List files` result, press End; confirm the command-specific trailing extent is released and the final row appears at the bottom.
5. Repeat Home/End from the grid, navigation tree, tab header, and command area; confirm normal text boxes retain native Home/End behavior.
6. In Database Setup, use a valid cold/remote SQL Server if available and confirm connection testing remains cancellable and no longer fails at five seconds.
7. Make two immediate successive edits to the same saved track, export a native backup, and confirm the later row has a strictly later `LastModifiedUtc`.

Expected safety result:

- No catalog membership, physical file/folder, backup format, or configured path changes occur from navigation testing.
- Failed SQL connection still reports failure; cancellation remains distinct from failure.
- Backup/import preserves supplied timestamps.

Where to inspect:

- Main-window and Folder Tree selection/viewport.
- Database Setup status text.
- Optional native backup JSON `LastModifiedUtc` values.

Cleanup/reset:

- Close Database Setup without saving any temporary connection value.
- Restore any intentionally edited test track text if desired.

**Post-completion user test: mandatory.**

## Completion Log

- 2026-07-25: Consolidated plan created from the repository-wide timing audit. The active shared-grid plan was moved to `superseded/` after its remaining fixed-pass stabilization and 500 ms test observation were shown to be insufficient correctness proof.
- 2026-07-25: Stages 1-3 completed. Shared WPF positioning now advances from observable layout/container state, guards the exact completed target from late `RequestBringIntoView`, and scopes Folder Tree trailing extent to `List files`. Functional tests use centralized monotonic waits or explicit gates; the 20 ms timestamp delay is removed through strictly advancing persistence stamps; Database Setup uses a named 15-second connection timeout. Solution build is clean and the complete non-UI suite passes 503/503.
- 2026-07-25: Code/architecture/UI review found and corrected two in-scope issues: cancellation is marshalled to the WPF dispatcher and target identity uses reference identity; remaining one-shot main-window catalog positioning/column callbacks were removed. Durable documentation was refreshed. Phase 2 and Phase 3 remain blocked only on the required explicit desktop-free confirmation.
- 2026-07-26: Desktop verification exposed and corrected a self-sustaining viewport-reset layout loop, a synchronous pending-selection completion race, premature success before the final WPF scroll layout, and the false assumption that a final `DataGridRow` margin contributes usable virtualized scroll extent. The command-scoped reserve now belongs to the virtualizing items panel, and success is confirmed through observable geometry at dispatcher idle rather than a timed delay or fixed retry count. Two UI tests were corrected so they no longer ask UI Automation to discover non-realized rows before the action under test. Final gates pass: solution build 0 warnings/errors; complete non-UI 504/504; complete Phase 2 WPF 44/44; Phase 3 performance 7/7; `git diff --check` clean apart from repository line-ending notices; no test-created process remained. All automated work is complete; the documented owner test remains mandatory.
