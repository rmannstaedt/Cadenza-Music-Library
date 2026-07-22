# Architecture Remediation After MusicLibrary 2.1.4

**Status:** Completed
**Created:** 2026-07-22
**Last updated:** 2026-07-22 — Stage 7 completed
**Owner/context:** Whole-codebase architecture-review follow-up requested by the project owner

## Goal

Correct the six findings from the 2026-07-22 architecture review without changing the catalog model or accepted MusicLibrary behavior:

1. make MusicLibrary explicitly single-instance so filesystem rename execution and recovery cannot race across processes;
2. make audio storage paths one workstation-local configuration set while keeping logical genre/root identities stable;
3. separate durable SQL success from fallible in-memory audio-location snapshot publication;
4. reduce Presentation composition and responsibility concentration through small cohesive factories/collaborators;
5. consolidate stable ordinary/Folder Tree DataGrid mechanics in a narrow shared base class while preserving view-specific behavior;
6. remove source-spelling tests that no longer provide meaningful assurance and add direct architecture-boundary protection.

## Related Context, Standards, And Skills

- `AGENTS.md`
- `README.md`
- `.agents/context/architecture.md`
- `.agents/context/decisions.md`
- `.agents/context/progress.md`
- `.agents/context/HANDOFF.md`
- `.agents/standards/architecture-principles.md`
- `.agents/standards/coding-standards.md`
- `.agents/standards/ui-mechanics.md`
- `docs/PROJECT_GUIDE.md`
- `docs/business-rules.md`
- `docs/ui-behaviour.md`
- `docs/quality-requirements.md`
- `.agents/skills/architecture-review/SKILL.md`
- `.agents/skills/implementation-plan/SKILL.md`
- `.agents/skills/refactor-planning/SKILL.md`
- `.agents/skills/plan-runner/SKILL.md`
- follow-on `code-review`, `ui-review`, `architecture-review`, and `documentation-refresh`

## Confirmed Owner Decisions

- MusicLibrary must prevent a second simultaneous application instance.
- Audio storage roots are workstation-specific.
- MusicLibrary supports exactly one workstation configuration set; it will not model multiple named workstation profiles.
- Backup import must never replace the current workstation's audio-root configuration.
- Durable SQL mutation success and snapshot-refresh failure must be reported as distinct outcomes.
- Presentation responsibility concentration should be reduced through a planned behavior-preserving refactor.
- Common ordinary/Folder Tree grid mechanics should use a base class unless evidence proves inheritance would create false coupling.
- Tests should be retained only when they protect behavior, durable structure, accessibility, safety, or architecture that matters in the present solution.

## Refactor Verdict

Refactoring is justified for the Presentation and grid findings. The work reduces demonstrated regression risk and makes current responsibilities explicit; it is not cosmetic cleanup.

The selected grid design is a narrow generic/template-method base class. It owns only stable `DataGrid` mechanics shared by both views: visual-tree lookup, `ScrollViewer` and header geometry, positioning generations, realized-row top alignment, selected-index/page-size helpers, and focus/current-cell primitives. Derived managers retain their distinct selection, range-selection, grouping, stable-alignment retry, and context rules.

### Alternatives considered

1. **Composition via `DataGridViewportNavigator`** — strongest alternative and easier to vary independently. Not selected because the project owner prefers a base class and the shared mechanics form a stable WPF `DataGrid`-manager relationship. Reconsider if the base requires view-type conditionals or more than a few abstract hooks.
2. **One unified grid manager** — rejected because catalog range selection and Folder Tree nested grouping/stable alignment are genuinely different.
3. **Broad abstract workspace/view-model hierarchy** — rejected. Presentation extraction will use factories and cohesive collaborators, not inheritance.

## Non-Goals

- Do not change `Disc.Id`, `Disc.DiscIndex`, `Track.DiscId`, or physical-file ownership rules.
- Do not infer a physical FLAC-to-catalog-track relationship.
- Do not change folder rename formats, planning evidence, mutation ordering, collision rules, recovery, reversal, or journaling semantics except to make serialization truly process-wide through single-instance enforcement.
- Do not add multiple workstation profiles, root presets, roaming synchronization, or machine switching.
- Do not make opening a view/editor perform filesystem verification.
- Do not change view/category persisted keys or column-width keys.
- Do not rewrite all ViewModels or introduce a generic workspace framework.
- Do not remove useful XAML contract/accessibility tests merely because they inspect XAML.
- Do not touch live audio folders during automated verification.

## Assumptions

- A second normal/CLI MusicLibrary process should be refused before host/database initialization. UI-test mode uses an isolated test mutex identity so the installed application does not block automation.
- Workstation configuration is stored beneath the existing per-user `%AppData%\visualtech.dk\MusicLibrary` configuration location. This is the one supported configuration for that Windows workstation/user; no roaming or profile selector is added.
- Three configurable physical base paths are sufficient: MUSIC/curated, MUSIC - LESS GOOD/secondary, and CD-RIP/staging. Genre folder names and stable root keys remain logical application policy.
- SQL `AudioStorageRoots` remains the operational projection used by scans and retained observations. Startup synchronizes it from workstation configuration by stable root key.
- Version 6 and older backups remain accepted. Version 6 root metadata remains readable for compatibility, but physical path/display/role/preference values from a backup are not applied to workstation configuration or local `AudioStorageRoots`.
- Location observations from a version 6 backup may still be imported by stable logical root key and are marked unverified/stale according to existing rules.
- No backup schema-version bump is required unless implementation proves the compatibility model cannot be expressed safely. Discovering that condition is a blocking durable-format decision.

## Current Problems

### H1 — process-local rename serialization

`AudioFolderTransformationExecutionService` uses an instance `SemaphoreSlim`. A second process can inspect or recover an operation that another process is actively executing.

### M1 — physical paths embedded in Application policy

`AudioGenreStorageCatalog` combines stable logical scope/root definitions with `F:` paths, and EF seed data derives directly from it. Backup import currently upserts physical root configuration from backup payloads.

### M2 — post-commit snapshot refresh can turn success into apparent failure

`DiscRepository` and `MusicLibraryBackupService` refresh the shared snapshot after SQL commit. A refresh exception/cancellation can escape after durable success.

### M3 — Presentation composition/responsibility concentration

`MainWindowViewModel` constructs all Folder Tree workspaces and the editor. The editor retains lookup/suggestion coordination alongside editing workflow. One broad settings-action facade groups unrelated backup, database, help, and update behaviors.

### M4 — duplicated WPF grid mechanics

`LibraryRowsGridViewManager` and `FolderTreeRowsGridViewManager` independently implement visual-tree traversal, viewport geometry, positioning generations, row alignment, selected-index/page sizing, and focus/current-cell mechanics.

### L1 — tests coupled to source spelling

Several WPF tests parse C# source and assert literal private-method statements/order. They inhibit safe refactoring and do not directly prove behavior. Layer dependency rules currently lack automated protection.

## Desired End State

- Only one production MusicLibrary process can exist per interactive Windows session/workstation; a second launch explains that MusicLibrary is already running and exits before host/database/filesystem initialization.
- Logical root identities remain compiled, stable policy; physical base paths are one editable workstation-local configuration set.
- Startup validates and synchronizes configured roots into SQL without deleting observations or creating filesystem folders.
- Backup replacement/incremental import never changes workstation root configuration.
- Persistence repositories finish at the durable transaction boundary. Application/use-case coordination performs snapshot publication afterward and represents publication failure as a nonfatal, explicit post-commit warning.
- `MainWindowViewModel` coordinates prepared collaborators/factories rather than constructing large workspaces or depending on one broad settings facade.
- Editor lookup/suggestion behavior is owned by one Presentation collaborator while bindings and user behavior remain unchanged.
- Both grid managers inherit only stable mechanical behavior from one base; view-specific behavior remains local.
- Meaningful behavioral, XAML contract, persistence, safety, and architecture tests remain; brittle implementation-spelling assertions are removed or replaced.

## Behavior-Preserving Boundary

The following must remain unchanged unless explicitly listed as an intentional change:

- catalog data, identity, editing, import conflict rules, backup compatibility, and SQL schema contents other than root synchronization semantics;
- explicit scan behavior and no filesystem verification on view/editor open;
- Folder Tree grouping, category positioning, keyboard navigation, typed jump, tab behavior, detach/reattach, transformations, notes, Play, and Open folder;
- ordinary catalog grid selection, range selection, keyboard navigation, typed jump, scrolling, column rebuilding, and persisted widths;
- folder transformation plan evidence, fail-fast mutation, target verification, journal recovery, and reversal;
- existing AutomationIds, shortcut keys, visible labels, and view/category persistence keys;
- native backup versions 1–6 remain accepted;
- UI-test mode remains isolated from live SQL and live audio folders.

Intentional changes:

- second simultaneous launch is refused;
- physical root paths come from workstation configuration rather than Application constants/backup imports;
- a committed catalog/import operation remains successful when only snapshot publication fails, with a distinct warning;
- internal Presentation/WPF structure and test implementation may change without changing visible behavior.

## Affected Areas

- WPF root: `App.xaml.cs`, new single-instance gate, settings actions/dialog/configuration writer, DI composition, grid managers/base.
- Application: logical audio-root catalog/options/contracts/startup synchronization, editing orchestration, snapshot post-commit result/warning model.
- Infrastructure: root synchronization persistence, backup root-resolution semantics, pure repositories, snapshot implementation.
- Presentation: `MainWindowViewModel`, editor and Folder Tree factories/collaborators, split action contracts, warning presentation.
- Tests: startup/single-instance, root configuration and backup compatibility, post-commit failure scenarios, Presentation characterization, grid behavior, architecture boundaries, WPF/XAML mechanics.
- Documentation: architecture, decisions, business rules, project guide, UI behavior, quality requirements, progress, handoff, README/user guide if settings behavior is user-visible.
- Durable state: `AudioStorageRoots` values are synchronized; no destructive migration is planned. Backup v6 remains readable but ceases to be authoritative for physical root settings.

## Risks And Mitigations

- **Highest risk: root synchronization and backup replacement.** A bad mapping could orphan observations or point them at the wrong folder. Mitigation: stable root-key mapping, transactionally update root metadata only, never delete observations, never access/create configured directories, and add integration coverage for v5/v6 replacement and incremental import.
- **Startup lock accidentally blocks UI automation/development.** Mitigation: isolate UI-test mutex identity; acquire before building the host; unit-test two gates with a unique name; manually verify installed second-launch behavior.
- **Post-commit warning accidentally hides a real persistence failure.** Mitigation: only enter nonfatal handling after the transaction/repository call has completed; persistence exceptions continue to propagate unchanged.
- **Presentation refactor changes command state or editor selection behavior.** Mitigation: characterization tests before extraction and focused existing test filters after each extraction.
- **Grid base class creates false coupling.** Mitigation: stop if derived-type conditionals, downcasts, or view-mode flags enter the base; use the composition alternative instead and record the deviation.
- **Deleting source-text tests removes useful protection.** Mitigation: classify every test first, retain XAML/accessibility contracts, replace safety/navigation assertions with behavioral tests, and compare covered scenarios rather than raw test count.

## Staged Implementation Plan

### Stage 1 — Enforce one application instance

**Type:** Implementation + safety verification

**Status:** Completed 2026-07-22

**Goal:** Prevent cross-process rename/recovery races before host initialization.

**Affected files/classes:** `App.xaml.cs`, new WPF-root single-instance gate, root assembly internals/test registration, startup tests.

**Steps:**

1. Add a disposable named-mutex gate owned by the WPF executable.
2. Acquire it before `BuildHost`; hold it for the application lifetime and release/dispose during exit.
3. Give UI-test mode an isolated mutex name. Normal, database-configuration, replacement, and verification modes share the production identity.
4. On a rejected second launch, show one concise informational message and shut down without constructing/starting the host.
5. Add direct tests for first/second acquisition and release/reacquisition; add a startup-structure/behavior seam only if WPF startup cannot be exercised directly.

**Must remain unchanged:** normal startup, database setup loop, CLI modes when no instance is running, UI-test composition.

**Verification:** focused gate/startup tests; normal build; non-UI suite.

**Rollback point:** remove the gate and restore eager host construction.

**Stop criteria:** any need to permit a second CLI process while the GUI is active is a new owner decision. Current approved default is to prohibit it.

**Documentation impact:** single-instance runtime topology and serialized-operation guarantee.

**Automatic continuation:** Yes after verification passes.

### Stage 2 — Make audio roots workstation-local and backup-independent

**Type:** Implementation + persistence/compatibility verification + small settings UI

**Status:** Completed 2026-07-22

**Goal:** Remove physical paths from logical Application policy and make one workstation configuration authoritative.

**Affected files/classes:** `AudioGenreStorageCatalog`, new options/configuration models and root materializer/synchronizer, `MusicLibraryInitializer`, `AudioFileLocationRepository` or a focused root repository, EF seed configuration/migration if required, `BackupAudioLocationImporter`, backup validator/service, user configuration writer/paths, wheel-menu settings action/dialog, DI, tests.

**Steps:**

1. Remove `RootPath` from logical `AudioGenreStorageRootDefinition`; retain stable key, genre folder, role, display name, preference, and pane order.
2. Define one workstation `AudioStorage` configuration section with curated, secondary, and staging base paths. Supply the current `F:` layout as default values at the WPF composition boundary, not in Application policy.
3. Materialize full genre root paths by combining the configured base path with each scope's folder name.
4. Add startup synchronization after migration and before recovery/catalog initialization. Update SQL roots by stable key in a transaction; preserve IDs, scan timestamps, retained folder/file observations, and enabled state; add missing fixed keys; do not delete unknown/legacy rows automatically.
5. Add a small `Audio storage folders...` workstation-settings dialog/action beneath the wheel menu. It edits the one three-path set, validates absolute/distinct paths, writes the existing per-workstation configuration file atomically, and clearly requires restart before use. It does not create or scan directories.
6. Change backup import to resolve observations against existing local roots by stable key. Backup root metadata may validate the payload but must not add/update physical local root configuration. Missing local logical keys block only the affected import with a truthful validation error.
7. Preserve v1–v6 acceptance and existing observation stale/unverified rules. Add regression tests proving a v6 backup with foreign paths cannot change local roots.

**Must remain unchanged:** stable root keys, pane order, genre folders, observations, explicit scans, no on-disk effects, v1–v6 catalog import.

**Verification:** options/materialization tests; SQL integration tests with disposable database; v5/v6 replacement and incremental import tests; settings writer validation tests; build and non-UI suite. FlaUI/manual dialog check occurs in Stage 7.

**Rollback point:** retain the existing SQL root rows and revert configuration materialization; no observation deletion occurs.

**Stop criteria:** if safely preserving v6 compatibility requires a schema-version change, stop for an explicit durable-format decision before changing `CurrentFormatVersion`.

**Documentation impact:** root ownership, backup semantics, startup sequence, Settings UI.

**Automatic continuation:** Yes if no backup-version decision is required and verification passes.

### Stage 3 — Separate durable commit from snapshot publication

**Type:** Implementation + contract verification

**Status:** Completed 2026-07-22 (broad LocalDB rerun deferred)

**Goal:** A failed snapshot refresh must never make a completed SQL mutation appear uncommitted.

**Affected files/classes:** `DiscRepository`, `MusicLibraryBackupService`, `MusicLibraryEditingService`, snapshot contracts/implementation, Presentation warning flow, WPF backup actions, tests/fakes.

**Steps:**

1. Remove `IAudioLocationSnapshot` from persistence repositories and `MusicLibraryBackupService`; their success boundary ends at durable completion.
2. Add an Application-owned post-commit snapshot publication coordinator/result that distinguishes success from failure without converting durable success into an exception.
3. Invoke it from `MusicLibraryEditingService` only after repository mutation completes. Expose a narrow nonfatal warning event/result that Presentation can display as “saved, but file-location display could not be refreshed.”
4. Invoke it from WPF backup replace/incremental-import actions after the backup service returns; display durable success plus a separate refresh warning when needed. CLI replacement may skip publication because the process exits.
5. Keep explicit scan reconciliation strict: scan commands still fail if their required snapshot publication fails.
6. Add tests for persistence failure, successful commit + successful refresh, successful commit + refresh exception, and cancellation after commit.

**Must remain unchanged:** transaction behavior, catalog results, scan strictness, snapshot no-filesystem-I/O rule.

**Verification:** focused repository/editing/backup tests; integration scenario; build and non-UI suite.

**Rollback point:** restore eager repository refresh calls; no schema change.

**Stop criteria:** if existing public editing result contracts cannot carry/display the warning without a broad UI contract change, update this plan with the smallest result-model alternative before proceeding.

**Documentation impact:** mutation success and UI warning semantics.

**Automatic continuation:** Yes after verification passes.

### Stage 4 — Refactor Presentation composition and responsibility clusters

**Type:** Behavior-preserving refactor

**Status:** Completed 2026-07-22

**Goal:** Make composition and independent UI responsibilities explicit without redesigning the UI.

**Affected files/classes:** `MainWindowViewModel`, `DiscEditorWorkspaceViewModel`, `FolderTreeWorkspaceViewModel`, narrow Presentation action contracts and WPF implementations, workspace factories/collaborators, DI registrations, Presentation tests.

**Steps:**

1. Add/confirm characterization tests for MainWindow command availability, editor selection/save/delete transitions, Folder Tree workspace creation/pane defaults, lookup suggestions, and settings commands.
2. Extract a `FolderTreeWorkspaceFactory` that owns construction of genre workspaces; inject the prepared dictionary/factory into `MainWindowViewModel`.
3. Extract a `DiscEditorWorkspaceFactory` plus a cohesive callback/interaction record so `MainWindowViewModel` no longer knows the editor constructor's technical dependency list.
4. Extract editor lookup/suggestion filtering and mutable suggestion state into one Presentation collaborator. Keep existing parent ViewModel binding properties as forwarding properties to avoid XAML churn.
5. Split the broad settings facade/concrete class into cohesive backup, database/workstation settings, help/about, and update-check action roles. Share only small stateless WPF helpers where useful.
6. Review `FolderTreeWorkspaceViewModel` after factory extraction. Extract only an obviously cohesive projection/action collaborator if it still owns unrelated construction policy; do not split by line count.
7. Update DI so the WPF root remains the only application composition root.

**Must remain unchanged:** commands, labels, keyboard shortcuts, editor dirty/selection rules, Folder Tree state/panes, dialogs, backup/update behavior.

**Verification:** focused Presentation tests after each extraction; build; non-UI suite.

**Rollback point:** each extraction is independently revertible; no persistence change.

**Stop criteria:** stop if an extraction creates circular DI, a service-locator dependency, or a generic workspace abstraction.

**Documentation impact:** architecture/component ownership and project guide.

**Automatic continuation:** Yes after verification passes.

### Stage 5 — Introduce the narrow shared grid-manager base

**Type:** Behavior-preserving WPF refactor

**Status:** Completed 2026-07-22

**Goal:** Store genuinely common ordinary/Folder Tree `DataGrid` mechanics once while preserving their different navigation/group rules.

**Affected files/classes:** new WPF-root base class; `LibraryRowsGridViewManager`; `FolderTreeRowsGridViewManager`; grid tests; possibly internal test seams.

**Steps:**

1. Characterize both managers' navigation targets, selection behavior, group-context placement, page sizing, focus, and cancellation/generation behavior.
2. Introduce `DataGridRowsViewManagerBase<TRow>` (final name may follow project terminology) with protected stable primitives only.
3. Move visual descendant lookup, grid/scroll/header access, positioning-generation management, selected-index/page-size helpers, realized-row top alignment, and common focus/current-cell behavior into the base.
4. Keep ordinary range selection, flat/grouped modes, horizontal scrolling, Folder Tree nested grouping, and stable alignment retries in their derived managers.
5. Reject inheritance and switch to the documented composition alternative if the base requires downcasts, view-mode conditionals, or knowledge of `LibraryViewRow`/`FolderTreeRowViewModel` fields beyond abstract hooks.
6. Preserve all public manager call sites where practical.

**Must remain unchanged:** every accepted keyboard, typed-jump, selection, scrolling, and category-positioning behavior; no four-second grace period or delayed focus workaround.

**Verification:** focused pure/mechanics tests; source no longer duplicates the selected primitives; build and non-UI suite; FlaUI in Stage 7.

**Rollback point:** delete base and restore copied methods from the immediately preceding stage commit/diff.

**Stop criteria:** any visible behavior change or failed WPF mechanics verification blocks continuation.

**Documentation impact:** UI mechanics ownership only; no user-visible docs unless behavior changes unexpectedly.

**Automatic continuation:** Yes after non-UI verification passes; desktop UI verification is consolidated in Stage 7.

### Stage 6 — Clean up and strengthen the test architecture

**Type:** Test cleanup + architecture enforcement

**Status:** Completed 2026-07-22

**Goal:** Retain tests that protect current behavior/contracts and remove tests tied only to private source spelling.

**Affected files/classes:** `WpfViewPaneMechanicsTests`, `FolderTreeWpfMechanicsTests`, related mechanics tests, new architecture-boundary tests, test helpers.

**Steps:**

1. Inventory every `File.ReadAllText`/private-method source assertion and classify it as: meaningful XAML/accessibility contract, replaceable behavior, redundant with FlaUI/unit coverage, or stale.
2. Retain meaningful XAML contract tests for bindings, AutomationIds, styles/resources, command surfaces, and durable UI layout rules.
3. Replace private C# statement/order assertions with direct tests of extracted policy/base behavior where practical.
4. Delete redundant/stale implementation-spelling assertions; do not preserve test count as a goal.
5. Add architecture tests against compiled assembly references: Domain references no other MusicLibrary layer; Application references only Domain; Infrastructure does not reference Presentation/WPF root; Presentation does not reference Infrastructure/WPF root.
6. Add a root-composition guard that WPF/EF/Windows concrete types do not migrate into inner projects, using assembly/project metadata rather than brittle broad source scans.

**Must remain unchanged:** behavioral coverage for previously accepted navigation, editor safety, transformations, backup/import, and UI accessibility.

**Verification:** run affected test classes before/after cleanup; full non-UI suite; inspect removed scenarios for replacement coverage.

**Rollback point:** restore individual tests whose behavior is not otherwise protected.

**Stop criteria:** a safety-critical behavior loses its only automated coverage.

**Documentation impact:** testing/verification notes if commands or suite composition changes.

**Automatic continuation:** Yes after verification passes.

### Stage 7 — Follow-on reviews, documentation, and full verification

**Type:** Review + documentation + verification

**Status:** Completed 2026-07-22

**Goal:** Prove the remediation did not introduce new drift and leave authoritative context current.

**Affected files:** all changed files plus architecture/decisions/progress/handoff/project/business/UI/quality docs.

**Steps:**

1. Run the repository `code-review` skill on the completed diff, emphasizing single-instance safety, root synchronization/import, post-commit truthfulness, and cancellation.
2. Run `ui-review` on the workstation settings dialog and grid behavior.
3. Run a focused follow-up `architecture-review` on dependency direction, composition ownership, base-class scope, and durable configuration boundaries.
4. Fix confirmed findings within scope and rerun focused verification.
5. Run `documentation-refresh` and update authoritative docs/context.
6. Run the required solution build and complete non-UI suite.
7. Warn the owner and wait for confirmation that the computer is free before running Phase 2 FlaUI and Phase 3 performance smoke tests. Then check and clean up only test-created processes.
8. Update the completion log and move this plan to `completed/` after automated verification. Manual acceptance remains mandatory post-completion rather than blocking further implementation.

**Must remain unchanged:** all behavior-preserving boundaries above.

**Verification commands:**

```powershell
dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false
dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false
dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName~Phase2WpfUiAutomationTests" /nodeReuse:false -p:UseSharedCompilation=false
dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false
```

**Rollback point:** each preceding stage remains separately revertible; documentation follows implemented truth.

**Stop criteria:** failed required verification, new architecture-review High/Critical finding, or unavailable desktop permission for FlaUI/performance tests.

**Documentation impact:** complete.

**Automatic continuation:** Stop before desktop-controlling tests until the owner confirms the computer is free.

## Decision Points And Open Questions

All architecture/product decisions required to begin are answered in this plan.

Potential future gates are conditional:

1. **Backup schema version:** recommended/default is no version bump; accept v1–v6 and treat v6 physical root metadata as non-authoritative. A version bump requires owner approval only if implementation proves this cannot be made safe.
2. **Grid reuse shape:** selected default is the narrow base class requested by the owner. Switch to composition without another owner decision only if the objective stop criteria demonstrate that inheritance would require false coupling; record the evidence and deviation in this plan.
3. **Desktop test availability:** owner confirmation is required immediately before FlaUI/performance execution because those tests control the real desktop.

## Verification Strategy

- Characterize before each structural move.
- Use focused unit/integration tests at each stage and the full non-UI suite after every meaningful cross-layer stage.
- Use disposable databases/temporary roots only; never scan or mutate live `F:` paths.
- Verify v5/v6 backup compatibility and foreign-root non-application explicitly.
- Verify second gate acquisition and release deterministically; manually verify a real second process at completion.
- Verify post-commit refresh failure with a faulting snapshot double and prove the catalog mutation remains durable.
- Run FlaUI/performance only after explicit desktop availability confirmation.
- Inspect for leftover test-created `dotnet`, `MusicLibrary`, `VBCSCompiler`, and MSBuild processes after broad runs.

## Final User Test Instructions

### Prerequisites

- Install/run the completed build against the normal MusicLibrary database.
- Pause FreeFileSync and do not begin a folder conversion during startup/single-instance testing.
- Keep a copy of the current workstation `appsettings.json` for easy settings rollback.

### Tests

1. Start MusicLibrary normally, then attempt to start it again. Expect one informational “already running” message; the original instance remains usable and no second main window appears.
2. Open the wheel menu and the audio-storage-folder settings. Confirm the three current base paths are shown. Cancel and confirm nothing changes.
3. Reopen settings, change one path to another existing disposable/test directory if desired, save, and restart. Expect the configured path to appear in the matching Folder Tree root label; no directory is created and no automatic scan occurs. Restore the original path afterward and restart.
4. Export a native backup. Temporarily edit only the backup's serialized physical root path to an obviously foreign path, then preview/import it on a safe test database if available. Expect local workstation root settings to remain unchanged. Do not perform this destructive replacement against the only production database.
5. Perform ordinary disc/track editing, delete preview/cancel, Folder Tree tab switching, Ctrl+L List files, keyboard navigation, typed jump, Play/Open folder, notes preview, and folder conversion preview. Expect behavior and category positioning to match 2.1.4.
6. With a selected Folder Tree row, verify Up/Down, Page Up/Page Down, Home/End, category-at-top positioning, and selection context in both ordinary and Folder Tree views.
7. Verify backup export, update check, Quick Reference, About, and database-selection menu entries remain available and behave as before.

### Expected failure/safety behavior

- A second application process is refused before database initialization.
- Invalid, duplicate, or relative root paths cannot be saved.
- Saving root settings never creates/scans/moves folders.
- Backup import never replaces workstation root paths.
- A simulated/real snapshot publication failure after a save/import reports that durable data succeeded but file-location display refresh failed; it must not say the catalog mutation was rolled back.
- Folder transformations remain blocked by the existing ready/blocked safety rules and never overwrite a target.

### Inspection and cleanup

- Workstation configuration: `%AppData%\visualtech.dk\MusicLibrary\appsettings.json`.
- SQL inspection: `AudioStorageRoots` should retain stable keys and IDs while paths reflect the current workstation configuration after restart.
- Restore any temporarily changed root and restart.
- Delete only disposable test directories/backups created for acceptance; do not delete live audio folders or SQL data.

Post-completion user test: mandatory.

## Completion Log

- 2026-07-22: Plan created from the in-depth architecture review and owner decisions. Refactor-planning selected small factories/collaborators for Presentation and a narrow shared grid-manager base with an explicit composition fallback. No blocking decision remains before Stage 1.
- 2026-07-22: Stage 1 completed. Added `SingleInstanceApplicationGate`, acquired the production/test-specific named mutex before host construction, refused a second launch before database/filesystem initialization, and held/released ownership for the WPF application lifetime. Added two direct acquisition/release tests. Focused tests passed 2/2; required solution build passed with zero warnings/errors; complete non-UI suite passed 401/401. Initial sandboxed restore failed because Windows NuGet signature credentials were unavailable, so the required verification was rerun successfully with approved elevated access. No blocking user action; Stage 2 may continue automatically.
- 2026-07-22: Stage 2 completed. Physical audio paths were removed from logical genre policy and materialized from one per-user/per-workstation three-path configuration. Startup now synchronizes SQL roots by stable key while retaining IDs, enabled state, scan timestamps, and observations. Added the wheel-menu audio-storage settings dialog with atomic configuration writes and restart/no-create/no-scan guidance. Version 6 backup roots are now non-authoritative physical metadata: observations resolve through local stable keys and foreign paths cannot replace workstation settings; versions 1–6 remain accepted. Added configuration, startup-order, synchronizer, and foreign-backup regression tests. Required build passed with zero warnings/errors and the non-UI suite passed 406/406. One initial broad run exposed and corrected a stale hardcoded-path assertion; transient LocalDB automatic-instance failures disappeared on clean rerun. No blocking user action; Stage 3 may continue automatically.
- 2026-07-22: Stage 3 completed with deferred broad verification. Removed snapshot publication from `DiscRepository` and `MusicLibraryBackupService`; durable persistence now returns independently. Added the Application-owned `AudioLocationSnapshotPublisher`, invoked after editing and interactive/startup import commits. Refresh exceptions and cancellation after commit become a truthful nonfatal warning surfaced by Presentation, while explicit scan refresh remains strict. Added focused success, persistence-failure, post-commit-warning, ordering, and cancellation tests; 15/15 focused tests passed and the solution build passed with zero warnings/errors. The required broad rerun was deferred after the LocalDB automatic instance became unhealthy and `sqllocaldb info MSSQLLocalDB` itself returned an API error; no production database/process was forcibly stopped. Per owner instruction, Stage 4 continues and Stage 6 will recover/verify the broad suite.
- 2026-07-22: Stage 4 completed. Main-window composition now uses `MainWindowWorkspaceFactory`; editor lookup/suggestion state moved to `EditorLookupSuggestionsViewModel`; and backup, workstation settings, help/about, and update checking are separate Presentation contracts with separate WPF implementations and DI registrations. The public binding/command surfaces remain stable. Focused Presentation/editor tests passed 152/152 and the required build passed with zero warnings/errors.
- 2026-07-22: Stage 5 completed. Added the narrow `DataGridRowsViewManagerBase<TRow>` for shared selection, viewport, realized-row alignment, and visual-tree primitives. Ordinary and Folder Tree managers retain their distinct grouping, range-selection, retry, and navigation rules. Focused Presentation/editor tests passed 152/152, architecture guards passed, and the required build passed with zero warnings/errors.
- 2026-07-22: Stage 6 completed. Removed private-method/source-spelling assertions that duplicated behavior coverage while retaining XAML, accessibility, safety, packaging, and durable UI-contract tests. Added compiled-reference architecture guards for layer direction, publication ownership, and the grid-manager base boundary. Focused mechanics/architecture tests passed 48/48 at stage completion. The recovered complete non-UI suite passed, including the Stage 3 scenarios previously deferred by the transient LocalDB failure.
- 2026-07-22: Stage 7 reviews and documentation are complete; desktop automation remains. Code/UI/architecture follow-up found and corrected startup warning subscription order, malformed-configuration overwrite risk, accessible audio-path naming, and a still-over-broad workspace construction factory. Workspace creation is now split into Folder Tree and editor factories, and the four WPF action roles have distinct concrete implementations. Authoritative project, behavior, quality, user, installation, architecture, decision, progress, and handoff docs were refreshed; duplicate quality-rule identifiers were normalized. `git diff --check` passed, focused review tests passed 64/64, focused mechanics/architecture tests passed 43/43, the complete non-UI suite passed 408/408, and a clean disposable-output solution build passed with zero warnings/errors. The normal output build also passed but reported one transient file-copy retry because Visual Studio's background MSBuild node held a Domain output DLL; the test-created processes were gone and the owner-run installed Music Library/Visual Studio processes were left untouched. Awaiting owner confirmation before Phase 2 FlaUI and Phase 3 performance smoke tests.
- 2026-07-22: The owner made the desktop available and Phase 2 FlaUI ran: 37/40 passed. Three tests failed because `Phase2WpfUiAutomationTests` still asserted five obsolete `F:\MUSIC` UI-test paths after Stage 2 moved the isolated test fixture to `C:\MusicLibraryUiTest\MUSIC`; the folder-conversion case timed out while searching for one of those obsolete paths. No product regression was observed, no test-created process remained, and Visual Studio-owned reusable MSBuild nodes were left untouched. Per the verification stop rule, Phase 3 performance smoke tests were not started. Recommended next action: update the five stale test expectations to derive from the isolated UI-test root, rerun Phase 2, then run Phase 3 only after Phase 2 passes.
- 2026-07-22: Stage 7 completed. Consolidated the five stale UI-test path expectations behind the isolated `C:\MusicLibraryUiTest\MUSIC` root. The first full rerun exposed one intermittent keyboard-focus failure (39/40); that scenario passed immediately in isolation, and the next complete Phase 2 FlaUI run passed 40/40. Phase 3 performance smoke tests then passed 7/7. The final process inspection found no remaining `dotnet`, `testhost`, `MusicLibrary`, `VBCSCompiler`, or `MSBuild` process, so no cleanup was required. All automated plan gates are complete; mandatory post-completion user acceptance remains.
