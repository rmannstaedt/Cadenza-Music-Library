# Code Review Remediation

**Status:** Completed  
**Created:** 2026-07-23  
**Last updated:** 2026-11-25\
**Owner/context:** Project owner and Codex; follows the complete-solution code review at commit `e1930b8`  
**Related skills:** `implementation-plan`, `plan-runner`  
**Related standards/docs:** `AGENTS.md`, `.agents/context/architecture.md`, `.agents/context/decisions.md`, `.agents/standards/architecture-principles.md`, `.agents/standards/coding-standards.md`, `docs/PROJECT_GUIDE.md`, `docs/quality-requirements.md`

## Goal

Correct the six accepted code-review findings without changing catalog semantics, backup format version, UI workflows, database schema, folder transformation behavior, or workstation configuration UX:

1. export native backups from one transactionally consistent SQL snapshot;
2. prevent stale editor lookup requests from replacing current suggestions;
3. cancel superseded library-row loads and their database/projection work;
4. keep post-commit snapshot warning publication nonfatal even if an observer fails;
5. persist UI-state and column-width JSON atomically;
6. remove unreachable legacy migration test code.

## Non-Goals

- Do not change the native backup schema or increment format version 6.
- Do not serialize backups or Folder Tree refreshes through a new application-wide UI lock; backup consistency belongs at the database read boundary.
- Do not change editor lookup contents, filtering rules, or visible behavior except preventing stale results.
- Do not change progressive row rendering, caching, preload behavior, search debounce timing, or view-selection semantics except canceling obsolete work.
- Do not change the current SQL Authentication credential-storage decision. The per-user plaintext connection string is an explicitly accepted single-workstation tradeoff. DPAPI would bind recovery to a Windows profile and Credential Manager would add a second hidden maintenance store, so neither satisfies the owner's condition of no additional installation, usage, or maintenance burden.
- Do not run FlaUI or performance tests without first notifying the owner and receiving confirmation that the workstation UI is free.

## Assumptions

- SQL Server is the only persistence provider.
- EF Core execution uses SQL Server's retry strategy. The backup read must run through the existing fresh-context retry executor because production enables retry-on-failure and EF does not permit an independently initiated transaction outside the execution strategy.
- A read-only `Serializable` transaction is acceptable for backup export and provides a consistent view without requiring database-level snapshot-isolation configuration. If focused testing shows unacceptable blocking or retry incompatibility, stop before changing isolation semantics.
- One active library-row request is owned by `LibraryBrowserViewModel`; a new view/search request may cancel the preceding load.
- Cancellation from obsolete UI work is not a user-visible error.
- UI settings remain per-user and disposable; atomic replacement should preserve the prior file if serialization or replacement fails.

## Current Problem / Current State

- `CadenzaBackupService.BuildDocumentAsync` issues several independent no-tracking queries without an explicit transaction. A Folder Tree refresh can commit between them and create a backup that fails its own location validator.
- `DiscEditorWorkspaceViewModel` starts lookup tasks without request identity or cancellation, so late results can overwrite current genre suggestions.
- `LibraryRowsLoadRequest` has no cancellation token; preview and full query work continue after view/search supersession.
- `AudioLocationSnapshotPublisher` invokes warning observers inside its containment catch; an observer exception escapes after durable work has committed.
- `JsonUserSettingsStore` overwrites destination JSON directly and silently falls back to defaults after partial/corrupt writes.
- `Test-AudioFolderNamingMigration.ps1` returns at line 26 and retains a large permanently unreachable historical fixture.

## Desired End State

- Every native backup document represents one database state and validates/imports independently of concurrent folder refreshes.
- Only the latest editor lookup request can publish values.
- View/search supersession promptly cancels obsolete query/projection work and starts the latest requested load.
- Snapshot publication always returns its success/warning result; observer failures cannot reinterpret a committed mutation as failed.
- UI settings use same-directory temporary files and atomic replacement, leaving the prior file intact on failure.
- The legacy migration script contains only its active quarantine assertions.

## Behavior-Preserving Boundary

- Catalog entities, Disc ID/track identity, import/export payload shape, filesystem matching, and folder mutation rules remain unchanged.
- Existing successful backup/import, editor, search, navigation, preload, settings, and post-commit warning messages remain unchanged.
- Cancellation is silent only for requests already superseded by newer UI state.
- Existing legacy migration Apply/Rollback modes remain permanently disabled.

## Intentional Behavior Changes

- A backup export may hold a consistent read transaction for the duration of its SQL reads.
- Obsolete editor lookup and library-row operations terminate early instead of completing unused work.
- A throwing warning subscriber is ignored after other subscribers have been given an opportunity to receive the warning.
- Interrupted UI-settings writes retain the last complete file instead of risking partial JSON.

## Affected Areas

- `Infrastructure/CatalogBackup/CadenzaBackupService.cs`
- backup integration tests in `Cadenza.Tests/CadenzaBackupServiceTests.cs`
- `Presentation/ViewModels/DiscEditorWorkspaceViewModel.cs`
- editor tests in `Cadenza.Tests/Phase1DEditorViewModelTests.cs`
- `Presentation/Services/LibraryRowsLoadRequest.cs`
- `Presentation/Services/LibraryRowsLoader.cs`
- `Presentation/ViewModels/LibraryBrowserViewModel.cs`
- query/load tests in `Cadenza.Tests/Phase1BProjectionSearchTests.cs`
- `Application/Services/AudioLocationSnapshotPublisher.cs`
- `Cadenza.Tests/AudioLocationSnapshotPublisherTests.cs`
- `Presentation/Services/JsonUserSettingsStore.cs`
- settings tests in `Cadenza.Tests/Phase1CNavigationSettingsColumnTests.cs`
- `scripts/Test-AudioFolderNamingMigration.ps1`
- relevant architecture/decision/progress/quality documentation

## Risks And Mitigations

- **Backup blocking/deadlock:** keep the transaction read-only and short; use existing query order; exercise concurrent refresh/export against a disposable database.
- **Cancellation races:** use request-owned `CancellationTokenSource` instances, generation checks, and disposal under one clear owner; never publish cancellation as an error for superseded work.
- **Shared catalog preload:** do not cancel the deliberately shared catalog cache task merely because one view stops waiting; cancel request-specific waiting and projection only.
- **Lookup disposal races:** capture a monotonically increasing request id and cancellation source; publish only while both still match current state.
- **Event observer isolation:** invoke each subscriber independently so one failure does not suppress later subscribers.
- **Atomic settings portability:** use a sibling temporary file and `File.Move(..., overwrite: true)`, matching the existing configuration/backup pattern; always clean temporary files.
- **Test brittleness:** test behavior and contracts rather than private source spelling.

## Staged Implementation Plan

### Stage 1 — Consistent native backup reads

**Type:** Persistence implementation + integration test  
**Status:** Completed 2026-07-23  
**Goal:** Build every backup document from one consistent SQL state.

**Steps:**

1. Run backup document construction through `DbContextRetryExecutor` so each retry attempt owns one fresh context and transaction.
2. Add an explicit read transaction around all `BuildDocumentAsync` queries.
3. Use `IsolationLevel.Serializable` through EF Core so correctness does not depend on database snapshot-isolation configuration.
4. Complete all queries before committing the read transaction; preserve output ordering and format version.
5. Add disposable-database verification that every export reader command participates in the serializable transaction and that the resulting document remains valid/round-trippable.
6. Retain existing atomic file-write behavior.

**Verification:** focused backup tests; solution build.  
**Rollback point:** remove the read transaction and focused test.  
**Stop criteria:** retry-strategy incompatibility, deadlock in the disposable scenario, or need for a database configuration/schema change.  
**Documentation impact:** backup consistency guarantee.  
**Automatic continuation:** Yes after verification passes.  
**End-of-stage classification:** No blocking user action.

### Stage 2 — Latest-request editor lookup publication

**Type:** Presentation behavior fix + unit tests  
**Status:** Completed 2026-07-23  
**Goal:** Prevent stale lookup results or failures from changing current suggestions.

**Steps:**

1. Add request generation/cancellation ownership to `DiscEditorWorkspaceViewModel`.
2. Cancel the prior lookup when a track/genre replacement starts and when the editor closes.
3. Pass cancellation through `ICadenzaEditingService.GetEditorLookupsAsync` if not already supported end-to-end.
4. Publish or clear suggestions only when the completing request is still current; treat superseded cancellation silently.
5. Add deterministic out-of-order success and failure tests.

**Verification:** focused editor tests; solution build.  
**Rollback point:** restore current `LoadEditorLookupsAsync`.  
**Stop criteria:** lookup cancellation would alter save/dirty state or requires a new UI interaction.  
**Documentation impact:** none unless cancellation ownership is architecturally noteworthy.  
**Automatic continuation:** Yes after verification passes.  
**End-of-stage classification:** No blocking user action.

### Stage 3 — Cancel superseded library-row work

**Type:** Presentation/Application performance and correctness fix + unit tests  
**Status:** Completed 2026-07-23  
**Goal:** Stop obsolete preview/query/projection work and promptly serve the latest view/search request.

**Steps:**

1. Add a cancellation token to `LibraryRowsLoadRequest` or an equivalent request-owned cancellation contract.
2. Let `LibraryBrowserViewModel` cancel the active load whenever selected view, search text, reload, or invalidation supersedes it.
3. Pass the token to preview and streamed query APIs and use `WithCancellation` for enumeration.
4. Distinguish expected supersession cancellation from real failures; preserve generation/current-request checks before every publication and cache write.
5. Keep shared catalog preload/cache ownership independent; cancel only waiting/projection work unless `Invalidate` explicitly invalidates the cache.
6. Add tests proving cancellation reaches preview/stream operations, no stale rows/status are published, and the newest request completes.

**Verification:** focused projection/search/load tests; solution build; non-UI suite at stage end because this affects central browsing.  
**Rollback point:** remove request cancellation while retaining existing generation checks.  
**Stop criteria:** visible row flicker/regression, cache corruption, or canceled requests surface as errors.  
**Documentation impact:** quality/performance behavior.  
**Automatic continuation:** Yes after verification passes.  
**End-of-stage classification:** No blocking user action.

### Stage 4 — Contain observer failures and make settings atomic

**Type:** Contract hardening + persistence implementation + tests  
**Status:** Completed 2026-07-23  
**Goal:** Preserve truthful post-commit results and complete UI-settings files.

**Steps:**

1. Isolate `PublicationWarning` subscribers individually; no subscriber exception may escape `PublishAsync` or prevent later subscribers from receiving the warning.
2. Add tests with one throwing and one recording subscriber.
3. Replace direct settings writes with same-directory temporary write plus atomic overwrite and guaranteed cleanup.
4. Add tests for successful replacement and failed serialization/write paths preserving the prior valid file where a deterministic seam is practical.
5. Reuse a small helper only if it clarifies ownership without crossing Presentation/WPF configuration boundaries.

**Verification:** focused snapshot/settings tests; solution build.  
**Rollback point:** changes are independent per class.  
**Stop criteria:** settings replacement cannot preserve existing platform behavior without a new dependency.  
**Documentation impact:** architecture/quality notes for atomic settings and warning containment.  
**Automatic continuation:** Yes after verification passes.  
**End-of-stage classification:** No blocking user action.

### Stage 5 — Remove dead migration test code

**Type:** Cleanup + script verification  
**Status:** Completed 2026-07-23  
**Goal:** Leave only executable quarantine assertions in the superseded migration test.

**Steps:**

1. Delete everything after the active success message/return and remove the now-unnecessary return.
2. Keep comments explaining why Apply/Rollback are deliberately disabled.
3. Run the script and ensure both retired modes still fail closed.

**Verification:** `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Test-AudioFolderNamingMigration.ps1`.  
**Rollback point:** restore the historical fixture from Git.  
**Stop criteria:** any removed assertion still protects an executable current path.  
**Documentation impact:** none.  
**Automatic continuation:** Yes after verification passes.  
**End-of-stage classification:** No blocking user action.

### Stage 6 — Cross-cutting review, documentation, and complete verification

**Type:** Review + documentation + verification  
**Status:** Completed 2026-07-23  
**Goal:** Confirm the fixes remain scoped, preserve architecture, and leave authoritative documentation current.

**Steps:**

1. Review the complete diff for transaction lifetime/retry behavior, cancellation ownership/disposal, MVVM boundaries, observer containment, and atomic-file guarantees.
2. Update architecture/decisions/progress/handoff and human documentation only where durable behavior changed; retain the accepted plaintext credential decision and rationale.
3. Run `git diff --check`.
4. Run the required solution build and complete non-UI suite.
5. Run the EF pending-model check to prove no schema drift.
6. Notify the owner and wait for confirmation before any FlaUI/performance execution. Run only the smallest useful desktop-controlling set if the changes affect covered UI behavior; otherwise record why UI automation is unnecessary.
7. Inspect and stop only build/test-created leftover processes.
8. Update the completion log and move the plan to `completed/` after automated gates pass. Manual acceptance remains mandatory post-completion.

**Verification commands:**

```powershell
dotnet build Cadenza.slnx /nodeReuse:false -p:UseSharedCompilation=false
dotnet test Cadenza.Tests\Cadenza.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false
dotnet-ef migrations has-pending-model-changes --context CadenzaDbContext --project Infrastructure\Cadenza.Infrastructure.csproj --startup-project Cadenza.csproj --no-build
```

**Rollback point:** each preceding stage remains independently revertible.  
**Stop criteria:** failed required verification, architecture drift, unresolved persistence/cancellation race, or unavailable required UI permission.  
**Documentation impact:** complete.  
**Automatic continuation:** Stop before desktop-controlling tests until the owner confirms the workstation UI is free.  
**End-of-stage classification:** User action required only if UI automation is determined necessary.

## Decision Points And Open Questions

No blocking product or architecture decision is currently open.

Resolved decisions:

1. **SQL Authentication password storage:** retain the existing per-user plaintext connection string. This follows the owner's single-workstation threat model and existing durable decision. No alternative found meets the condition of being safer with zero installation, usage, recovery, or maintenance cost.
2. **Backup isolation:** use an explicit read-only `Serializable` transaction by default because it requires no database configuration change. Stop if focused integration testing disproves its operational suitability.
3. **UI automation:** decide after implementation whether the existing FlaUI suite covers any changed surface. Owner confirmation remains mandatory before execution.

## Verification Strategy

- Add deterministic characterization/regression tests before or with each fix.
- Use disposable SQL databases and temporary settings directories only; never touch the production catalog or live `F:` audio roots.
- Build after every stage and run the full non-UI suite after the central row-loading stage and final stage.
- Validate backup consistency with real EF/SQL transaction behavior, not source assertions.
- Validate request races using controllable task completions so completion order is deterministic.
- Verify atomic settings through real temporary files.
- Preserve all existing 408 non-UI behaviors unless intentionally supplemented.
- Run desktop-controlling tests only after explicit workstation availability confirmation.

## Final User Test Instructions

### Prerequisites

- Run the completed build against the normal workstation only after automated verification passes.
- Do not perform a folder rename/conversion during the backup test.
- Keep one existing valid UI layout/state as a baseline.

### Tests

1. Export a native backup while browsing or refreshing a Folder Tree tab. Expected: export succeeds, and the resulting JSON can be selected for import preview without an invalid filepath/document error.
2. Rapidly switch editor selections between tracks in different genres and change Genre while lookup suggestions are loading. Expected: composer/conductor/orchestra suggestions always correspond to the currently displayed genre; no older values reappear later.
3. Rapidly switch ordinary views and type/replace search text. Expected: the newest view/search begins promptly, only its rows/status appear, and no cancellation error is shown.
4. Cause a harmless snapshot refresh warning in a test environment if practical. Expected: the saved/imported mutation remains reported as durable success with a refresh warning, never as a persistence failure.
5. Change text size, selected view, window placement, and one column width; close and reopen. Expected: all settings persist exactly as before.
6. Optionally inspect `%APPDATA%\visualtech.dk\Cadenza` after settings changes. Expected: complete valid `ui-state.json` and `column-widths.json`, with no abandoned temporary files.

### Expected failure/safety behavior

- Canceling or superseding lookup/row work produces no user-facing error and cannot publish stale state.
- A failed settings write preserves the preceding complete settings file.
- Backup export never changes SQL data or filesystem files.
- The legacy Apply/Rollback migration modes remain permanently disabled.

### Cleanup/reset

- Delete only disposable backup files created for acceptance.
- No database, filesystem, or settings reset should be required.

Post-completion user testing is recorded in the [completion log](#completion-log).

## Completion Log

- 2026-07-23: Plan created from the complete-solution code review and owner decisions. Six findings are accepted for implementation. The SQL credential finding remains an explicitly accepted non-goal because no safer alternative satisfies the zero-additional-burden condition. No blocking decision remains before Stage 1.
- 2026-07-23: Stage 1 completed. Backup document construction now runs inside the existing fresh-context retry executor and one serializable read transaction, so all catalog and audio-location queries observe one SQL state without changing backup format 6. Added an interceptor-backed LocalDB regression test proving every export reader command participates in the serializable transaction and the document remains deserializable. Focused backup tests passed 32/32; solution build passed with zero warnings/errors. No blocking user action; Stage 2 may continue automatically.
- 2026-07-23: Stage 2 completed. Editor lookup loads now have request-owned cancellation plus a monotonic generation check; opening another state, changing Genre, or closing the editor cancels the preceding request, and only the current open editor may publish or clear suggestions. Added deterministic tests for an older success and an older failure completing after the current request. Focused editor tests passed 34/34; solution build passed with zero warnings/errors. No blocking user action; Stage 3 may continue automatically.
- 2026-07-23: Stage 3 completed. `LibraryRowsLoadRequest` now carries a request-owned token; `LibraryBrowserViewModel` cancels active work on view/search/reload supersession; and `LibraryRowsLoader` passes cancellation through preview, streaming enumeration, projection waits, render yields, publication, and cache boundaries. The shared catalog preload remains independently owned and is not canceled merely because one view stops waiting. Added deterministic tests proving preview cancellation publishes no rows and a view switch cancels the old request, suppresses cancellation errors, and completes the newest view. Focused projection/search tests passed 31/31; complete non-UI suite passed 413/413; solution build passed with zero warnings/errors. No blocking user action; Stage 4 may continue automatically.
- 2026-07-23: Stage 4 completed. Snapshot warning subscribers are now invoked independently, so one observer cannot escape `PublishAsync` or prevent later observers from seeing the warning. UI-state and column-width JSON now use a sibling temporary file followed by atomic replacement with cleanup, matching the repository's established configuration-write pattern. Added regression tests for throwing warning observers and locked-target replacement preserving the previous complete settings file. Focused snapshot/settings tests passed 11/11; solution build passed with zero warnings/errors. No blocking user action; Stage 5 may continue automatically.
- 2026-07-23: Stage 5 completed. Removed the 208 lines of historical fixture code that followed the script's unconditional return, while retaining the active assertions that both superseded Apply and Rollback modes fail closed. The quarantine script passed. No blocking user action; Stage 6 may continue automatically through all non-desktop gates.
- 2026-07-23: Stage 6 non-desktop gates completed. Cross-cutting review found and closed one `CancellationTokenSource` disposal race in editor lookup supersession. Durable architecture, decision, quality, user-guide, progress, and handoff documentation now describe the implemented guarantees. `git diff --check` is clean apart from repository line-ending notices; solution build passed with zero warnings/errors; the complete non-UI suite passed 415/415; EF reports no pending model changes; and no build/test-created process remains. Full Phase 2 FlaUI is required because central browse/search load ownership changed, so completion is paused pending owner confirmation that the workstation UI is free.
- 2026-07-23: Stage 6 completed after owner workstation availability confirmation. The first full Phase 2 run passed 39/40 and exposed an automation synchronization race: the empty-result navigation test treated removal of old rows as completion, then invoked the correctly disabled Editor command while the search busy gate was still active. The case passed immediately in isolation; the test now waits for command enablement, and the following complete Phase 2 run passed 40/40 in 2 minutes 29 seconds. No test-created process remained. All plan stages and automated gates are complete; post-completion owner acceptance remains mandatory.
- 2026-11-25. Ruben confirmed that the post-completion user testing had been performed.
