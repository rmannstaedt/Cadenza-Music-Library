# Stale Location Reconciliation

**Status:** Completed 2026-07-23
**Created:** 2026-07-23  
**Last updated:** 2026-07-23  
**Owner/context:** Project owner and Codex; implements the agreed stale/missing observation maintenance workflow  
**Related skills:** `implementation-plan`, `plan-runner`, `code-review`, `ui-review`, `documentation-refresh`  
**Related standards/docs:** `AGENTS.md`, `.agents/context/architecture.md`, `.agents/context/decisions.md`, `.agents/standards/architecture-principles.md`, `.agents/standards/coding-standards.md`, `.agents/standards/ui-mechanics.md`, `docs/PROJECT_GUIDE.md`, `docs/business-rules.md`, `docs/ui-behaviour.md`, `docs/quality-requirements.md`

## Goal

Turn each genre's `Unknown` Folder Tree pane into a truthful reconciliation surface for unresolved filepath state:

1. active root panes display `Known` and `Unverified` inventory;
2. `Stale` and `Missing` folder/file observations appear in `Unknown` with their original root, Disc ID, status, and path evidence;
3. catalog discs without active filepath inventory remain visible in `Unknown`;
4. selected stale/missing folder observations can be deliberately forgotten from SQL through a transactional, database-only workflow;
5. forgetting an observation never accesses or mutates the audio filesystem and never deletes catalog data.

## Non-Goals

- Do not implement the proposed global `PRIME`, `NEW`, `2nd SORT`, and `ALL` data selector.
- Do not rename `CD-RIP` to `INCOMING` in this plan.
- Do not delete, move, rename, create, scan, or otherwise touch physical audio folders/files.
- Do not add a database migration or change the native backup format.
- Do not delete catalog discs or tracks through the new command.
- Do not add a broad `Forget all` or automatic stale-record cleanup operation.
- Do not change folder-transformation eligibility or journal behavior.
- Do not run FlaUI or performance tests without first notifying the owner and receiving confirmation that the workstation is free.

## Assumptions And Accepted Decisions

- `Unknown` is the correct reconciliation pane for `Stale` and `Missing` observations.
- Stale/missing observations move out of the physical root panes rather than being duplicated.
- A stale/missing physical observation remains root-attributed and displays its retained folder/file evidence.
- A catalog disc is considered to have active filepath inventory only when it has a retained `Known` or `Unverified` disc-folder observation.
- `Forget selected...` is the user-facing action name because `Delete` could imply filesystem deletion.
- The command operates on unique selected disc-folder observations. Selecting several file rows beneath one folder produces one deletion target.
- The command is unavailable for catalog-only Unknown rows and for observations whose current status is no longer `Stale` or `Missing`.
- Infrastructure revalidates every target status inside the SQL transaction before deletion.
- Deleting a `DiscFolderLocation` may use the existing cascade to delete its child `AudioFileLocations`.
- The command requires a confirmation that lists affected folder/file observation counts and states that the filesystem and catalog are unchanged.
- A future explicit filesystem refresh may rediscover a forgotten folder if it still exists.
- The existing unstaged `.agents/prompts/onboarding.md` edit belongs to the owner and must remain untouched.

## Current Problem / Current State

- Physical root panes project every retained observation regardless of status.
- `Unknown` projects only catalog discs whose identities have no retained disc-folder observation under the genre roots; even a stale/missing linked observation currently suppresses that catalog disc from Unknown.
- Stale orphan observations remain visible as `Unmatched disc` in their original root pane and can be searched by status, but there is no consolidated reconciliation surface.
- There is no Application/Infrastructure contract or Presentation command for deliberately removing irrelevant stale/missing observations from SQL.
- A successful refresh can change a no-longer-observed location to `Missing`, but it intentionally does not purge the durable observation.

## Desired End State

- Root panes contain active `Known` and `Unverified` disc folders/files only.
- Unknown contains:
  - catalog discs without active inventory;
  - stale/missing retained folder and file evidence, including unmatched deleted-disc observations;
  - root/path/status context sufficient for safe review.
- Selecting one or more stale/missing physical rows enables `Forget selected...`.
- The confirmation preview deduplicates by root key plus relative folder path and reports folder/file observation counts.
- Confirmation performs one transactional SQL deletion after status revalidation, then publishes the shared snapshot.
- Publication failure after commit remains a nonfatal warning and does not reinterpret the deletion as failed.
- Forgotten folders that still exist can be rediscovered by a later explicit refresh.

## Behavior-Preserving Boundary

- Catalog browsing, search, editor save/delete behavior, backup/import formats, audio-root configuration, folder scanning, Folder Tree detach/reattach, sorting, keyboard routing, physical actions, and folder transformations remain unchanged except for the intentional Unknown/root-pane projection and cleanup command.
- Existing `Unknown` catalog-disc rows remain one row per catalog disc and continue to say `No scanned folder`.
- Existing root-specific scan issues remain on their root pane and are not duplicated into Unknown.
- The new workflow removes SQL observations only after explicit confirmation.

## Intentional Behavior Changes

- Stale/missing observations are shown in Unknown instead of their physical root pane.
- Stale/missing linked observations no longer count as active inventory, so their catalog disc also remains represented in Unknown.
- Unknown may contain both a catalog-only row and retained unresolved physical evidence for the same disc; grouping and labels must make that relationship truthful without implying duplicate catalog discs.
- Users can permanently remove selected stale/missing SQL observations.

## Affected Areas

- Application filesystem models and repository abstraction for forget requests/results.
- Infrastructure `AudioFileLocationRepository` transactional deletion.
- Presentation Folder Tree projection and row identity/evidence.
- Presentation confirmation abstraction and WPF implementation.
- `FolderTreePaneViewModel`, `FolderTreeWorkspaceViewModel`, `FolderTreePaneView.xaml`, and composition wiring.
- Focused repository, ViewModel, XAML/architecture, and behavior tests.
- Architecture/decision/progress/handoff and human behavior/quality documentation.

## Risks And Mitigations

- **Accidental filesystem implication:** use `Forget selected...` and explicit database-only confirmation text; no filesystem dependency enters the repository path.
- **Deleting a newly valid observation:** re-read targets by stable root key/path and require current `Stale` or `Missing` status inside the transaction; fail the whole batch otherwise.
- **Partial SQL cleanup:** delete all validated targets in one transaction; rely on the existing folder-to-file cascade.
- **Duplicate selected file rows:** deduplicate at the folder-observation boundary before preview and execution.
- **Catalog deletion confusion:** catalog-only Unknown rows are ineligible and tooltips/messages direct catalog deletion to the existing editor workflow.
- **False failure after commit:** publish the snapshot only after commit and report publication failure as a warning.
- **Unknown duplication/confusing counts:** separate catalog placeholders from unresolved physical rows, retain truthful status/root/path columns, and test linked plus orphaned cases.
- **Regression in physical panes:** preserve scan issues and active Known/Unverified rows; cover status partitioning with focused projection tests.
- **UI command availability:** keep selection-based enablement deterministic and update after selection, busy state, and publication.

## Staged Implementation Plan

### Stage 1 — Application and Infrastructure forget contract

**Type:** Persistence implementation + integration tests  
**Status:** Completed 2026-07-23  
**Goal:** Add a narrow, transactional database-only operation for forgetting stale/missing folder observations.

**Steps:**

1. Add Application request/result models identifying unique targets by stable root key and relative folder path with expected evidence.
2. Add a narrow method to `IAudioFileLocationRepository`.
3. In `AudioFileLocationRepository`, load all requested targets with child files inside one transaction.
4. Require every target to exist and still be `Stale` or `Missing`; otherwise abort without deletion.
5. Delete the folder observations and rely on the existing cascade for child file observations.
6. Return truthful folder/file counts.
7. Add disposable-database tests for successful multi-target deletion, deduplication/validation expectations, active-status rejection, missing-target rejection, catalog preservation, and child cascade.

**Behavior preserved:** no filesystem access; no catalog deletion; no schema change.  
**Verification:** focused `AudioFileLocationRepositoryTests`; solution build if the contract compiles across layers.  
**Rollback point:** remove the new contract/method/tests.  
**Stop criteria:** deletion requires a schema change, cannot be made atomic, or cannot distinguish stale/missing from active observations at execution time.  
**Documentation impact:** deferred to Stage 4.  
**Automatic continuation:** Yes after verification passes.  
**End-of-stage classification:** No blocking user action.

### Stage 2 — Unknown projection and confirmed Presentation workflow

**Type:** Presentation/WPF implementation + behavior tests  
**Status:** Completed 2026-07-23  
**Goal:** Move stale/missing evidence to Unknown and expose confirmed `Forget selected...`.

**Steps:**

1. Partition root-pane projection so only `Known`/`Unverified` folder and file observations appear there; retain root scan issues.
2. Project `Stale`/`Missing` folder/file observations into Unknown with original root display name, folder path, file path, status, Disc ID, and catalog association when present.
3. Define active catalog inventory using `Known`/`Unverified` disc-folder observations so unresolved linked observations do not suppress catalog-only Unknown representation.
4. Add stable folder-observation selection identity to Folder Tree rows without leaking EF IDs.
5. Add a narrow Presentation confirmation/action boundary and WPF confirmation implementation.
6. Add `Forget selected...` to the Unknown toolbar only; deduplicate selected physical rows by folder observation.
7. Present affected counts and explicit database-only/filesystem-unchanged warning.
8. On confirmation, execute through Application orchestration, commit, then publish the shared snapshot; contain exceptions and publication warnings truthfully.
9. Keep the command disabled for catalog-only rows, active observations, scan issues, and while busy.
10. Wire the action through the existing Folder Tree workspace factory/composition without broadening unrelated ViewModels.

**Behavior preserved:** active root browsing, scanning, external actions, managed notes, rename workflow, grouping/sorting, detach/reattach, and catalog deletion.  
**Verification:** focused Folder Tree Presentation tests, XAML/architecture contract tests, and build.  
**Rollback point:** remove the command/action boundary and restore the former projection partition.  
**Stop criteria:** Unknown cannot display enough evidence for safe selection, confirmation implies filesystem deletion, or the workflow would mix persistence into WPF code-behind.  
**Documentation impact:** deferred to Stage 4.  
**Automatic continuation:** Yes after verification passes.  
**End-of-stage classification:** No blocking user action.

### Stage 3 — Cross-layer behavioral verification

**Type:** Test + verification  
**Status:** Completed 2026-07-23  
**Goal:** Prove the complete workflow and guard its safety boundary.

**Steps:**

1. Add/extend tests for:
   - stale/missing rows moving to Unknown;
   - active rows staying in root panes;
   - scan issues staying root-specific;
   - linked and unmatched stale observations;
   - catalog discs with only unresolved inventory remaining in Unknown;
   - selected-file deduplication by folder;
   - confirmation cancellation;
   - successful deletion and snapshot publication;
   - active-status/missing-target race rejection;
   - publication warning after committed deletion;
   - no catalog mutation and no filesystem collaborator invocation.
2. Add XAML accessibility/tooltip/command-location assertions.
3. Run the focused test filters and required solution build.
4. Run the complete non-UI suite.

**Behavior preserved:** all unrelated Folder Tree and catalog tests remain green.  
**Verification:** focused tests; `dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false`; complete non-UI suite.  
**Rollback point:** independent test/implementation commits are not required, but the stage must remain reviewable by file group.  
**Stop criteria:** any build/non-UI failure, unexpected filesystem dependency, or architecture-boundary regression.  
**Documentation impact:** verification evidence recorded in Stage 4.  
**Automatic continuation:** Yes after verification passes.  
**End-of-stage classification:** No blocking user action.

### Stage 4 — Review, documentation, and completion

**Type:** Code review + UI review + documentation + final verification  
**Status:** Completed 2026-07-23  
**Goal:** Confirm architectural/UI safety and leave authoritative documentation current.

**Steps:**

1. Run the repository `code-review` skill over the complete diff.
2. Run the repository `ui-review` skill for Unknown semantics, command availability, accessibility, confirmation truthfulness, and layout stability.
3. Correct accepted findings and rerun affected focused tests.
4. Update `docs/business-rules.md`, `docs/ui-behaviour.md`, `docs/quality-requirements.md`, `.agents/context/architecture.md`, `.agents/context/decisions.md`, `.agents/context/progress.md`, and `.agents/context/HANDOFF.md`.
5. Run `git diff --check`, the required solution build, and the complete non-UI suite after final corrections.
6. Do not run FlaUI without owner confirmation. Record focused manual acceptance as mandatory post-completion testing.
7. Update the completion log and move this plan to `completed/`.

**Behavior preserved:** the broader selector remains unimplemented and documented only as future work.  
**Verification:** final focused tests, build, complete non-UI suite, diff check, architecture/UI review.  
**Rollback point:** documentation and review corrections remain separately identifiable.  
**Stop criteria:** unresolved High/Critical review finding or failed required verification.  
**Documentation impact:** durable behavior and current status updated.  
**Automatic continuation:** Yes unless verification/review finds a blocking issue.  
**End-of-stage classification:** No blocking user action; mandatory owner acceptance follows completion.

## Verification Strategy

- Focused repository integration tests for transactional deletion and cascade behavior.
- Focused Folder Tree projection/ViewModel tests for Unknown partitioning and selection deduplication.
- XAML/architecture contract tests for command location, accessibility, and dependency direction.
- Required clean solution build.
- Complete non-UI suite.
- No UI automation without owner confirmation because FlaUI controls the live desktop.
- Mandatory manual acceptance using disposable or intentionally selected stale/missing observations.

## Decision Points / Open Questions

### Unresolved child files beneath an active folder

Implementation inspection confirmed that a `Known` or `Unverified` folder can contain a child `AudioFileLocation` that is independently `Stale` or `Missing`. This occurs, for example, when an incremental import replaces a participating disc's current file inventory while retaining an old unmatched file observation, or when a successful refresh sees the folder but no longer sees one previously retained file.

**Recommended decision:** allow `Forget selected...` to delete selected stale/missing child file observations individually when their containing folder remains active. When the folder observation itself is stale/missing, continue to deduplicate at the folder boundary and delete the folder observation with all child observations. Mixed targets remain one transaction and revalidate every selected folder/file status before deletion.

**Alternatives:**

- Leave stale/missing child files visible but not forgettable. This does not satisfy complete clutter cleanup.
- Delete the complete active folder observation when one stale/missing child is selected. This discards valid active inventory and is not recommended.

**Decision:** Approved by the owner on 2026-07-23. `Forget selected...` may delete selected stale/missing child file observations individually when their containing folder remains active. A selected stale/missing folder still owns deletion of all its child observations. Mixed targets execute transactionally after complete status/evidence revalidation.

New destructive-scope, schema, filesystem, or catalog-deletion decisions remain stop conditions.

## Final User Test Instructions

### Prerequisites

- Use a catalog/database state containing at least one intentionally disposable `Stale` or `Missing` folder observation.
- Ensure the physical folder is either already irrelevant or safe to leave untouched.
- A database backup is recommended before accepting a destructive metadata-cleanup feature.

### Test

1. Open a genre's `folder tree`.
2. Confirm `Known` and `Unverified` rows remain in their physical root panes.
3. Open `Unknown` and confirm stale/missing observations display their original root, Disc ID, folder/file path, and status.
4. Select several file rows beneath one stale/missing folder and invoke `Forget selected...`.
5. Verify the confirmation reports one folder observation and the correct physical-file observation count, and explicitly says no filesystem or catalog data will be deleted.
6. Cancel once and confirm nothing changes.
7. Repeat, confirm, and verify the unresolved physical rows disappear after snapshot publication.
8. Verify the physical folder/files still exist unchanged.
9. If a catalog disc still exists, verify its catalog-only `No scanned folder` row remains in Unknown.
10. Run an explicit refresh for a forgotten folder that still exists and confirm Music Library rediscovers it.
11. Verify `Forget selected...` is disabled for catalog-only Unknown rows and active Known/Unverified inventory.

### Expected Safety Result

- Only selected stale/missing SQL folder observations and their child file observations are removed.
- Catalog discs/tracks and physical folders/files remain unchanged.
- A stale target that becomes active before execution causes the complete delete batch to fail without partial cleanup.

### Cleanup / Reset

- Restore the test database from backup if the forgotten observation must be recovered without rescanning.
- Otherwise, use explicit Folder Tree refresh to rediscover any still-existing physical folder.

Post-completion user test: mandatory.

## Completion Log

- 2026-07-23: Plan created from the owner's accepted decisions. No source implementation has begun.
- 2026-07-23: Stage 1 completed. Added the Application forget target/result contract and repository method; Infrastructure now deduplicates targets, revalidates root/path/Disc ID/status inside one retryable transaction, deletes folder observations with their cascaded file observations, preserves catalog rows, and recognizes a retry after an uncertain successful commit. Added successful multi-target/cascade/catalog-preservation, active-status rejection, and missing-target atomicity coverage. Focused `AudioFileLocationRepositoryTests` pass 12/12.
- 2026-07-23: Stage 2 paused at a destructive-scope decision. The current model permits stale/missing child file observations beneath an otherwise active folder; owner direction is required before adding individual file-observation deletion.
- 2026-07-23: The owner approved individual database-only cleanup of stale/missing child file observations beneath active folders and confirmed the desktop is free for focused UI automation after non-UI/review gates pass. Stage 2 resumed.
- 2026-07-23: Stage 2 completed. Root panes now project active `Known`/`Unverified` inventory; Unknown combines catalog gaps with stale/missing folder/file evidence. The Unknown-only `Forget selected...` command has selection-based availability, a database/catalog/filesystem-explicit confirmation, folder/file target deduplication, contained busy/error state, post-commit snapshot publication, and nonfatal publication-warning behavior.
- 2026-07-23: Stage 3 completed. Focused repository, Application orchestration, Presentation projection/command, confirmation, and XAML mechanics verification passes 44/44. The complete non-UI suite passes 425/425 and the required solution build succeeds with 0 warnings/errors.
- 2026-07-23: Stage 4 completed. Code/UI review corrected confirmation-race containment and snapshot-event suppression scope; documentation was refreshed across business rules, UI behavior, quality requirements, user guide, architecture, decisions, progress, and handoff. `git diff --check` is clean. The changed live Modern/Unknown WPF case passes. The optional complete Phase 2 WPF run reaches 39/40; its sole remaining failure is the unrelated existing catalog-search keyboard test `Search_active_keyboard_navigation_starts_at_displayed_results_when_active_selection_is_not_visible`, which also fails in isolation by selecting `Beethoven Piano Sonatas` instead of `Beethoven Symphonies`. No test-created process remains.
- 2026-07-23: Plan completed. Mandatory owner acceptance remains using the Final User Test Instructions above. The broader PRIME/NEW/2nd SORT/ALL selector and CD-RIP-to-INCOMING label change remain explicitly deferred.
