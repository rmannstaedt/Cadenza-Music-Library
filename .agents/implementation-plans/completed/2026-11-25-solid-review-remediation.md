# SOLID review remediation

**Status** Completed
**Created** 2026-11-25
**Last updated** 2026-11-25
**Context** Cadenza code-comment review at baseline `0735413`. Ruben requested the plan and authorized its stage-by-stage execution.

## Goal and scope

Resolve all four findings from the comment review. Give read-only workflows a catalog read contract, isolate the rules that turn SQL evidence into repair issues, separate Folder Tree track resolution from the editor window lifecycle, and let the desktop test fixture deliver the reverse plan it advertises.

The scope is these four seams and their verification and ownership documentation. Keep the existing SQL schema, backup format 7, startup query and selection contracts, repair wording and ordering, and production rename and recovery checks. The intentional behavior change is a working synthetic reverse preview for completed operations in desktop test mode.

## Reference points

- `AGENTS.md`, `docs/PROJECT_GUIDE.md`, `docs/business-rules.md`, `docs/ui-behaviour.md`, and `docs/quality-requirements.md`.
- Architecture, coding, and UI mechanics standards in `.agents/standards/`.
- `refactor-planning` for the ownership changes, `implementation-plan` for the fixture behavior and staged verification format, and `plan-runner` for execution. Final review applies `code-review` and `documentation-refresh`.
- The checkout was clean at preflight. The active plan directory was empty.

## Current behavior and desired ownership

| Finding | Current responsibility | Target responsibility |
| --- | --- | --- |
| Catalog interface segregation | Browse queries, managed notes, and startup emptiness checks take `IDiscRepository`, which also exposes catalog writes. | Application owns `IDiscReader` for aggregate reads and the emptiness check. `IDiscRepository` retains the mutation and write-preflight surface and inherits the read contract for edit workflows that need both. The host binds both contracts to its one SQL repository. |
| Repair diagnostics inside persistence | `AudioFileLocationRepository` prepares current metadata issues and pending-move messages within the snapshot transaction. Persisted restore evidence also gets compared there. | Infrastructure captures coherent rows and portable metadata evidence, then resolves persisted representations. Application projects catalog metadata and pending-move diagnostics from detached inputs after commit. Presentation continues to route the resulting issues to Folder Tree and the application error box. |
| Folder Tree editor target selection | The main shell selects tracks, chooses the ambiguous-file fallback, resolves unsaved changes, and opens or activates the editor. | A pure Presentation resolver chooses the catalog track and status from the selected row and its current snapshot. The shell owns command gating, prompts, and editor activation. |
| Desktop rename fixture substitution | A simulated completion makes Reverse available. The fixture throws when asked to produce the preview. | The test composition remembers which approved entries it completed and produces the inverse preview for the same operation identity. |

## Assumptions, risks, and decisions

- The user authorized these internal contract changes and the test fixture fix. Current source and existing tests specify the operational behavior. There are no open decisions at preflight.
- Stage 2 is the highest-risk change. Keep the shared SQL filepath lock and serializable transaction around every evidence read. Keep the existing candidate query shapes, stable ordering, and de-duplication. SQL queries stay within the single retry attempt. Field comparison and message construction use the captured data after the transaction closes.
- Repair issues retain their disc and track IDs, genre, optional physical evidence, and relative ordering. Persisted restore evidence remains current only when the associated catalog row and replacement field value still match. Verified destination evidence still controls genre view routing.
- Editor resolution uses the internal disc ID and, for physical files, the observed catalog number. Preserve exact repair-track lookup, unique filename matching, catalog-order fallback, silent skips for ineligible rows, and the timing of feedback. The dirty-editor decision and editor activation stay within the existing guarded transition.
- The UI fixture's history is per test host. Production paths continue to use the journaled executor. The fixture must report an unknown operation or invalid approval truthfully.
- Each stage is an independent review and rollback point. Revert only that stage's code and tests if its contract or regression gate fails. Stage 2 can be rolled back without a migration or any data conversion. Resolve recoverable implementation or test issues within the current stage before proceeding. Any material departure affecting a production contract or user behavior is a decision gate.

## Stages

### 1. Segregate catalog reads

- [x] Implementation and focused verification.

Introduce `IDiscReader` in Application and move the existing aggregate reads and emptiness check with their signatures and comments. Update `CadenzaQueryService`, `ManagedNotesService`, and `CadenzaInitializer` to use it. Update `CadenzaHostFactory` so the two contracts share a single SQL repository registration. Keep query, notes and startup smoke coverage. Make the managed-notes fixture implement the read contract and assert shared service identity in composition tests.

Run `CadenzaHostCompositionTests`, `CadenzaInitializerTests`, `ManagedNotesTests`, and `Phase1BProjectionSearchTests`. Review any dependent integration tests for assumptions about DI or write access. Advance on green focused tests.

### 2. Project catalog repairs after the SQL snapshot read

- [x] Implementation and focused verification.

Capture detached catalog track rows, disc metadata candidates, pending genre-move rows, and original restore evidence with the exact related catalog records during `AudioFileLocationRepository`'s snapshot read. Retain typed genre and ordering keys in the same track rows used to build the snapshot. After commit, reconstitute pending move evidence and evaluate the original restore values from the captured data. Move catalog metadata and pending-move message projection to a pure Application component and share disc metadata rules with native restore preparation. Keep backup serialization and original-value checks in Infrastructure. Preserve the snapshot contract and presentation alert routing.

Run the focused Application projector coverage and the SQL snapshot consistency, genre-move, backup/restore, and Folder Tree presentation suites. Check current metadata issues, per-track destination issues, refresh-to-verify fallback, and the lifecycle from restored evidence to corrected catalog fields. Verify rollback and cancellation preserve previous snapshot behavior. Advance only when the four evidence sources still derive from the same SQL state.

### 3. Separate Folder Tree target selection from editor transitions

- [x] Implementation and focused verification.

Extract a pure Presentation resolver that accepts the selected row and captured catalog tracks. It returns the target identity and diagnostic needed by the shell. Keep lifecycle gating and the unsaved-change prompt in `MainWindowViewModel`. Preserve exact repair IDs, same-disc matching, physical occurrence validation, and the ordinal catalog fallback by track number then ID. Pin stale repair, unlinked row, unique/ambiguous filename, and missing or renumbered disc cases directly. Exercise the existing dirty-editor Cancel and Discard scenarios and the catalog-only repair route. Keep the docked and detached pane command connections and their Enter and double-click routes.

Run `FolderTreeEditorTargetResolverTests`, `EditorSelectionChangeRuleTests`, `FolderTreePresentationTests`, and `FolderTreeWpfMechanicsTests`. The editor lifecycle tests need an active Folder Tree projection before exercising row selection. Advance when both resolution and the user transition are verified.

### 4. Make the desktop rename fixture reversible

- [x] Implementation and focused verification.

Record only the accepted approved entries for each synthetic operation. Construct a reverse preview from those completed entries, invert the mode and path details, and link the preview to its original operation. Keep stable inventory and catalog identities. Confirm the operation identity can be found, the approval is eligible, and cancellation is honored. Exercise the actual test-host service through preview, successful forward execution, Reverse availability, a separate reversed preview, and optional simulated reverse execution. Include an unapproved or blocked entry in fixture coverage and check that an unknown operation is rejected.

Run `AudioFolderTransformationPreviewViewModelTests`, `AudioFolderTransformationExecutionServiceTests`, and `CadenzaHostCompositionTests`. Production execution and UI wiring are reviewed through their existing test coverage. Advance when the command lifecycle verifies the real fixture and its operation identity.

### 5. Review, document, and complete

- [x] Verification and documentation.

Review the four seams against dependency direction, transaction ownership, and MVVM responsibilities. Refresh the relevant Application, persistence, and Folder Tree ownership notes in the project guide and agent architecture context. Reconcile the final tests and examples with the code and move this plan to `.agents/implementation-plans/completed/`.

Run `dotnet build "Cadenza Music Library.slnx" /nodeReuse:false -p:UseSharedCompilation=false` and the complete non-desktop suite. Check for leftover build and test processes and verify the diff. The required automation uses isolated SQL and windowless view-model tests. Foreground FlaUI tests require a separate free-desktop confirmation from Ruben.

## Verification commands

Focused stages use `dotnet test testsCadenza.TestsCadenza.Tests.csproj --filter "FullyQualifiedName~FirstTestClass|FullyQualifiedName~SecondTestClass" /nodeReuse:false -p:UseSharedCompilation=false` with the listed class names. The complete suite uses this filter.

```powershell
dotnet test tests\Cadenza.Tests\Cadenza.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false
```

## Final User Test Instructions

Use the current Debug build from this checkout. From the repository root, open a separate PowerShell session and launch the desktop test fixture. It supplies its catalog, settings, and rename results in memory.

```powershell
$previousCadenzaTestMode = [Environment]::GetEnvironmentVariable('CADENZA_UI_TEST_MODE')
[Environment]::SetEnvironmentVariable('CADENZA_UI_TEST_MODE', '1')
try {
    Start-Process -FilePath '.\src\Cadenza\bin\Debug\net11.0-windows\Cadenza.exe' -Wait
}
finally {
    [Environment]::SetEnvironmentVariable('CADENZA_UI_TEST_MODE', $previousCadenzaTestMode)
}
```

1. Select PRIME, then **Neoclassical > folder tree > FILES**. Click **01 - Concerto for Orchestra.flac** and press Enter. Confirm Edit Music opens **Concerto for Orchestra**. Edit its title temporarily, then double-click **01 - Symphony No. 5.flac**. Choose **Cancel** and confirm the first draft remains. Repeat the double-click and choose **No** to discard the temporary change. Confirm Edit Music now opens **Symphony No. 5**, then close the editor.
2. Select **01 - Concerto for Orchestra.flac** again and choose **Convert selected to leading dddd format...**. The preview should show **Bela Bartok #0005** as the source and **0005 Bela Bartok** as the target. Select **Perform rename**, then **Preview reverse...**. The second preview should show the same one completed folder with those paths exchanged. Close both previews and the fixture window. The PowerShell session restores its previous test-mode setting.
3. Run the focused verification below for the read-side repair details and the simulated rename workflow. Check for a passing result. Its SQL databases and paths are test-owned and cleaned up by the fixtures.

```powershell
dotnet test tests\Cadenza.Tests\Cadenza.Tests.csproj --filter "FullyQualifiedName~CatalogRepairIssueProjectorTests|FullyQualifiedName~AudioLocationSnapshotConsistencyTests|FullyQualifiedName~AudioFolderMoveWorkflowTests|FullyQualifiedName~CadenzaBackupServiceTests|FullyQualifiedName~AudioFolderTransformationPreviewViewModelTests" /nodeReuse:false -p:UseSharedCompilation=false
```

Post-completion user test: mandatory.

## Completion log

- 2026-11-25. Plan created against clean baseline `0735413`. Stage 1 is next. No blocking user action.
- 2026-11-25. Stage 1 complete. Added `IDiscReader`, narrowed `CadenzaQueryService`, `ManagedNotesService` and `CadenzaInitializer`, and aliased the interactive repository in `CadenzaHostFactory`. `ManagedNotesTests` and `Phase1BProjectionSearchTests` now use read-only fixtures. The composition test checks a shared interactive instance and the existing isolated replacement host. Narrowed the initial replacement-host assertion to match its existing dependency graph after the first verification run. The four focused test classes passed all 101 cases with the planned `dotnet test` filter. Stage 2 is next. No blocking user action.
- 2026-11-25. Stage 2 complete. `AudioFileLocationRepository` captures catalog fields, restore records and related rows, and pending genre moves under its existing serializable transaction and shared lock. `CatalogSnapshotTrack` carries the same typed catalog fields into browsing and `CatalogRepairIssueProjector`. After commit, Infrastructure projects portable restore evidence and current placement, then Application projects repair diagnostics. `CadenzaRestoreEvidenceProjection` now consumes detached records. The native restore planner shares the Application disc issues. Added `CatalogRepairIssueProjectorTests` for message order, de-duplication, identity, and the refresh fallback. Extended `CadenzaBackupServiceTests` to repair a restored track and observe the correct issue retirement while unsafe path evidence persists. The planned focused classes plus `AudioFileLocationRepositoryTests` passed all 159 tests using `dotnet test`. Existing snapshot tests confirmed the SQL lock, cancellation, and whole-attempt retry paths. Stage 3 is next. No blocking user action.
- 2026-11-25. Stage 3 complete. `FolderTreeEditorTargetResolver` now selects a physical file or repair row target and its existing diagnostic from one set of captured catalog tracks. `MainWindowViewModel` retains the command guard, existing-record activation, unsaved-draft decision, and awaited editor load. `FolderTreeEditorTargetResolverTests` covers seven unique, ambiguous, renumbered, stale-repair, disc-only, and ineligible targets. The four planned focused test classes passed all 88 cases, including dirty-editor Cancel and Discard and catalog-only repair editing. Stage 4 is next. No blocking user action.
- 2026-11-25. Stage 4 complete. `UiTestAudioFolderTransformationExecutionService` now stores completed approvals by operation and builds a reverse preview with inverse naming, paths, path lengths, and original-operation linkage. Moved the existing approval validation and execution ordering into `AudioFolderTransformationPlan` so production and the fixture share it. `AudioFolderTransformationPreviewViewModelTests` now drives the actual fixture through forward execution, opening a separate inverse preview, and executing it in memory. It also verifies blocked and unapproved entries, unknown operations, and cancellation. Composition tests verify test and production role bindings. All 29 planned focused tests passed. Stage 5 is next. No blocking user action.
- 2026-11-25. Stage 5 complete. Reviewed dependency direction, the SQL read transaction and post-commit projection, editor resolution and activation, and production and fixture rename composition. Updated `docs/PROJECT_GUIDE.md` and the agent architecture notes. The solution build had zero warnings or errors. All 916 tests in the complete non-desktop suite passed, including the compiled architecture guards and disposable SQL suites. `git diff --check` passed and the process check found no build, test, or Cadenza processes. The desktop fixture walkthrough is the post-completion user test. No blocking user action.
- 2026-11-25. Ruben confirmed that the post-completion user tests passed and requested the Cadenza 2.5.3 installer.
