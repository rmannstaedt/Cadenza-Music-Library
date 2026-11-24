# Remediate the 2.5.0 code review findings

| | |
| --- | --- |
| Status | Completed |
| Owner acceptance | Pending manual test |
| Created | 2026-11-24 |
| Last updated | 2026-11-24 |
| Owner and context | Ruben · whole-application code review and catalog error handling |
| Reviewed baseline | dev-version-2 at be10af0, version 2.5.0 |

## Goal

Fix all nine findings from the 2.5.0 code review. Protect catalog replacement and backup recovery, make uncertain commits safe to retry, and keep physical folder operations within the approved inventory. Show repairable catalog and filepath issues in the destination genre's Folder Tree. Keep affected discs discoverable in Index, including when the composer is blank.

## Scope and baseline

The review reproduced destructive empty CSV replacement, an unrestorable native export after genre synchronization, a later folder moving after its inventory changed, a duplicate track after a lost commit acknowledgement, an inactive-root path collision, false retirement of missing paths, and a committed genre change reported as zero. Source review identified missing change details in incremental import approval and a Database Setup continuation that can run after close. The solution built with zero warnings or errors and all 848 non-desktop tests passed at the reviewed baseline.

| Review finding | Implementation stages |
| --- | --- |
| Critical · Empty CSV clears the catalog | 1 |
| High · Genre synchronization can produce an unrestorable backup | 6–8 |
| High · A later folder can change after batch preflight | 2 |
| High · Retrying an uncertain editor save can duplicate a track | 3 |
| High · An inactive root can reserve a path and block startup | 4 |
| Medium · Inactive or unavailable storage can retire missing evidence | 5 |
| Medium · A committed genre update can leave cached browser rows stale | 7–8 |
| Medium · Incremental approval omits material field and inventory effects | 9 |
| Medium · Database Setup can continue Save after its dialog closes | 10 |

Related context and standards are [AGENTS.md](../../../AGENTS.md), the [Project Guide](../../../docs/PROJECT_GUIDE.md), [business rules](../../../docs/business-rules.md), [UI behavior](../../../docs/ui-behaviour.md), [quality requirements](../../../docs/quality-requirements.md), [UI mechanics](../../standards/ui-mechanics.md), [coding standards](../../standards/coding-standards.md), and the [completed genre relocation plan](../completed/2026-11-24-disc-genre-relocation.md). Relevant rules include BR-08, BR-11, BR-14.15–19, BR-19, UI-33, UI-40, UI-41, and QR-01–06 and QR-08.

The plan covers the desktop application, its maintenance entry points, and compatibility of the SQL and native backup changes. Installer publication, bulk repair of the live catalog, and broad architecture refactoring are outside its scope.

## Target behavior and assumptions

### Physical discovery and catalog genre

- A scan still verifies the existing root coverage, binding, Disc ID, and intact or complete split-disc evidence. Once the destination is verified, the disc and its verified files appear in that genre's Folder Tree even if the catalog lacks metadata required to save the new genre.
- For an incomplete disc, retain the saved genre and record the verified destination and validation issue. The destination Index includes the disc using its normal catalog identity. Keep current source browsing based on the saved genre until a valid update commits. General Music Index includes the disc once according to its existing row granularity.
- A blank composer never excludes a disc from Index. For a destination view that relies on categorization, admit each applicable row only when it has the actual grouping data that view requires. A missing composer excludes a composer grouping. A populated conductor can still qualify for a conductor grouping. Apply the existing performer fallback and exclusion rules, and avoid placeholder names that would create a false category.
- A valid move updates the disc's eligible track genres in one transaction. When a user supplies the missing metadata in the editor, the next successful verification can apply a deferred change and clear the issue. An open editor retains explicit unsaved edits when new evidence arrives.
- Add an **ERRORS** pane to the destination Folder Tree. The proposed default is a conditional tab when the active scope has issues, after FILES and MISSING and before the existing NEW Unknown intake pane. Use a visible error indicator in FILES for affected rows and a reason in ERRORS. Each issue identifies the disc, affected track or physical file when known, destination genre, and missing or invalid value. Catalog-only errors have catalog rows with no invented filepath. When a genre cannot safely be assigned, show the issue in the general Music Folder Tree under ALL until it can be classified.
- ERRORS covers actionable disc/file-level validation issues from restore, the catalog, and scans. The existing FILES root warnings and MISSING workflow continue to describe storage availability and missing observations. A row can have a separate repairable issue as well as a missing-path status. Error rows offer a safe route to the catalog editor when their identity is known.

### Native recovery

- Preflight the selected native backup before asking the user to confirm replacement or beginning any replacement writes. Report the planned disc and track counts, repairable issues, and any structural blocker while the existing catalog is still in place.
- Genre validation and genre-dependent field requirements must never stop a native backup restore. Restore identifiable records with missing or invalid catalog values and surface their issues as part of the same committed replacement. Report the restored result and the issue count separately.
- Classify repairable defects per record. Examples include an unknown genre, missing composer or performer, missing required display metadata, and an individual location record that is unusable. Keep the original value or observation recoverable where the normal typed model cannot represent it. Retain an unsafe observation as inert issue evidence and keep it out of active filepath and process actions.
- Stop before replacement writes if the backup is unreadable or Cadenza cannot safely reconstruct its catalog identities and relationships. Restore identifiable records with repairable metadata or individually isolatable location issues and show them in ERRORS. This is the approved Gate B boundary.
- Preserve the supported native versions 3–7, portable identities in version 7, supplied timestamps, historical aliases, and local root-key mapping. Export remains atomic and self-contained. The payload must survive an export–restore–export round trip without silently losing repairable metadata. Treat restored filepath observations as last-known evidence until verified locally.

### State and ownership

| State | Lifetime and owner |
| --- | --- |
| Disc and track identity | Domain defines internal and portable identities. SQL owns uniqueness. User-facing rows display catalog numbers and link actions by stable identity. |
| Folder/file observation | SQL owns root key, relative path, and verification status. Windows adapters provide observations. Application decides what evidence permits a catalog change or filesystem action. |
| Catalog error | Application defines the issue kind and remediation evidence. Infrastructure stores durable evidence that cannot be recomputed from the catalog and current snapshot. Presentation projects it for the current genre, tier, and pane. |
| Genre refresh outcome | A verified SQL result and immutable snapshot publication provide separate evidence for operation status and display. The worker message carries bounded status and counts. |
| Editor draft and import approval | Presentation owns the active draft or approval. Application carries explicit identity and intent. Infrastructure verifies a durable write before replay. |
| Pane and browser state | Presentation owns scope, filters, requests, cache, and selection. WPF owns tabs, commands, focus, and virtualization mechanics. |

Use one stable key per issue and distinguish current physical evidence, last-known evidence, and source values from a backup. Re-evaluate issues on repair, a superseding scan, root remap, catalog replacement, and delete. Coalesce repeated reports for the same cause. Keep existing navigation and pane persistence keys and the editor's explicit binding and record-session rules. Folder Tree preparation, opening the editor, and scope changes use the shared snapshot. Explicit and startup refresh remain the filesystem scan entry points.

## Decision gates

Record each answer in this plan before the affected stage starts. Independent stages can proceed after implementation is requested.

| Gate | Decision and reason | Status |
| --- | --- | --- |
| A · Storage compatibility, before Stage 4 | Make normalized paths unique among enabled SQL bindings. Preserve disabled bindings and their last-known observations. Stage role handovers in one transaction. Show the requested and effective paths when they differ. Surface unresolved storage errors in the main-window panel beside the Settings wheel, using Ruben's layout and placement requirements in Stage 4. Show a warning before saving a handover between tiers. | Approved by Ruben on 2026-11-24. Honour the requested tier handover, retain the previous tier's last-known history, and verify the effective binding after restart. |
| B · Native restore boundary, before Stage 6 | Use a read-only preflight before confirmation and apply. Report repairable defects up front and restore those identifiable records with their issues in one transaction. Stop before replacement writes for an unreadable backup or when the catalog cannot be reconstructed safely. | Approved by Ruben on 2026-11-24. Repairable catalog and isolated location issues still restore and appear in ERRORS. |
| C · Durable issue evidence and backup compatibility, before Stage 6 | Recompute issues from stored fields wherever possible. Persist repair evidence only where SQL cannot represent the original input or the current snapshot cannot reconstruct the verified destination. Prefer the existing format wherever the original values round-trip accurately. | Approved by Ruben on 2026-11-24. Preserve original repair evidence through re-export and keep supported native readers compatible. If the existing format cannot carry that evidence losslessly, bring the specific format or extension and its reader behavior back for a decision. |
| D · Browser routing, before Stage 8 | Keep the saved genre until it validates, retain saved-genre browsing, and show a verified destination through a projection. Missing grouping fields exclude rows per view. This keeps the editor and export truthful and preserves destination discovery. | Approved by Ruben on 2026-11-24. Keep source browsing and verified destination visibility while the move is pending. The conditional ERRORS tab and general Music fallback are approved. |

## Common verification and release gates

Use disposable LocalDB catalogs and disposable Windows folders. Start every persistence regression with verifiable old state and assert durable state from a fresh context after the failure, retry, cancellation, or restart. Use transaction interceptors, controlled task completions, scan results, and dispatcher state to trigger timing cases. Include producer–transition–observer tests for editor reuse, cached views, and pane selection. Use source inspection for static contracts alongside behavior tests.

Run the focused test classes named in each stage and the solution build after meaningful code changes. At integration run the complete non-desktop suite.

~~~powershell
dotnet build "Cadenza Music Library.slnx" /nodeReuse:false -p:UseSharedCompilation=false
dotnet test tests\Cadenza.Tests\Cadenza.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false
~~~

For every migration, rehearse upgrade from 2.5.0, a fresh catalog, and the approved rollback using isolated SQL. Check for a pending EF model change. Obtain explicit confirmation that the desktop is free before running FlaUI or the performance collection. Check for leftover dotnet, Cadenza, and VBCSCompiler processes after the full or desktop suites and stop only processes from the run. Record owner acceptance independently of the build and any installer status.

## Staged implementation

### Stage 0 — Capture the baseline and stage dependencies

**Type** Review and decisions. **Continue automatically** Yes for baseline work and independent stages after implementation is requested. Respect the affected decision gates.

- Record HEAD, existing suite results, and affected paths. Read the 2.5.0 migration chain and current backup fixtures. Recheck the latest behavior when implementation starts.
- Build a fixture matrix covering a complete catalog, creditless Sounds & Other, a recognized split disc, unavailable versus disabled storage, and existing formats 3–7. Record which issues are recoverable and which inputs cannot be safely reconstructed before changing a validator.
- Confirm the expected ownership of each write and publication. Compare the active-plan directory again before coding.

**Baseline fixture matrix**

| Fixture | Expected result |
| --- | --- |
| Populated catalog with indexed folders/files and an allocated next Disc ID | Empty or malformed CSV, cancellation, and structural native blockers preserve the original SQL state. Valid replacement stays atomic. |
| Native backups in versions 3–7 | Legacy aliases and supplied timestamps remain supported. Version 7 retains portable IDs. An intentionally empty, valid native backup remains readable. |
| Creditless Sounds & Other track and a verified Baroque destination | The scan retains the saved genre and publishes a repairable destination issue. A readable native backup with missing credits or an unsupported genre value restores with a repair issue. |
| Recognized split disc with complete, missing-part, and conflicting destinations | Complete and current evidence can authorize a move. Missing, ambiguous, or superseded evidence must preserve the saved catalog state. |
| Disabled, unavailable, and verified active mirrors | Only eligible active observations can retire a missing path. Storage remaps preserve disabled history and journal binding checks. |
| Unreadable native data, conflicting portable IDs, and individually unusable paths | Container or unreconstructible catalog identities stop writes. Isolatable path issues are retained as repair evidence when Stage 6 is implemented. |

The Settings, startup import, and maintenance routes share CadenzaBackupOperations. Application owns admission and publication, Infrastructure owns replacement validation and SQL writes, and WPF owns result feedback. The migration baseline ends at AddPortableCatalogIds after AddIncrementalImportReceipts. No desktop collection was included in this baseline.

**Verification and exit** Record the reviewed entry points, fixture strategy, and gate owners. Preserve production data during characterization. The rollback point is the reviewed baseline. No application documentation change is required here.

### Stage 1 — Reject empty CSV replacement before writes

**Type** Implementation and regression test. **Continue automatically** Yes after verification.

**Areas** CSV import and replacement in CadenzaBackupService, CadenzaBackupValidator, and CsvMusicImportService. Check Settings, startup import, and the maintenance switch through the shared replacement service.

- Reject a CSV with zero usable records before SQL replacement preparation. Report a specific invalid-input reason for zero-byte, blank-only, and header-only files.
- Verify from a fresh context that existing discs, tracks, filepath observations, and the next Disc ID remain intact after each rejected fixture.
- Confirm nonempty Windows-1252 headered and headerless CSV replacement, cancellation, and the existing behavior of a valid empty native backup through the native route.

**Verification and exit** Extend CadenzaBackupServiceTests and CadenzaInitializerTests as applicable. Build and run the focused suite. Proceed when every rejected input leaves the old state intact. Roll back this scoped change independently. Update import guidance and failure text in Stage 11.

### Stage 2 — Recheck each approved folder before renaming

**Type** Implementation and failure-injection test. **Continue automatically** Yes after verification.

**Areas** AudioFolderTransformationExecutionService, its inspector/planner, WindowsAudioFolderMutationAdapter, AudioFolderOperationRepository, and the rename preview status.

- Keep the existing whole-batch preflight. Recheck each entry's source, target, root binding, reparse boundary, and approved inventory immediately before its actual move, while the operation lease is held.
- If drift is detected before mutation, leave the changed folder at its source path. Record that entry's failure, keep earlier verified completions, and mark later entries unstarted. Keep the existing interruption and recovery policy for evidence that becomes uncertain after mutation.
- Preserve exact post-move verification, transactional SQL reconciliation, reverse preview eligibility, and native refusal to overwrite an existing target. An external filesystem change can still occur after inspection. The verification and recovery paths remain the protection for that interval.

**Verification and exit** Extend AudioFolderTransformationExecutionServiceTests and AudioFolderOperationRepositoryTests. Change the second folder during the first move, then assert the first target, second source inventory, absent second target, and exact durable journal outcomes. Cover late collisions, cancellation, reverse, and existing recovery. Build and run focused tests. Roll back at this stage's commit, with disposable journal fixtures reset. Update rename guidance in Stage 11.

### Stage 3 — Verify uncertain editor saves and make draft retries safe

**Type** Implementation and SQL/editor lifecycle tests. **Continue automatically** Yes after verification.

**Areas** DiscRepository, CadenzaEditingService, DiscEditorWorkspaceViewModel, DiscEditorMapper, DiscIndexAllocator, and their editor/repository contracts.

- Give each pending insert draft a stable identity. Use the existing portable identifiers where they can identify the saved result. Preserve that identity and exact submitted payload through retry and uncertain-result handling. A new draft gets its own identity.
- Verify an uncertain commit against a fresh context. Return the original saved track/disc identity when the submitted insert and any related disc edit committed. Distinguish verified commit, proven failure, and an outcome that remains unknown.
- Make compound new-track saves atomic. For the other insert entry points, check for the same failure pattern and apply the shared protection where needed. Keep the existing number allocation and deliberate successive New Music behavior. A failed or unresolved attempt must not reset the draft or trigger a browser/editor reload as if it succeeded.

**Verification and exit** Use DiscRepositoryTransactionTests and EditorSelectionChangeRuleTests for an acknowledgement lost after commit, a failure before commit, and verification unavailable. Assert one row and the original identity after retry. Exercise save, discard/reopen, and successive drafts to detect carried state, including the stored records. Build and run focused tests. Roll back the stage only after its fault fixtures are cleared. Document recovery messaging in Stage 11.

### Stage 4 — Rebind storage paths with retained inactive history

**Type** Implementation, migration, and upgrade rehearsal. **Continue automatically** After verification. Gate A is approved.

**Areas** AudioStorageSettingsWindow, WpfWorkstationSettingsActions, CadenzaInitializer, CadenzaHostFactory, App startup, MainWindow.xaml, MainWindowViewModel, AudioStorageRootSynchronizer, AudioLocationPresentationService, migrations, and backup root validation and local resolution.

- Implement the approved path uniqueness rule across Settings, the SQL model, and backup validation. Under the recommended rule, reject duplicate active paths while allowing two history entries to retain the same path when at most one is enabled.
- Apply profile remaps transactionally under existing writer and filepath coordination. Stage binding changes so a role handover or swap cannot conflict with an intermediate SQL state. Preserve original root keys and history, and mark remapped observations stale using existing rules. Keep journal recovery pinned to its original binding.
- In Audio Storage Folders, show an inline warning before Save when the requested settings transfer a path from one tier to another. Identify the path, the previous and receiving tiers, and the intended assignment after restart. Use the committed binding or retained assignment to describe the prior tier accurately. Let the existing Save action accept the request.
- Identify conflicting active tiers and their path before saving. Use the existing save confirmation or error dialog for save-time feedback. Label a saved request as pending restart. After restart, verify the committed enabled SQL bindings against the request and show the effective paths in Audio Storage Folders.
- Return a storage-specific apply outcome after schema and catalog admission. When a binding change fails and the catalog is reachable, open the main window and show the issue in the persistent error panel. Base storage scopes, scans, intake, and filepath actions on verified committed bindings. Keep ordinary catalog work available if the effective bindings cannot be verified, and make that uncertainty visible. Continue to route actual catalog connection failures through Database Setup. Preserve original-binding checks for interrupted folder operations.
- In the panel, report the affected tier, requested path, last committed path or disabled state when known, and what prevented apply. Let the user reopen Audio Storage Folders through the existing Settings action. Report an applied path that goes offline in both the panel and the affected Folder Tree FILES tab. Derive offline state from the latest verified availability result for the effective roots and group repeated warnings for the same tier/base.

#### Persistent error panel

- Place the panel at the bottom of the left navigation sidebar, immediately to the right of the Settings wheel. Align its bottom edge with the wheel. Size it to the content, so a single line sits flush with the wheel and messages grow upward as more space is needed.
- Cap the footprint at approximately 240 by 135 pixels at the screenshot's reference scale, within the available sidebar width. Wrap long text and enable vertical scrolling when content exceeds the cap. Keep the wheel and navigation tree usable as the window, sidebar, and text size change. Use Cadenza's red error foreground for the text. Collapse the panel completely when there are no unresolved errors, so it occupies no sidebar space.
- Own persistent entries in Presentation state, separate from transient status messages and work in progress. Keep them visible while browsing, changing scopes, searching, or editing. Clear an entry when a verified apply or refresh resolves it. Keep the panel readable by keyboard and assistive technology.

**Verification and exit** Extend AudioStorageRootSynchronizerTests, CadenzaMigrationTests, and CadenzaBackupServiceTests with coverage at the startup/settings boundary. Rehearse disable and reuse, active swap, the pre-save handover warning, invalid simultaneous active binding, a forced SQL apply failure, an offline folder after a successful apply, an existing journal binding, and export/restore with historical paths. Check the applied or failed state against a fresh SQL read. Verify the main window stays usable after an apply failure and shows the persisted error through status updates and tier changes. Simulate an offline effective root and confirm the panel and FILES both show it until a successful refresh. Verify red text, full collapse when there are no errors, bottom alignment with one line, growth and cap with several lines, wrapping, scrolling, and usability with a narrowed sidebar and larger text. Verify fresh install, 2.5.0 upgrade, model snapshot, and rollback rehearsal. If later data violates the old unique index, use the approved rebind or the pre-upgrade SQL backup before rollback. Update storage and migration guidance in Stage 11.

### Stage 5 — Retain missing observations when replacement evidence is unavailable

**Type** Implementation and SQL reconciliation tests. **Continue automatically** Yes after verification.

**Areas** AudioFileLocationRepository, AudioDiscMoveMatcher, AudioWorkAndMovementMatcher, and Folder Tree projection tests.

- Apply the enabled and available root checks to exact-basename retirement. Require a known current observation for the same catalog disc and compatible identity. A disabled, unverified, or unavailable copy cannot retire the missing observation.
- Keep the existing complete-disc and intra-folder matching rules and the explicit forget workflow. Verify missing split evidence still reaches the genre verification rule before it can be discarded.

**Verification and exit** Extend AudioFileLocationRepositoryTests and AudioFolderMoveWorkflowTests with disabled, unavailable, recovered, and valid active mirrors. Assert persisted folder/file rows and MISSING visibility after rescan, and keep coverage for exact and renamed moves. Build and run focused tests. Roll back independently. Update the reconciliation rule in Stage 11.

### Stage 6 — Restore native backups with recoverable catalog and filepath issues

**Type** Implementation, restore compatibility, and schema work if approved. **Continue automatically** After verification. Gates B and C are approved for the recorded approach.

**Areas** CadenzaBackupValidator, CadenzaBackupMapper, CadenzaBackupService, BackupAudioLocationImporter, CadenzaBackupDocument, WpfLibraryBackupActions, startup and maintenance import entry points, Application validation and issue contracts, and the SQL model and backup outcomes if needed.

- Run a shared read-only native preflight in every replacement entry point. Parse the document and prepare the intended records and issue results. Check container version, reconstructible identities, and relationships separately from catalog quality. For the interactive replacement, show record counts and repairable issues in the existing replacement confirmation, before the user approves. Show structural blockers with specific reasons and leave the current catalog in place.
- Apply the exact validated payload and verify any local root mappings the preflight depends on. A backup that changes after preflight requires fresh validation and, where shown, a fresh confirmation. Begin catalog replacement only after successful preflight.
- Preserve all identifiable discs and tracks with genre issues. Keep the stored raw input or lossless repair evidence for values the normal model cannot hold. For an unrecognized genre, use the existing internal unknown representation and retain the incoming genre text.
- Treat recoverable non-genre defects the same way. Represent isolated invalid observations as inert evidence. Never construct active filesystem commands from them. Store issues and the restored catalog in one transaction. Replace issue associations alongside the catalog and publish their committed snapshot once.
- Keep strict editor validation for new or changed metadata that requires it. Full native restore has its own recovery policy. Preserve incremental identity conflict handling and explicit review. Stage 9 exposes any issues relevant to an incremental approval.
- Return a successful restore with issue counts when SQL committed. Before Stage 8, use the existing result notice to tell the user about restored issues. Stage 8 supplies navigable ERRORS rows. Keep startup and maintenance restore behavior aligned with the Settings route.

**Verification and exit** Extend CadenzaBackupServiceTests, PortableCatalogBackupTests, and initializer coverage. Restore versions 3–7 with valid records, unknown genre, blank composer and performer under a genre that requires credits, unrelated recoverable metadata, and an isolated unusable path. Assert identity, metadata, numbers, timestamps, issue completeness, and original-value round trips. Prove structural blockers, a cancelled confirmation, and a changed source after preflight leave the old catalog in place. Verify that the confirmation reports repairable issues while still allowing restore. Use disposable upgrade and rollback rehearsals where schema changed. Capture the pre-upgrade catalog before deploying. Update restore and compatibility guidance in Stage 11.

### Stage 7 — Persist verified move issues and publish truthful genre outcomes

**Type** Implementation and SQL/worker/snapshot integration tests. **Continue automatically** Yes after Stage 6 and verification. Any additional durable format change returns to Gate C.

**Areas** AudioDiscGenreSynchronizer, AudioDiscGenreRepository, IAudioDiscGenreRepository, AudioDiscGenreEvidence, AudioLocationSnapshot, AudioFileLocationRepository snapshot queries, AudioLocationPresentationService, and the isolated startup scan protocol and launcher.

- Keep current full enabled-root coverage, same-identity and complete split-disc checks, and mixed-genre protection. Revalidate persisted track metadata and current root evidence inside the genre write transaction. Apply the shared destination-genre rules only once for each effective candidate.
- Commit the valid updates or the stable repair issues with current destination evidence. A blocked move keeps saved genres. Its actionable issue identifies the required fields and affected tracks. Publish explicit updated-disc and repair-needed counts. Clear or supersede evidence only after verified resolution, a verified move elsewhere, catalog replacement, or delete. Preserve truthful last-known evidence when a root becomes unavailable.
- Design retry outcome verification around a stable batch identity and a verifiable committed result. If the original commit succeeded, report its results, including blocked moves and affected identities. If proof remains unavailable, surface uncertainty. Keep timestamps stable for the same committed write.
- Invalidate catalog caches from the current published genre/issue evidence even if the worker acknowledgement is lost. Where the first usable snapshot has no comparison baseline and a startup batch could have committed, invalidate once on terminal publication. Keep unchanged comparable snapshots from republishing complete rows. Keep worker messages bounded and the same-user pipe and process supervision intact.

**Verification and exit** Extend AudioFolderMoveWorkflowTests, AudioLocationSnapshotConsistencyTests, EditorSelectionChangeRuleTests, and startup worker tests. Cover complete and partial split moves, current and superseded evidence, failed roots, repair followed by verified refresh, lost acknowledgement after a commit, and late or missing terminal worker status. Assert durable counts, cache invalidation in ALL and a limited tier, and an open editor preserving its intentional changes. Build and run focused non-desktop tests. Roll back the worker and desktop contract together. Handle schema rollback as decided in Gate C. Update scan and publication docs in Stage 11.

### Stage 8 — Show ERRORS and keep destination Index discoverable

**Type** Implementation, UI verification, and user-facing behavior. **Continue automatically** After Stage 7 and focused verification. Gate D is approved.

**Areas** FolderTreeProjector, FolderTreeWorkspaceViewModel, FolderTreePaneViewModel, FolderTreeRowViewModel, FolderTreePane.xaml, LibraryViewProjector, LibraryIndexGroupingProjector, LibraryRowsLoader, and MainWindowViewModel.

- Add ERRORS using immutable issue and filepath snapshot data. Resolve physical issues by concrete root and genre. Scope catalog-only issues by the disc's existing library membership and use general Music when genre is unresolved. Show the reason, affected identity/path, and safe repair action. Group related issues without counting the same issue twice.
- Feed verified destination evidence into Application genre projection, using existing track and disc identities. Include affected rows in Index even if composer is blank. Apply each categorized view's existing required keys and ordering. Deduplicate current and destination projections by identity. Keep search, count, normal tier eligibility, and playback/file ownership rules consistent.
- Preserve stable pane keys, current NEW detach/reattach behavior, keyboard and search routing, and measured row selection. Add accessible error text and make the active tab fallback deterministic when the final error clears. Catalog-only and unsafe rows cannot enable location mutations from ERRORS. FILES and MISSING retain their existing command rules.
- Keep the off-dispatcher projection and publish only current complete rows. Refresh prepared and detached workspaces with version checks. Do not invalidate unrelated views or move the editor's focus when error evidence arrives.

**Verification and exit** Extend FolderTreePresentationTests, Phase1BProjectionSearchTests, FolderTreeWpfMechanicsTests, and editor selection tests. Cover creditless destination Index, a missing composer with sufficient conductor data, a catalog-only restore issue, an unknown-genre fallback, scope changes, unrelated cached views, repair, restart, and the disappearance of the final ERRORS tab. Perform the desktop checklist when authorized. Roll back the new projection and pane as a unit while preserving the diagnostic data contract. Update Folder Tree and Index docs in Stage 11.

### Stage 9 — Show the material changes before incremental import approval

**Type** Implementation and review contract tests. **Continue automatically** Yes after verification.

**Areas** IncrementalCatalogImportPlanner, IncrementalImportPlan, IncrementalImportEvidence, IncrementalCadenzaBackupImporter, IncrementalImportReviewViewModel, and IncrementalBackupPreviewWindow.

- Build structured field-level differences from the same values that apply will persist. Show previous and proposed values for title, notes, credits, genre, disc metadata, and any other changed mutable field. Make long values readable in an accessible details area.
- Show the exact inventory paths and their effects, including additions, retained evidence, and retirements. Show identity conflicts and recoverable issues relevant to approval. Recalculate and review once legacy matches are chosen. Bind the displayed effects to the existing file digest, SQL baseline, and durable receipt behavior.

**Verification and exit** Extend IncrementalImportApprovalTests and the review ViewModel tests. A notes-only update and a same-count inventory change must show their actual differences. Test legacy review, stale approval after file or SQL changes, conflict withholding, and uncertain commit. Build and run focused tests. Roll back preview and plan-effect changes together. Update the import review guide in Stage 11.

### Stage 10 — Cancel Database Setup safely while a probe is running

**Type** Implementation and WPF lifecycle test. **Continue automatically** Yes after verification.

**Areas** DatabaseSetupWindow, WpfDatabaseSetup, and SqlServerSetupProbe.

- Give each dialog session ownership of its probe cancellation. Cancel work when the dialog closes, propagate cancellation through SQL open and database-name reads, and verify the session is still active before updating controls or DialogResult.
- Exercise Cancel, Escape, and window close during Save, Test Connection, and Load Databases. Keep success and failure messaging consistent and only save verified settings from a dialog that completes successfully. Preserve saved credentials, protected password handling, and new endpoint certificate defaults.

**Verification and exit** Use a controlled delayed probe to close the dialog before success, failure, and cancellation complete. Verify no late result or settings write and that a new dialog can save. Use the existing SQL settings tests and focused window lifecycle coverage. Build and run non-desktop tests where possible and include the interactive scenario in desktop verification. Roll back the dialog and its probe signature together. Correct the stale architecture note in Stage 11.

### Stage 11 — Integration review, documentation, and acceptance

**Type** Review, documentation, and verification. **Continue automatically** Through automated checks. Wait for desktop availability and record owner acceptance separately.

- Run code-review on the final diff. Run ui-review for the main-window persistent error panel, Folder Tree ERRORS, Index, import approval, and Database Setup, including keyboard and accessibility. Check Application, SQL, Presentation, and WPF ownership and inspect all migration and backup compatibility evidence. Use architecture-review if the implementation changed established dependency direction or runtime ownership.
- Use documentation-refresh for the behavior and rule changes. Update business-rules.md, ui-behaviour.md, quality-requirements.md, USER_GUIDE.md, PROJECT_GUIDE.md, and the relevant .agents context. Correct the stale architecture note about remote SQL certificate validation and record the actual storage and backup compatibility decisions.
- Run the full build and non-desktop suite, isolated migration and native restore comparisons, and desktop coverage when authorized. Check process cleanup, git whitespace, and evidence for all nine findings. Remove temporary fixtures after verification. Record any real remote SQL or performance verification gap with its owner and conditions.
- Before closing the plan, give Ruben the final user test instructions below and record the implementation, verification, and owner acceptance status separately. Keep an explicit rollback path for the deployed SQL/backup compatibility choices.

**Verification and exit** All targeted regressions pass, every review finding maps to passing evidence or a documented blocker, and the decision and completion log is current. Record desktop and user acceptance status before release sign-off.

## Final User Test Instructions

Use a disposable Cadenza profile, a new disposable LocalDB catalog for entry/scan tests, a second catalog for restore, and a temporary audio base with the configured SOUNDS & OTHER and BAROQUE genre directories. Make a native backup of the disposable catalog before the destructive tests. Keep the live catalog and live storage paths out of the fixture.

1. In the disposable catalog, create a **Sounds & Other** disc with a title and a track with both Composer and Performed by blank. Create a recognized folder for that displayed Disc ID in the disposable SOUNDS & OTHER root with a disposable FLAC. Refresh until FILES shows it. Move the folder to BAROQUE and refresh from Folder Tree so all required roots are verified.
2. In Baroque, verify the disc appears in Index and the physical file appears in FILES. Open ERRORS and check that the message identifies the disc, destination, and missing credits. Check the composer category for absence of a fabricated group. Add a valid credit through the editor and refresh. Verify the saved genre, destination views, and issue resolution. Repeat across the relevant tier and ALL, including a browser view opened before the refresh.
3. Take a copy of a disposable native backup that has a creditless track. In that copy set the track genre to Baroque with the credits blank, keeping its IDs and backup structure. Select it for replacement in the second disposable catalog. Check that preflight shows the issue before confirmation and that cancelling preserves the catalog. Confirm the replacement and verify success, original IDs and tracks, the repair issue in ERRORS, and Baroque Index visibility. Re-export and restore once more. Check a fixture with an unrecognized genre and confirm the general Music ERRORS fallback when no verified genre applies. With another copy of the backup, replace the file contents with a single opening brace (`{`) and select it for replacement. Verify that Cadenza rejects the unreadable backup before offering confirmation and keeps the restored catalog.
4. In the disposable source catalog, attempt replacement with an empty CSV and then a CSV that contains only its header. Confirm each is rejected with a clear reason. Reopen the catalog and verify its original records, paths, and next disc number.
5. Disable one disposable storage tier and enter its former base for a different enabled tier. Before saving, check that the warning names the path, the previous tier, and the receiving tier. Save and verify Settings marks the request pending restart. Reopen Cadenza, confirm the receiving tier shows that base as effective, and find a known fixture file in its FILES pane. Check that missing rows survive when only inactive or unavailable copies match. Try assigning the same path to two enabled tiers and verify Settings identifies the conflict before save. With the controlled startup fixture, check that the main window stays usable and the error beside the Settings wheel identifies the requested and last committed paths. Change views and search to verify the error remains. Check that the box occupies no space when it has no errors. With one line of red text, check bottom alignment with the wheel. With multiple long messages, check wrapping and scrolling at the height cap. Tab to the panel and scroll with the keyboard. Narrow the sidebar and increase text size to verify the panel remains usable. Take an applied disposable root offline and verify both the panel and FILES report it, then restore access and refresh to verify they clear.
6. Review a disposable incremental import that changes a note and retires an indexed path. Inspect the old and new note values and the exact retirement before applying. In Database Setup, cancel a pending verification and confirm the original settings are still active. Use the automated controlled probes and SQL fault tests for lost acknowledgements and mid-batch filesystem drift.
7. Reset the disposable profile, remove the temporary folders, and drop only the disposable databases after inspecting the test results. Record the user acceptance outcomes, including any case the environment could not exercise.

Post-completion user test: mandatory.

## Completion log

- 2026-11-24 · Created from the full 2.5.0 code review and Ruben's requirements for destination visibility, ERRORS, and nonblocking genre validation during backup restore. Implementation and owner acceptance are pending.
- 2026-11-24 · Clarified Gate A's saved, applied, and failed storage feedback and added matching acceptance checks.
- 2026-11-24 · Recorded Ruben's sidebar panel layout and persistence requirements. Added continued startup browsing after a storage apply failure and dual reporting for offline roots.
- 2026-11-24 · Recorded the hidden empty state, red error text, and the proposed read-only restore preflight with review before replacement.
- 2026-11-24 · Ruben approved Gates C and D.
- 2026-11-24 · Ruben approved Gates A and B. The plan records active tier handovers with a pre-save warning and the structural stop condition for native replacement. All four gates are approved.
- 2026-11-24 · **Stage 0 complete.** Confirmed HEAD be10af0, the single approved active plan, the fixture matrix, and the migration and replacement entry points. The standard filtered non-desktop suite passed 848/848. Only this plan changed. No deviations or open decisions. **No blocking user action.** Next is Stage 1.
- 2026-11-24 · **Stage 1 complete.** CadenzaBackupService rejects zero usable CSV records before replacement, and App reports invalid startup or maintenance input. CadenzaBackupServiceTests now cover zero-byte, blank, and header-only CSV against existing SQL catalog/inventory and numbering, a valid empty native backup, and end-to-end headerless Windows-1252 import. The solution build had zero warnings and errors. The focused CadenzaBackupServiceTests and CadenzaInitializerTests suite passed 46/46. No deviations or new decisions. **No blocking user action.** Next is Stage 2.
- 2026-11-24 · **Stage 2 complete.** AudioFolderTransformationExecutionService rechecks each journaled source and target immediately before mutation. WindowsAudioFolderTransformationInspector checks reparse attributes on files and directories. Added late-inventory and late-collision scenarios plus a disposable LocalDB test that verifies completed, failed, and never-started journal entries and their indexed paths. The solution build had zero warnings and errors. The focused transformation and SQL journal suite passed 30/30. Journal recovery still covers changes in the short interval between inspection and the filesystem move. No deviations or new decisions. **No blocking user action.** Next is Stage 3.
- 2026-11-24 · **Stage 3 complete.** Editor drafts carry fresh portable disc/track IDs, retain a frozen submission when SQL cannot confirm its save, and reload only after verification. DiscRepository recognizes the same insert in fresh contexts. New disc allocation and compound disc edits commit with their inserts. The editor footer explains how to retry. LocalDB verifies post-commit acknowledgement loss, a failed verification followed by retry, stable numbering, and rollback before commit. Editor tests cover preserved payload, saved row selection, discard/reopen, and successive drafts. The solution build had zero warnings and errors. The focused repository, business-rule, and editor suites passed 126/126. **No blocking user action.** Next is Stage 4.
- 2026-11-24 · **Stage 4 complete.** The filtered SQL path index, staged rebinding, stable root keys, and committed startup read support swaps and handovers with retained disabled observations. Scope, intake, scan startup, and filepath display use verified SQL bindings. Settings shows the current paths, warns before a handover, and confirms pending restart. The main-window panel persists storage failures and verified offline warnings beside Settings. A fresh LocalDB catalog, upgrade from 2.5.0, protected downgrade, successful downgrade after resolving duplicates, and a native version 7 round trip passed. Because 2.5.0 rejects all repeated root paths, restore a new backup containing this history with the updated Cadenza reader. The solution build had zero warnings and errors. The focused suite passed 197/197. The desktop layout check remains in Stage 11. **No blocking user action.** Next is Stage 5.
- 2026-11-24 · **Stage 5 complete.** AudioFileLocationRepository checks enabled and available root state plus a verified folder and file before exact-filename retirement. The match uses catalog identity, observed Disc ID, segment, physical track number, and basename. Added LocalDB coverage for disabled, unavailable, unverified, and recovered mirrors and physical workflow coverage for identical filenames in different split parts. The missing segment remains visible in MISSING and prevents a premature genre change. The solution build had zero warnings and errors. The focused storage, workflow, and Folder Tree suite passed 107/107. **No blocking user action.** Next is Stage 6.
- 2026-11-24 · **Stage 6 complete.** All replacement paths use the same read-only preparation and verify the exact file and relevant SQL root bindings before writes. The confirmation shows counts and repair issues. Native versions 3–7 restore identifiable rows with recoverable metadata, and unsafe observations are stored as inert evidence. The SQL catalog and evidence commit together. Original unsupported values and isolated observations re-export in the existing version 7 shape. The snapshot carries both retained and recomputable issues. LocalDB tests covered malformed and changed files, changed SQL roots, missing credits across versions 3–7, an unknown genre, an unsafe path, repair evidence round-trip, and the protected migration downgrade. The solution build had zero warnings and errors. The focused suite passed 109/109. **No blocking user action.** Next is Stage 7.
- 2026-11-24 · **Stage 7 complete.** Verified genre placement and current catalog credits are checked in the same SQL transaction. Blocked moves retain their saved genre and publish durable destination evidence and track repair reasons. SQL receipts return original updated and blocked identities after a lost acknowledgement and preserve the original timestamps. The worker protocol carries bounded issue counts and warnings. The desktop compares snapshots, including on missing terminal acknowledgement, and invalidates once when the first startup publication lacks a comparison baseline. Tests exercised lost returns, unavailable verification, offline evidence, repair, and first or interrupted worker publications. The solution build had zero warnings and errors. The focused suite passed 135/135. Derived placement remains SQL evidence. Restored observations use the existing version 7 payload and require local verification. **No blocking user action.** Next is Stage 8.
- 2026-11-24 · **Stage 8 complete.** Verified pending moves appear in the destination Index with their original catalog identities and saved genre. The conductor view admits a real conductor without a composer, composer views keep their grouping requirements, and general Music keeps a single occurrence. Each Folder Tree exposes scoped ERRORS after FILES and MISSING with Unknown still last in NEW. FILES marks affected physical rows and diagnostic rows can open the exact catalog track while leaving path commands disabled. When the final issue clears, selection returns to the remaining pane. Genre cache changes target relevant views, with current tier membership checked when loading cached rows. The solution build had zero warnings and errors. The focused workflow, editor, cache, and WPF mechanics suite passed 267/267. The shared-intake test now uses a WPF dispatcher to enforce its production thread ownership. Desktop verification remains in Stage 11. **No blocking user action.** Next is Stage 9.
- 2026-11-24 · **Stage 9 complete.** Incremental approval now shows structured old and proposed values from the same mapping used for SQL writes, along with exact local paths for additions, retained evidence, and retirements. Selected details wrap and scroll, including long notes. Review still binds to the source digest, SQL evidence, legacy choices, and durable receipt. The preview flags missing catalog values on skipped or withheld rows while applying the existing strict validation to planned updates. The solution build had zero warnings and errors. The focused suite passed 156/156, including a notes-only update and same-count path replacement before and after apply. **No blocking user action.** Next is Stage 10.
- 2026-11-24 · **Stage 10 complete.** Closing Database Setup cancels its active probe. SQL open, command execution, and row reads receive the token. A delayed success, failure, or cancellation after close cannot change controls or accept settings. A new dialog can verify and accept its connection. The existing modal result and verified connection still gate persistence. The solution build had zero warnings and errors. The focused settings, credential, composition, and WPF suite passed 97/97. Physical Cancel and Escape input remains in Stage 11. **No blocking user action.** Next is Stage 11.
- 2026-11-24 · **Stage 11 non-desktop verification complete.** Applied code-review, architecture-review, ui-review, and documentation-refresh. The review refined keyboard routing for the storage panel, kept cached tier membership checks off the dispatcher, and fixed native re-export of an inert foreign root that shares a local active path. Refreshed USER_GUIDE, PROJECT_GUIDE, INSTALLATION, business rules, UI behaviour, quality requirements, architecture, and decisions. The solution build had zero warnings and errors. The complete non-desktop suite passed 895/895, including disposable upgrade and protected downgrade tests, and EF found no pending model changes. Git whitespace and process checks passed. **User action required.** AGENTS.md requires Ruben to confirm the computer is free before the Stage 11 WPF UI automation and performance collections can run. Desktop layout, physical keyboard input, performance, and owner acceptance are still pending.
- 2026-11-24 · **Stage 11 complete.** After Ruben confirmed desktop availability, ran `Phase2WpfUiAutomationTests` and `Phase3PerformanceSmokeTests` together against the current Debug test build. All 54 WPF automation cases and all seven performance smoke tests passed. Startup reached a usable state in 1.046 s within the 10 s threshold. The six timed UI actions took 71–328 ms within the 3 s threshold. No dotnet, Cadenza, VBCSCompiler, or testhost process remained. Implementation and automated verification are complete. **Owner acceptance is pending** using the disposable-catalog instructions above. SQL compatibility was exercised on disposable LocalDB catalogs. Environment-specific release checks for remote SQL or installed-build performance require a disposable remote catalog or the packaged executable, respectively, and remain with Ruben.
