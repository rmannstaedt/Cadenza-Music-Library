# Nonblocking Folder Tree Startup

**Status:** Completed  
**Created:** 2026-07-23  
**Last updated:** 2026-07-23  
**Owner/context:** Ruben / correction to restored Folder Tree startup behavior

## Related Guidance

- `AGENTS.md`
- `.agents/context/architecture.md`
- `.agents/context/decisions.md`
- `.agents/standards/architecture-principles.md`
- `.agents/standards/coding-standards.md`
- `.agents/standards/ui-mechanics.md`
- `docs/ui-behaviour.md`
- `docs/quality-requirements.md`
- Skills: `implementation-plan`, `plan-runner`, then `code-review`, `ui-review`, and `documentation-refresh`

## Goal

Make restored Folder Tree startup fully nonblocking:

1. The main window and navigation remain responsive while filepath snapshot data loads.
2. The user can switch immediately to any catalog view.
3. Folder Tree preparation completes in the background and never pulls the user back to it.
4. The visible loading surface remains truthful and visibly active while preparation is incomplete.
5. Slow or unexpectedly synchronous filepath-loading work never runs on the WPF dispatcher.

## Non-Goals

- Do not change startup filesystem scan scope, reconciliation rules, or manual refresh behavior.
- Do not add continuous scanning or polling.
- Do not change database schema, persistence format, or persisted view keys.
- Do not add invented percentage completion where the repository cannot report bounded progress.
- Do not optimize or redesign snapshot query shape unless focused evidence shows a separate query defect.

## Current Problem

`MainWindowViewModel.InitializeAsync()` special-cases a restored Folder Tree view by awaiting
`PrepareFolderTreeAsync()` before initializing the browser. That makes filepath preparation an
explicit startup prerequisite, contrary to the background-only requirement.

`FolderTreeWorkspaceViewModel.PrepareCoreAsync()` invokes the snapshot-loading operation from the
WPF context. Although the repository API is asynchronous, work before its first incomplete await
and any unexpectedly synchronous provider work can still consume the dispatcher. The reported
unresponsive window and non-animating indeterminate bar demonstrate that the current boundary is
not strong enough.

## Desired End State

- Browser initialization always completes independently of Folder Tree preparation.
- Active Folder Tree preparation is launched without awaiting it from main-window startup.
- Snapshot loading is scheduled on a worker thread.
- UI state and collection publication return to the captured UI context.
- A delayed completion updates only its own workspace and does not change `Browser.SelectedView`.
- Folder Tree displays an animated indeterminate progress indicator and a message explaining that
  filepath data is loading in the background and other views remain available.

## Behavior-Preserving Boundary

- Only the active Folder Tree workspace prepares on demand.
- Folder Tree remains based on the shared last-known SQL snapshot and opening it never initiates
  filesystem enumeration.
- The independent once-per-startup filesystem scan still begins only after `MainWindow.Show()`.
- Existing pane commands, manual refresh, grouping, selection, and persisted state remain unchanged.
- Errors remain contained and visible through the existing error surface.

## Intentional Behavior Changes

- Restoring directly into Folder Tree no longer waits for its filepath snapshot before ordinary
  browser initialization completes.
- Snapshot loading is explicitly dispatched away from the WPF UI thread.
- Loading copy tells the user that preparation is background work and navigation remains available.

## Risks And Mitigations

- **Cross-thread WPF mutation:** move only snapshot loading to a worker thread; keep workspace
  properties, pane construction, and bulk publication on the captured UI context.
- **Late completion after navigation:** capture the workspace instance before awaiting and never
  assign `Browser.SelectedView` from preparation completion.
- **Duplicate preparation:** preserve the workspace's single cached preparation task.
- **Lost snapshot update race:** retain versioned final reprojection after preparation.
- **False progress:** retain indeterminate activity instead of inventing a percentage.
- **Hidden exception:** keep fire-and-forget execution wrapped by the existing contained exception
  handling and add regression coverage.

## Stage 1 — Characterize And Correct The Async Boundary

**Type:** Implementation + focused tests  
**Status:** Completed

### Steps

1. Replace the restored-Folder-Tree startup special case with browser-first initialization followed
   by contained background preparation.
2. Capture the selected workspace before asynchronous preparation begins.
3. Run snapshot loading through a worker-thread boundary while preserving UI-context continuation.
4. Update the loading message without changing the existing overlay layout or navigation surface.
5. Replace the obsolete priority test with a controllable blocked-snapshot scenario proving:
   - `InitializeAsync()` completes while snapshot loading is blocked;
   - catalog navigation can change immediately;
   - late completion prepares the original workspace;
   - late completion does not reactivate Folder Tree.

**Rollback:** restore the prior initialization ordering and direct snapshot await.  
**Stop criteria:** UI state must be mutated from a worker thread, exceptions become unobserved, or
normal catalog startup waits for Folder Tree preparation.  
**Automatic continuation:** Yes.

## Stage 2 — Verification, Review, And Documentation

**Type:** Verification + review + documentation  
**Status:** Completed

### Steps

1. Run focused startup/Folder Tree tests and relevant XAML mechanics tests.
2. Run `code-review` for concurrency, context capture, exception containment, and late-result safety.
3. Run `ui-review` for navigation availability, loading truthfulness, visible activity, and layout.
4. Apply accepted findings and rerun focused tests.
5. Use `documentation-refresh` for UI behavior, quality requirements, durable context, progress, and
   handoff state.
6. Run `git diff --check`, the required solution build, and complete non-UI test suite.
7. If the desktop remains free, perform focused startup UI verification; stop only test-created
   leftover processes.
8. Move this plan to `completed/`.

**Rollback:** documentation/review corrections remain separately identifiable.  
**Stop criteria:** failed build/non-UI suite, dispatcher starvation remains reproducible, or a
High/Critical review finding remains unresolved.  
**Automatic continuation:** Yes unless UI verification exposes a new behavioral decision.

## Stage 3 — Correct Live WPF Dispatcher Repost Loop

**Type:** Live diagnosis + implementation + focused regression  
**Status:** Completed

### Evidence

Owner acceptance testing reproduced a permanent navigation lock in two production-data launches.
Live process diagnostics established that:

- the machine was not CPU-starved;
- the WPF UI thread alone consumed approximately one full logical core;
- repeated stack samples alternated between dispatcher queue-management calls;
- a five-second sampling trace identified
  `FolderTreeWorkspaceViewModel.HandleLocationsChanged` inside the hot dispatcher loop;
- the handler redispatches to the captured `SynchronizationContext`, then compares context object
  identity and recursively redispatches when WPF supplies a different context object instance on
  the same dispatcher thread.

This invalidates the prior completion gate: the delayed fake used by UI automation did not publish
the real startup scan's location-change notification and therefore did not exercise this path.

### Steps

1. Replace recursive context-affinity redispatch with one bounded dispatch into a private contained
   async handler.
2. Add a regression context that deliberately does not preserve context object identity inside
   `Post`, matching the WPF behavior exposed by the trace.
3. Verify a location-change notification results in bounded dispatch and a completed Folder Tree
   state update rather than recursive reposting.
4. Rebuild and rerun focused and complete non-UI verification.
5. Repeat owner acceptance testing with production data before returning this plan to completed.

**Rollback:** restore the previous handler only if the replacement violates UI-thread publication;
do not restore the context-identity recursion.  
**Stop criteria:** event handling can mutate WPF-bound state from a worker, exceptions become
unobserved, or the production-data window still starves navigation.  
**Automatic continuation:** Yes through automated verification; owner acceptance remains the final
mandatory post-completion test.

## Verification Strategy

- Focused ViewModel test with a deliberately blocked snapshot implementation.
- Existing Folder Tree presentation and WPF mechanics tests.
- Required build:

```powershell
dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false
```

- Complete non-UI suite:

```powershell
dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false
```

- Focused manual/UI verification only while the desktop is free.

## Stage 4 — Prevent Per-Root Full-Projection Churn

**Type:** Performance correction + focused regression + production-data acceptance  
**Status:** Completed

### Evidence

After the dispatcher repost loop was corrected, owner acceptance found a separate responsiveness
problem: Folder Tree initially loads, but navigation clicks remain delayed by three to four seconds
and may require repeated clicks for more than half a minute.

The current notification path explains the duration and cadence:

- the startup scan publishes state before and after each of 54 roots;
- `AudioLocationPresentationService` converts every state update into `LocationsChanged`;
- every prepared Folder Tree workspace responds by rebuilding the complete projection;
- each accepted projection republishes the full bound row collection and forces WPF grid layout.

Progress-only state is therefore coupled to an expensive collection-replacement signal.

### Steps

1. Give startup-scan lifecycle/progress its own Presentation event.
2. During `Running`, update typed scan flags and status copy only; do not increment the filepath
   change version or rebuild bound row collections.
3. Raise one location-change notification when startup scanning becomes terminal so the completed
   snapshot is projected once.
4. Add focused tests proving many running progress updates cause zero location-change notifications
   and one terminal update causes exactly one.
5. Rebuild, run focused and complete non-UI verification, then repeat production-data startup
   acceptance with immediate single-click navigation throughout the scan.

**Behavior boundary:** Progress remains visible, manual refresh remains disabled only while the
startup scan is running, per-root reconciliation defers snapshot publication, and terminal
success/issue/cancel/failure state remains truthful. Existing manual refresh, editor refresh,
forgetting, and snapshot-load notifications remain ordinary location changes.  
**Rollback:** restore the combined event only if separate progress delivery fails to update command
state or status; do not restore per-root full projection.  
**Stop criteria:** progress becomes stale, terminal rows do not refresh, manual refresh is enabled
during startup scanning, or any single navigation click remains materially delayed by projection
publication.  
**Automatic continuation:** Yes through automated verification; production-data owner acceptance is
the final mandatory test.

## Stage 5 — Isolate Startup Reconciliation From WPF

**Type:** Runtime isolation + responsiveness correction + production-data acceptance  
**Status:** Completed

### Evidence

After eliminating per-root projection churn, deferred snapshot materialization, inactive-workspace
fan-out, and eager WPF row publication, repeated production launches still lost or delayed input
only for the approximately 30-second physical scan lifetime. A controlled launch with startup scan
disabled was responsive; the immediately following ordinary launch was not. This isolated the
remaining contention to filesystem/SQL reconciliation executing inside the WPF process rather than
Folder Tree rendering or ordinary catalog navigation.

### Steps

1. Keep Application `AudioLocationStartupScanService` as the scan-policy owner, but execute it in a
   hidden helper invocation of the same executable.
2. Let the WPF composition root own process launch, redirected typed state, cancellation, and child
   lifetime; run the helper at Idle process priority.
3. Refresh the interactive process's shared SQL snapshot once after terminal worker state.
4. Halve worker progress publications, coalesce pending WPF progress at `Background` dispatcher
   priority, and apply only newly completed cumulative root results.
5. Preserve the non-overlap invariant by disabling every manual filepath-refresh surface and
   rejecting refresh at the Presentation boundary while startup scanning is running.
6. Verify worker protocol/proxy behavior, focused Folder Tree/editor state, the complete non-UI
   suite, and repeated production-data launches.

**Behavior boundary:** The startup scan remains a complete once-per-startup scan. No timestamp
cache, watcher, recurrence, or continual monitoring is introduced. Manual refresh returns after
terminal startup state. UI-test mode never launches the helper or touches configured live roots.  
**Rollback:** restore in-process orchestration only if helper startup cannot report typed failure;
do not restore dispatcher/projection fan-out or UI-thread filesystem work.  
**Stop criteria:** input remains materially delayed during the worker lifetime, the helper can
survive normal parent shutdown, terminal state fails to refresh the parent snapshot, or manual and
startup scans can overlap.  
**Automatic continuation:** Completed after owner acceptance.

## Decision Points

No blocking decision is open. The requested behavior explicitly authorizes background preparation
and immediate navigation. An indeterminate animated indicator is the truthful default because
snapshot loading currently exposes no bounded item-count progress contract.

## Final User Test Instructions

### Prerequisites

- Close other Music Library instances.
- Leave a Folder Tree view selected before closing Music Library.

### Test

1. Start Music Library.
2. While `Loading filepath data in the background…` is visible, immediately select several ordinary
   catalog views.
3. Confirm each selection changes immediately and catalog data begins loading normally.
4. Return to Folder Tree while preparation is incomplete.
5. Confirm the indeterminate progress bar is visibly animated and the message says that other views
   remain available.
6. Switch away again and wait for preparation to finish.
7. Return to Folder Tree and confirm its panes and rows are ready; confirm the application did not
   switch back automatically.
8. Confirm manual `Refresh tab` remains available after the independent startup scan completes.

### Expected Safety Result

- No startup filepath load freezes input, rendering, navigation, or window movement.
- Late completion cannot overwrite the user's current selected view.
- No additional filesystem scan is started by opening Folder Tree.

### Cleanup / Reset

- No data cleanup is required.
- Select any preferred view before exit if a different startup view is desired next time.

Post-completion user test: completed successfully with production data.

## Completion Log

- 2026-07-23: Plan created after the owner reproduced a restored Folder Tree startup that remained
  on `Loading filepath data…`, did not animate visible progress, and prevented navigation.
- 2026-07-23: Stage 1 completed. Browser initialization no longer awaits restored Folder Tree
  preparation; preparation captures its workspace, snapshot loading is forced off the WPF
  dispatcher, and the loading copy explicitly identifies background work and available navigation.
  Replaced the obsolete snapshot-priority test with a blocked-load regression proving immediate
  initialization, catalog navigation during the block, preparation after release, and no late
  reactivation. Focused startup, projection, Folder Tree presentation, and WPF mechanics tests pass
  62/62 with no warnings. No blocking user action.
- 2026-07-23: Stage 2 completed. Code/UI review found no concurrency or MVVM-boundary defect and
  added accessible live-status/progress identities plus a XAML contract test. Durable docs now state
  that restored-view preparation is non-modal, off-dispatcher, and late-result safe. The required
  build succeeds with 0 warnings/errors, complete non-UI passes 435/435, and `git diff --check` is
  clean apart from existing line-ending notices. A dedicated FlaUI scenario deliberately holds
  filepath preparation for 30 seconds and proves navigation to `Music\index` within the five-second
  threshold (1/1 passed). Two older grid/tree automation cases remain inconclusive on the current
  desktop because UI Automation does not expose their virtualized/tree descendants; one diagnostic
  run confirmed all four prepared tab items and no contained application error. Owner acceptance
  remains mandatory. No blocking implementation action.
- 2026-07-23: Plan reopened after mandatory owner acceptance reproduced the lock. Live sampling
  proved an infinite dispatcher repost loop in `HandleLocationsChanged`, caused by treating
  `SynchronizationContext` object identity as thread-affinity identity. Stage 3 is in progress.
- 2026-07-23: Stage 3 completed. Location-change delivery now performs at most one UI-context post
  and enters a separate contained async handler, so a different WPF context object cannot recursively
  requeue the callback. A deliberately non-identity-preserving context regression fails on the former
  loop and now passes. Focused Folder Tree/startup verification passes 26/26, the required build has
  0 warnings/errors, and complete non-UI verification passes 436/436. The focused FlaUI rerun did not
  produce a valid result because UI Automation descendant traversal hung until the 120-second harness
  timeout; forced process-tree teardown produced an orphaned Windows CLR error dialog, which was
  dismissed, and no test process remained. The owner then tested the freshly rebuilt executable
  against production data: filepath loading completed and navigation worked. Live measurement showed
  the corrected UI thread waiting normally at 15.6 ms CPU per second, compared with approximately
  984 ms per second during the defect. Focused code/UI review found no remaining issue in the bounded
  dispatch change. Documentation and durable context now record the WPF affinity invariant.
- 2026-07-23: Plan reopened for Stage 4 after owner acceptance found three-to-four-second navigation
  delays and missed/repeated clicks for more than half a minute after initial Folder Tree loading.
  Source correlation shows every per-root startup progress publication currently triggers a complete
  Folder Tree projection and WPF row-collection replacement. Stage 4 separates cheap lifecycle
  progress from the one terminal location refresh.
- 2026-07-23: Stage 4 implementation and automated verification are complete. Presentation now
  publishes typed startup progress separately from filepath-location changes; all 54 running updates
  leave the location revision and bound rows unchanged, while one terminal update triggers one final
  projection. Focused startup/Folder Tree tests pass 31/31, the required build has 0 warnings/errors,
  and complete non-UI verification passes 437/437. A freshly launched production-data instance showed
  its WPF UI thread idle at 0 ms CPU over one second during the startup scan. Mandatory owner
  single-click navigation acceptance is in progress before review/documentation closure.
- 2026-07-23: Production correlation found an additional batch-cost defect behind the remaining
  half-to-two-second pauses: production `AudioLocationScanService` refreshed and materialized the
  complete SQL snapshot after every root, unlike the startup fake. Startup root scans now request
  deferred snapshot refresh and the startup orchestrator refreshes once after the full batch;
  manual refresh retains after-scan publication. A production-service regression proves deferred
  scans reconcile without reloading, and startup coverage requires exactly two snapshot loads
  (initial configuration plus final publication) with every root in deferred mode. Focused tests
  pass 31/31, the required build has 0 warnings/errors, and complete non-UI passes 438/438. Across
  five seconds of the second live production-data startup, the UI thread was waiting in every
  sample and used 0 ms in eight half-second intervals, 31.2 ms in one, and 15.6 ms in one; working
  set remained stable near 462 MB. Owner single-click acceptance remains in progress.
- 2026-07-23: Owner acceptance still found partial-to-total input loss for roughly the 25-second
  startup-scan lifetime. An active-click trace exposed a remaining normal-priority dispatcher
  fan-out: each progress publication reached every genre workspace and every workspace reposted
  another callback even when it had never been opened. With two publications per root and roughly
  twenty workspaces, more than a thousand callbacks could run ahead of mouse input. Workspaces now
  ignore progress until their panes exist, ignore terminal location changes until first preparation,
  and use the owning UI thread identity to avoid redundant synchronization-context reposts.
- 2026-07-23: Demand-driven row publication, source-order WPF grouping, and inactive-workspace
  projection suppression reduced the pauses but did not eliminate the scan-lifetime correlation.
  A controlled no-scan launch was responsive and the next ordinary launch was not, proving that the
  remaining contention belonged to in-process physical enumeration/SQL reconciliation.
- 2026-07-23: Stage 5 moved startup reconciliation into a hidden invocation of the same executable.
  The interactive process launches it after window publication, sets Idle priority, consumes typed
  prefixed progress, refreshes its shared snapshot once at terminal state, and kills the worker on
  shutdown. Progress publication is halved, coalesced below input priority, and applied
  incrementally. Focused startup/Folder Tree/editor tests pass 69/69.
- 2026-07-23: Final code/UI review found one process-isolation regression: editor
  `Refresh filepaths` was not gated by startup state even though its former in-process batch gate no
  longer spanned the worker. The command and Presentation refresh boundary now both reject overlap,
  with focused regression coverage. The required build is clean and the complete non-UI suite
  passes 442/442. Repeated production-data owner testing reports startup response times on target.
  The complete scan remains intentional; the discussed timestamp-cache optimization was not
  adopted.
