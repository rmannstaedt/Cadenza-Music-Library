# Cadenza architecture hardening

| | |
| --- | --- |
| Status | Active |
| Created | 2026-11-22 |
| Last updated | 2026-11-22 |
| Owner and context | Ruben · Follow-up to the full-solution architecture review |
| Baseline | `a40ab2d` on `dev-version-2` · source version 2.4.7 |
| Execution | Planning only · implementation begins on an explicit request |

## Goal

Make catalog writes, filepath reconciliation, folder recovery, and incremental import agree about what was observed, approved, and committed. Preserve the five production projects, the WPF interaction model, and SQL Server as the live store. Keep the startup worker isolated and make its application boundary small enough to test with the packaged executable.

## Non-goals

- Additional installed executables, new production projects, continuous filesystem watching, or a general-purpose job framework.
- Persisted catalog-track-to-FLAC associations, redesigned catalog navigation, renamed view/category keys, or new folder naming conventions.
- Changing the installer identity or replacing a release artifact as part of this plan. Release packaging and acceptance have their own checkpoints.

## Read first

- `AGENTS.md`, `README.md`, `docs/PROJECT_GUIDE.md`, `docs/business-rules.md`, `docs/quality-requirements.md`, `docs/ui-behaviour.md`, `docs/INSTALLATION.md`, and `docs/USER_GUIDE.md`.
- `.agents/context/architecture.md`, `.agents/context/decisions.md`, and the architecture, coding, and UI mechanics standards. The completed 2026-07-22 architecture remediation plan records the existing workstation and snapshot decisions.
- Use `plan-runner` on this file under the repository’s established `.agents/implementation-plans/active/` path. Use `code-review`, `ui-review`, `architecture-review`, and `documentation-refresh` at the stages specified below.

## Preserved contracts

- `Disc.Id` remains the internal primary key. `Disc.DiscIndex` remains positive, unique, and editable through the existing explicit editor action. Track relationships continue to use `Disc.Id`. Disc-level metadata stays on the disc.
- SQL replacement and catalog batch edits remain atomic. Windows-1252 CSV remains a seed/recovery input. Native versions 3–6 and legacy filenames remain readable for full restore. Existing settings keys, installer AppId, and migration IDs remain compatible.
- Keep the stable logical audio-root keys, tier ordering and meanings, disabled-tier history, and the current workstation’s physical path configuration. Backup import stays SQL-only and preserves the receiving workstation’s root bindings.
- Retain `ALL`, limiting-tier confidence rules, on-demand Folder Tree, complete-result catalog publication, grouped virtualization, selection/current-cell behavior, detached panes, and accessibility contracts. Browsing and view switching use existing SQL/in-memory evidence.
- Keep explicit approval, deterministic fail-fast execution, durable intent, and verified SQL reconciliation for folder renames. Recovery inspects and reconciles evidence. A reversal is a new reviewed operation. Managed notes and Windows playback retain their existing scope and explicit invocation.

## Confirmed on-disk workflow

The audio folders and files are the source for physical contents and placement. SQL owns catalog discs, catalog tracks, and the last-known index of the disk. In folder names, Disc ID means the user-visible `DiscIndex`. Scans use it to resolve the existing internal SQL `Disc.Id`.

| Owner action | Expected reconciliation |
| --- | --- |
| Move an intact disc folder | Keep its Disc ID and contents. The next successful scans of the configured source and destination roots record the new occurrence and reconcile the old one under the existing missing and relocated-file rules. A failed or unavailable source scan leaves its last-known evidence. |
| Split a disc folder | Name the parts with the same Disc ID and distinct suffixes such as `0123a` and `0123b`. Record each folder and its files separately under the same catalog disc. |
| Copy a folder to create a separate disc | Create the new catalog disc in Cadenza and name the copied folder with the new Disc ID. If scanned before it is renamed, a copied folder that still carries the original Disc ID is observed under the original catalog disc. Once the new ID is present in SQL and on disk, refresh its destination to associate the independent copy. |

Folder Tree follows the configured physical genre root. An intact move from `BAROQUE` to `CLASSICAL` moves the occurrence to the Classical Folder Tree. Ordinary catalog genre views continue to use the track genres saved in SQL. A change of storage tier can also affect the existing tier filters. Scans preserve catalog identities, metadata, and tracks across these physical changes.

## Findings and ownership

| Finding | Current seam | Target owner and stage |
| --- | --- | --- |
| A scan can reconcile pre-rename evidence after a verified move | Separate scan and rename gates in the desktop and worker | Application coordinates conflicting operations. Infrastructure implements the workstation lock and transactional reconciliation. Stages 1–2 |
| Recovery and reverse can rebind to a new physical root | Root synchronization precedes recovery, which reconstructs paths from the current root | Application verifies the journaled identity and absolute paths. Infrastructure persists binding changes and inspects only approved Windows paths. Stage 2 |
| Incremental import can update a different track at a reused number | SQL allocates from remaining track numbers. Import uses a numeric pair as portable identity | Application defines matching and conflict policy. Infrastructure persists portable identity and the backup representation. Stage 6 |
| Import can apply a different file or diff from the one previewed | WPF passes a path twice. Infrastructure replans and returns first-attempt counts across retry | Application owns the approved plan. Infrastructure verifies it and records the committed outcome in SQL. Stage 5 |
| A location snapshot can mix committed SQL states | Separate root, catalog, folder, and file queries | Infrastructure materializes one consistent read. Stage 3 |
| Snapshot updates and committed operation outcomes diverge | Separate refresh calls and Presentation notifications | Application publishes a versioned read state and a separate refresh outcome. Presentation subscribes once and applies current results. Stage 4 |
| Worker progress transports inventories and can decode on WPF | Full scan results accumulate inside every progress state | Application emits summaries. The executable owns the protocol, worker lifecycle, and dispatcher handoff. Stage 7 |
| A known folder in a different physical genre can appear unmatched or be missed by Refresh selected | The physical pane follows the root key, while the catalog title and selected-disc lookup are restricted to the workspace genre | Presentation resolves known occurrences by internal Disc ID and retains the selected physical root for refresh. Stage 8 |
| Host and Folder Tree responsibilities are concentrated | Production/worker/test wiring and diagnostics in App. Projection mixed with pane lifecycle | Executable composes runtime modes. Infrastructure implements SQL diagnostics. Presentation owns a pure Folder Tree projector and the existing workspace lifecycle. Stage 8 |
| SQL browse preview duplicates dormant policy. Root seeds derive identity from live defaults | Unused preview APIs and computed EF seed values | Retain the active streaming path. Infrastructure freezes historical migration seed values. Stage 9 |
| Shared root settings assume a single writable profile. SQL secrets and certificate trust need an explicit policy | Session-only instance gate and per-user connection string settings | Stages 1 and 10 apply the writer and SQL sign-in decisions. Stage 11 updates the operator documentation. |

## Decisions and stage gates

| Decision | Status | Consequence |
| --- | --- | --- |
| Writer topology | Confirmed on 2026-11-22. One writable Cadenza workstation profile per SQL catalog. | SQL Server may be remote. Stage 1 enforces the supported ownership at startup and serializes the desktop/worker operations. Multiple writable profiles would require different root ownership and concurrency guarantees. |
| Physical moves, splits, and copies | Confirmed on 2026-11-22. | Reconcile these through the filepath index while the catalog remains independently editable. Folder Tree follows the physical genre root. |
| Structural edits during incremental import | Confirmed on 2026-11-22. Flag Disc ID changes and track reassignments for manual handling. | Use permanent IDs to identify the same disc or track. Incremental import skips the flagged changes and their dependents. A reused track number cannot overwrite a different track. |
| SQL sign-in hardening | Confirmed on 2026-11-22. | Stage 10 protects saved passwords with Windows and validates certificates by default for new remote connections. Keep an explicit choice for self-signed deployments. |

Begin with Stage 0 when asked to implement. Stage 6 follows the confirmed import policy and the compatibility and rollback checks below.

## State and transaction boundaries

| State | Lifetime and authority |
| --- | --- |
| Catalog, root configuration projection, and location rows | SQL commits own durability. Root scans hold a workstation operation lock from observation through reconciliation. Readers can continue against committed data. |
| External disk changes | Folder moves, splits, and copies become visible as their configured roots are successfully scanned. Catalog edits and filesystem operations remain separate actions. |
| Cadenza folder rename | The journal entry is started before the Windows move. After that marker, an unverified outcome retains recovery evidence. Completion and verified location reconciliation commit together. |
| Approval | A rename or import preview is read-only and binds one set of evidence to an explicit action. A later change that affects the approved result requires a new preview. |
| Shared filepath read model | One successful SQL read produces a single versioned snapshot. Consumers use that version throughout their projection. A failed refresh leaves the published version available. |
| UI requests | Workspace, editor, browse, and positioning generations continue to guard asynchronous completion. A snapshot event carries data, not authority to change focus, selection, or the active view. |
| Worker session | The interactive host starts a single child after showing the main window. Progress is transient. SQL is the source for observation rows and the journal is the source for rename outcomes. |

## Risks and release boundaries

- Use only disposable Windows folders, settings profiles, and SQL databases for automated and manual verification. Use controllable completion gates to interleave operations and simulate connection loss. Measure the worker at representative inventory size and with a slow root.
- Keep schema changes additive where possible. Capture an upgrade fixture with existing identities, location statuses, journal entries, and local settings. Rehearse rollback with the prior binary and a pre-upgrade SQL backup before release. New backup formats and protected credentials need an explicit compatibility and recovery path.
- Preserve the previous complete catalog projection during failed refresh or worker exit. Report durable success, partial success, and ambiguous filesystem evidence using their actual outcomes. Commands that depend on disputed evidence must fail safely.
- For an upgraded catalog, retire earlier writers before enabling write access. The profile guard governs cooperating Cadenza runtimes. Direct SQL edits and older binaries lack it.
- Each stage ends with a clean focused verification, review of its affected contracts, and an entry in the completion log. A failed integrity, compatibility, or acceptance check pauses the affected stage. Successful independent stages can continue where the dependencies below allow it.

## Staged implementation

### Stage 0 · Confirm baseline and characterize the risks

**Type and scope** Verification. Inspect existing startup, scan, editor, backup, and journal tests. Record the current solution build, non-UI suite, worker payload size, and representative startup/Folder Tree timings. Record the approved decisions above and recheck that no active plan overlaps this work.

**Work and checks**

- Use isolated SQL databases and temporary roots with two legitimate names for the same disc, split-disc observations, and pre-existing rows and journal entries. Exercise both the production service paths and the isolated UI-test composition.
- Capture the pre-fix cases in the stages where they will be corrected. Use controllable signals at enumeration, commit, worker exit, and publication rather than waiting a fixed duration.
- Record current v3–v6, CSV, storage-root migration, and installer compatibility fixtures. Preserve any pre-existing working-tree changes.

**Exit and rollback** Baseline evidence and fixture requirements are recorded. This stage leaves production behavior unchanged and can continue automatically into Stage 1.

### Stage 1 · Establish one writer and serialize conflicting filesystem and SQL work

**Type and scope** Implementation and integration testing. `App.xaml.cs`, startup and worker placement, `AudioLocationScanService`, `AudioLocationScanBatchGate`, folder execution, root synchronization, catalog/backup writes that change location evidence, and Infrastructure coordination.

**Work**

1. Preserve the current and legacy interactive instance gates. Use a Windows-local, per-user profile identity held outside roaming configuration. Bind the SQL catalog write role to that profile in a small durable record. Claim the record atomically on first adoption under a short database-scoped application lock. Existing bound catalogs must pass a read-only admission check before any new schema change. Serialize creation of the claim for an empty or previously unbound catalog. Check an existing claim before migrations, root synchronization, recovery, or import can change a bound catalog. A second profile gets actionable feedback without changing the catalog or its roots. The worker shares the admitted profile. A remote SQL server remains supported. A workstation transition uses a reviewed transfer or a full native backup into a new catalog, with unresolved journal work handled at the original workstation first.
2. Put admission for conflicting location operations at the Application use-case boundary. Implement a Windows exclusive file-handle lock in a fixed, local profile directory shared by the desktop and its worker. The handle must cover each root scan from observation through SQL reconciliation, and each rename or recovery batch from revalidation through its final journal transition. Root synchronization, stale-location cleanup, replacement/import, and catalog mutations that rebind or invalidate location evidence must use the same admission. A catalog-wide location lock is intentional because reconciliation can clean up observations across roots. Acquire it once per operation and release it on cancellation, failure, or process exit.
3. Make waiting cancellable on the interactive side and expose a busy explanation from the use case. Leave browsing and independent edits responsive. Validate the observed root binding again before applying a scan result. Keep database transactions around SQL work only. If SQL is lost after a physical action starts, retain its journal evidence and release the operation only into the recovery path. A surviving worker still holds the same exclusion until it releases the handle or exits. Stage 7 adds private parent admission and bounded child shutdown.

**Verify** Interleave a held scan observation with a rename and assert that the old source cannot be resurrected. Exercise inverse ordering, repeated requests, manual refresh, operation cancellation, interrupted rename, worker death, competing startup and maintenance modes, SQL aliases to the same catalog, and second-profile refusal. Include a real two-process lock test with temporary profiles/roots. Existing catalog commits without location effects remain responsive. Run the solution build and focused scan, journal, repository, and startup tests.

**Exit and rollback** Code review the participating write paths and prove they share the same admission. Stop for any path that can bypass it. Roll back code before deployment by reverting this stage. After a catalog claim is deployed, use the tested pre-upgrade recovery procedure for that catalog. Record the single-writer and worker rules for Stage 11. Continue automatically after the checks pass.

### Stage 2 · Bind observations and rename journals to the physical root

**Type and scope** Implementation and integration testing. `CadenzaInitializer`, `AudioStorageRootSynchronizer`, scan reconciliation, `AudioFolderTransformationExecutionService`, journal persistence, and Folder Tree recovery status.

**Work**

1. Normalize and compare the physical binding for each stable root key. Retain the root row and historical observations on disablement. When the path changes, retire trusted evidence from the old binding atomically and clear or separate its current scan health. A successful scan of the new binding is what restores `Known` status and action eligibility. Re-enabling the same binding retains the existing history contract.
2. Revalidate the journaled absolute source and target paths, root key, catalog identity, observed Disc ID, and inventory evidence for recovery and reverse. Use the absolute paths already present in old journal entries. A matching relative path or matching inventory at a different root is insufficient. Keep the original paths and evidence when a root is disabled, remapped, unavailable, or inconsistent with SQL. Publish an actionable recovery state and leave affected mutations disabled while browsing remains available. Check for unresolved journal entries before scans, replacement, or other writes can discard their SQL evidence.
3. Separate a positively failed move from an unavailable or ambiguous verification. Recover a proven target and its SQL observation transactionally. Preserve the existing rule that recovery never starts pending moves or repeats a move. Report reconciliation conflicts where the UI can show the original operation and retry read-only recovery after the owner restores access. Permit reversal only from a verified completed journal with matching physical and catalog evidence.
4. Preserve scan reconciliation for owner-managed disk changes. Associate occurrences by the numeric Disc ID and store each root, relative path, and segment suffix. An Explorer move may occur outside Cadenza’s lock. Treat observations as last-known until the relevant roots have been scanned successfully.

**Verify** Add temporary-root and LocalDB scenarios for source/target copies with identical inventories, remap, disable and re-enable, cancel before the move and after it, post-move SQL failure, restart, and reverse. Verify both a journal entry that can be recovered and an ambiguous entry that leaves filesystem and unrelated SQL rows intact. Include the older journal and root sync tests. Add an intact `BAROQUE` → `CLASSICAL` move with the destination scanned first and with the source scanned first. Cover an unavailable source as well. Verify a split with distinct suffixes and a copied folder before and after it receives a newly created Disc ID. Inspect persisted catalog identities, track values and counts, genre, and filepath observations after each scan. Run the build and targeted tests.

**Exit and rollback** Complete code review and check operator-facing status. Stop if a remap inherits trusted evidence or recovery can advance an uncertain journal. Keep the tests and prior schema usable through the stage checkpoint. Record origin/binding semantics and recovery guidance for Stage 11. Continue automatically after the checks pass.

### Stage 3 · Make a location snapshot one consistent SQL read

**Type and scope** Implementation and LocalDB integration testing. `AudioFileLocationRepository.LoadSnapshotAsync`, the existing retry helper, snapshot models, and repository tests.

**Work** Read roots, tracks, disc folders, and files in one fresh-context retry attempt and one consistent transaction. Begin with a short, read-only serializable transaction and focused SQL projections, matching the backup consistency precedent. Materialize detached data within the transaction and build the model outside it. If contention misses the documented performance budget, measure one-statement projections or database-supported transaction-level snapshot isolation before proposing a deployment change. Keep the existing last successful state available on a failed read.

**Verify** Pause after the folder query and start an independent writer inserting, deleting, or moving observations. Prove each published read corresponds to a single SQL state and contains its file parents. Add cancellation and retry coverage, and exercise enabled/disabled roots and large-catalog reads. Run the build and repository tests, and compare lock duration and load time with the baseline.

**Exit and rollback** Proceed with one verified isolation strategy. Request a deployment decision only if a SQL option or permission change is genuinely necessary. This stage has an independent code rollback. Record the consistency guarantee for Stage 11. Continue automatically once it is demonstrated.

### Stage 4 · Publish one snapshot version and preserve durable outcomes

**Type and scope** Implementation, refactor, and UI review. `AudioLocationSnapshot`, `AudioLocationSnapshotPublisher`, scan/edit/backup/rename/forget orchestration, `AudioLocationPresentationService`, browser, editor, and Folder Tree listeners.

**Work**

1. Assign the version in the same atomic swap as the successfully loaded state. Publish a typed notification containing that version and state only after the swap. Isolate observers. Keep WPF dispatcher delivery in the outer layer and retire the independent success version maintained by Presentation.
2. Route post-commit refresh through the existing publication boundary. Startup and manual scan batches publish once per completed batch or explicitly committed partial batch. Catalog save, replacement, incremental import, rename, and cleanup report their durable result together with any refresh warning. Repositories stop at persistence. The WPF adapter and ViewModels render the outcome.
3. Keep browse membership and complete-result publication checks, avoid refreshing every inactive prepared workspace immediately, and ensure an activated or detached workspace can observe the latest version. Preserve accepted selections and editor focus when a same-version notification or an unchanged projection arrives.

**Verify** Commit an edit, import, or rename while a pane has already been prepared, leave or detach the pane, and revisit it. Assert that rows, actions, and status reflect the committed state. Inject failed, cancelled, and successful refreshes and a throwing observer. A verified rename retains its completed result and reverse eligibility when SQL-to-view refresh fails. Test supersession and ordinary view membership without depending on event timing. Run the build and publication, editor, browser, and Folder Tree tests.

**Exit and rollback** Review the commit-to-view trace and remove old duplicate success notifications in the same stage. Revert the publication changes together if the contract regresses. Record the commit/publication semantics for Stage 11. Continue automatically after checks pass.

### Stage 5 · Bind incremental import to the approved plan and the committed result

**Type and scope** Implementation, migration, and integration testing. Incremental import planning and execution, `ICadenzaBackupService`, `CadenzaBackupService`, the SQL retry boundary, and `WpfLibraryBackupActions`.

**Work**

1. Put prepare and apply orchestration in an Application use case. Infrastructure decodes/parses the backup, reads the SQL baseline, and applies changes inside a transaction. WPF chooses the file and displays the approved changes.
2. Prepare a read-only plan from an immutable validated input and its content digest. Describe exact additions, updates, skips, conflicts, and affected disc inventories. Capture existing record identities and the SQL evidence that affects the approved plan. On apply, check the input digest and execute the captured payload. Revalidate the exact changes under a serializable write transaction and the Stage 1 admission rule. A material difference returns a stale-preview result with no writes and requires fresh approval.
3. Insert an operation ID and committed result in a small receipt table within the same transaction as the applied changes. After an uncertain commit, look up that operation and its plan signature with a fresh context. Return the committed counts when the receipt exists. Revalidate the original approval before retrying an uncommitted attempt. Store no payload, source pathname, credentials, or notes in the receipt. Surface an indeterminate outcome if the receipt cannot be checked, and keep it distinguishable from a rollback or completed import.
4. Keep export and full replacement under their existing durable contracts. Publish after a committed incremental apply using Stage 4. Maintain the rule that inventory is applied once per participating disc inside the same SQL transaction.

**Verify** Test approval cancellation, substituted source bytes, changed target rows or inventory between preview and apply, two competing previews, lost acknowledgement after commit, rollback before a retry, and re-submission of the same approval. Verify effective changes and reported counts directly in LocalDB. Preserve transaction, CSV, and legacy backup tests.

**Exit and rollback** Review the failure matrix with `code-review`. The additive receipt migration and rehearsed backup rollback are the checkpoint. Stop if apply can commit any result that differs from the approved changes. Document the approval and retry behavior in Stage 11. Continue automatically into Stage 6 once verification passes.

### Stage 6 · Make incremental interchange identity durable

**Type and scope** Implementation, migration, and compatibility testing. `Disc`, `Track`, EF model and migrations, creation/edit/delete and move paths, backup document and codec, import planner/applier, and preview.

**Work**

1. Add immutable portable IDs for discs and tracks, with unique SQL constraints and a migration that assigns one ID per existing row. Generate IDs once for new entities and preserve them through retry. Keep numeric IDs, ordering, timestamps, and foreign keys intact. Cover creation through ordinary editor saves, selection edits, CSV/legacy replacement, and native restore.
2. Write the next native format, version 7, with both portable IDs and the existing catalog numbers. Preserve the IDs on full restore to a new SQL database. Keep v3–v6 full restore and CSV import assigning IDs to legacy rows. Validate duplicate, missing, and inconsistent IDs before mutation. An older client cannot import v7, so keep the pre-upgrade backup usable with the pre-upgrade binary.
3. Match v7 entities by portable ID and apply the existing newer-timestamp rule to eligible changes. Report an occupied number assigned to a different portable ID as a conflict and keep the existing record intact.
4. For v3–v6 incremental import, keep readable previews and additions where identity is unambiguous. Treat an existing numeric match or a claimed legacy parent as unverified. Show current and incoming evidence and require explicit mapping/approval for an overwrite or addition to an existing disc. Default unresolved matches to skip and show their reasons. This retains a migration path without assuming independently upgraded databases share identity.
5. Flag a Disc ID change or a track’s reassignment to another disc for manual handling. Show the current and incoming Disc IDs and the applicable track in the preview. Exclude the flagged change and its dependent catalog and filepath-inventory changes from the apply plan. Independent additions and newer metadata updates remain eligible. Handle structural edits explicitly in the editor or full-restore workflow. Absence from an incremental backup never authorizes deletion.

**Verify** Migrate a representative v6-era SQL fixture and confirm counts, primary and foreign keys, timestamps, observations, and portable-ID uniqueness. Export a common v7 baseline to two databases and exercise deleted/reused numeric positions, renumbering, moves, conflicting destination numbers, final-track moves, and idempotent re-import. Assert that the preview flags renumbers and reassignments, including a last-track move, and that applying the preview leaves those catalog rows and their filepath observations intact. Confirm that eligible independent changes still commit and that a different portable ID at a reused track number is reported as a conflict with the existing track preserved. Test independently upgraded databases, v3–v6 and CSV full restore, and the legacy incremental review path. Inspect the stored target rows and location evidence. Run the build, migration, import/backup, and editing suites.

**Exit and rollback** Use `code-review` and an architecture check for the new durable format and identity rules. Before applying migrations outside a fixture, rehearse restoring the pre-upgrade SQL database and its v6 backup. Save an example v7 round trip as test evidence. Record accepted semantics and upgrade instructions in Stage 11. Continue automatically after the approved behavior is verified.

### Stage 7 · Make startup worker progress compact and supervised

**Type and scope** Implementation and integration testing. `AudioLocationStartupScanService`, worker protocol and launcher, Application result types, parent publication, and Folder Tree root diagnostics.

**Work**

1. Send a versioned start/progress/terminal protocol with root key, counts, status, and issue deltas. Send each completed root summary once, with bounded messages for issue details. Preserve root issue rows and totals. SQL holds the physical inventory throughout. Load just configured roots in the worker for the startup batch and remove its redundant full snapshot reads.
2. Run pipe reads, decoding, supervision, and terminal SQL materialization outside the WPF dispatcher. Use the existing scheduler for coalesced background-priority UI notifications. Preserve one snapshot publication after the worker is terminal, with scan failure and refresh warning represented independently.
3. Tie the worker to its parent using a private startup channel and a Windows process lifetime mechanism. Prefer a kill-on-close job established before granting worker execution. Use a bounded shutdown path that cancels and confirms termination, including failure to launch or loss of the parent. The child opens only the parent-selected catalog/profile and has no standalone startup or migration capability. Use the same packaged executable and a fixed worker flag. Connection secrets never travel in arguments or progress messages.

**Verify** Test a full 54-root synthetic batch with a representative number of physical rows. Progress size should depend on root summaries and issue details, with no folder/file observation arrays in the payload. Exercise malformed, duplicate, missing-terminal, nonzero-exit, cancelled, and orphaned-worker cases. Run an actual parent/child harness against isolated settings and LocalDB, and verify one terminal publication, root issue fidelity, bounded shutdown, continued navigation, and release of Stage 1 admission. Run the build and targeted startup, IPC, and presentation tests.

**Exit and rollback** Keep the in-process launcher seam for targeted tests. Review packet compatibility for a packaged parent and its same-version worker. This stage can be reverted independently before shipping a new executable. Record protocol and shutdown behavior for Stage 11. Continue automatically after verification.

### Stage 8 · Narrow production composition and Folder Tree projection

**Type and scope** Refactor and cross-genre Folder Tree correction with UI and architecture review. `App.xaml.cs`, `Startup/`, database setup/diagnostic adapters, `FolderTreeWorkspaceViewModel`, and existing presentation/architecture tests.

**Work**

1. Keep role selection and lifetime in the WPF executable. Give the interactive host, worker, maintenance arguments, and UI-test composition explicit registration paths with shared configuration and only genuinely common adapters. Resolve production registrations in a test that substitutes disposable endpoints. Move the direct import-encoding SQL diagnostic to an Infrastructure service and keep the existing switch and output. Extract SQL connection probing only where it is needed by the setup/security work, keeping dialog and feedback behavior in WPF.
2. Extract a pure Folder Tree projector that takes the versioned state, immutable workspace/scope definition, and captured root issues. It produces ordered pane rows and display summaries. The existing workspace retains pane creation, preparation and generation checks, refresh/preview commands, selection, and detach/reattach. Keep WPF collection-view and viewport work at the existing UI boundaries.
3. Resolve a known physical row’s catalog title by its `CatalogDiscId` using the complete snapshot. Resolve **Refresh selected** from the selected physical root and disc identity, even when the catalog track genre differs from the root genre. Keep the existing genre-scoped catalog-gap projection for **Unknown** and the existing tier constraints.
4. Preserve one main window and the existing shared DataGrid positioning. Preserve all AutomationIds, selection routing, persisted keys, pane grouping, and focus behavior. Existing command switches and installer entry points still resolve.

**Verify** Compare production role registrations and ensure worker/test mode cannot resolve unintended interactive or live mutation services. Build all configurations used in normal development. Run architecture tests, Folder Tree scope/group/order and delayed projection scenarios, and WPF mechanics tests that avoid desktop input. Include a prepared hidden pane, detached pane, and reusable control with a changed data context. Verify a cataloged Baroque disc beneath the Classical root appears with its catalog title in Classical Folder Tree and can be refreshed there. Its SQL track genre and ordinary catalog view membership should remain as saved.

**Exit and rollback** Review the composition and projection changes as two independent commits. Revert just the affected extraction if behavior diverges. Update the role diagram and ownership summary in Stage 11. Continue automatically after `architecture-review` and `ui-review` checks pass.

### Stage 9 · Remove the unused preview path and freeze historical root seeds

**Type and scope** Cleanup in two reviewable commits. `ICadenzaQueryService`, `ILibraryViewRowSource`, `CadenzaQueryService`, `EfCoreLibraryViewRowSource`, preview-only DTOs and fixture APIs, and `AudioFileLocationModelConfiguration`.

**Work**

1. Recheck production references. Remove only the unused catalog preview query and its exclusive types, tests, and fake members. Keep the Music Index stream, normal filtering, full projection, preload, and cancellation behavior. Keep tests that still protect active semantics.
2. Replace computed EF historical seeds with an immutable Infrastructure-owned mapping matching the current model snapshot’s root IDs, keys, values, and ordering. Runtime configuration and root synchronization remain driven by `AudioGenreStorageCatalog`. Historical migration files already applied to user databases stay intact.

**Verify** Run browse, startup, projection, and migration tests and the solution build. Compare the EF model with the migration snapshot and prove this cleanup produces no root seed inserts, deletes, or updates. Fresh and upgraded databases retain the same FK identities and runtime root configuration.

**Exit and rollback** Revert either cleanup independently if a shipping caller or seed difference is found. Document the active query route and seed ownership in Stage 11. Continue automatically after the focused verification passes.

### Stage 10 · Protect stored SQL credentials and validate remote certificates by default

**Type and scope** Security implementation and verification. `DatabaseSetupWindow`, `CadenzaConfiguration`, `UserConfigurationWriter`, connection resolution for interactive/worker/maintenance and design-time tooling, and the configuration tests.

**Work**

1. Keep Windows Authentication as the default. Use an Infrastructure Windows credential adapter with DPAPI `CurrentUser` protection for the password when SQL Authentication is selected. Persist only sanitized connection settings and the protected value, with an atomic configuration rewrite. Keep other settings and compatibility keys intact. All runtime modes use the same resolver under the intended Windows user. A wrong-user or missing secret returns a setup error.
2. Migrate existing saved plaintext passwords only after successful protection and a verified read-back. Make the migration restartable and preserve the previous valid file on failure. Keep the former installation’s settings file subject to the existing preservation contract. If a legacy copy can still contain a password, show the owner where the exposure remains and describe rotation or cleanup in the guide. Application logs, worker output, backups, setup messages, and test output must exclude credentials.
3. For new remote connections, enable encryption and validate the server certificate by default. Keep the LocalDB setup path and the existing explicit self-signed compatibility option. Preserve explicit settings on existing connections and require a deliberate choice in Database Setup to bypass verification for a new remote connection. Avoid changing the service account or requiring a new runtime project.

**Verify** Test existing integrated/security keys, legacy plaintext upgrade, repeated upgrade, a failed write/protection, the wrong Windows user context, and a startup worker reading the migrated profile. Assert the saved connection string excludes the plaintext password. Test SQL builder options and verify a trusted remote certificate and an explicitly authorized self-signed test connection in an isolated SQL fixture when available. Run the build and configuration, backup/packaging, and startup tests.

**Exit and rollback** Review secrets and certificate handling with `code-review`. If rolled back after migration, preserve the protected settings and use Database Setup to reconfigure the earlier binary as needed. Keep any live remote SQL validation that requires an environment visible as acceptance evidence. Update the installation and user guides in Stage 11. Continue automatically after scoped tests and review pass.

### Stage 11 · Verify the integrated changes and refresh the documentation

**Type and scope** Verification, review, and documentation. All six solution projects, release artifact readiness, and the documents listed below.

**Work and checks**

- Re-run the full dependency and production-role review, the focused data-integrity scenarios, and the complete non-UI suite. Run FlaUI and performance collections only after the owner confirms the desktop is free. Record baseline comparisons for worker message volume, startup navigation, scoped catalog loads, Folder Tree and editor transitions, and cancellation/shutdown.
- Use `documentation-refresh` for `README.md`, the project and installation/user guides, business rules, UI behavior, quality requirements, and `.agents/context/` architecture, decisions, progress, and handoff where affected. Explain the writer ownership and workstation transfer, original-root recovery, snapshot consistency and warnings, compact worker events, the physical move/split/copy workflow, import identity and compatibility, and remote SQL security. Update the old progress description and the explicit filesystem action allowlist.
- Rehearse the schema/config upgrade and rollback in an isolated copy using real fixtures. Label any separately requested installer as a candidate until the owner’s acceptance scenarios pass. Retain previous releases and the existing installer identity. Record commands, actual results, remaining limits, and any environment-dependent checks.

**Exit and rollback** Complete `architecture-review` and `code-review` against the final change. Use `ui-review` on the affected flows. Implementation can complete after the required automated gates and reviews. Owner acceptance follows the instructions below. Deployment rollback uses the tested prior binary and pre-upgrade data/configuration recovery procedure, with any new catalog edits accounted for before restore.

## Verification commands and acceptance evidence

Run from the solution root after meaningful code changes. Use narrower fully qualified filters during stages, then run the full non-UI command for the integrated checkpoint.

```powershell
dotnet build "Cadenza Music Library.slnx" /nodeReuse:false -p:UseSharedCompilation=false
dotnet test tests\Cadenza.Tests\Cadenza.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false
git diff --check
```

Run `Phase2WpfUiAutomationTests` and `Phase3PerformanceSmokeTests` only after notifying the owner and receiving confirmation that the desktop is free. Record the target executable, seed data, test filter, counts, and timings for each run. After full or UI suites, check for test-created `Cadenza`, `dotnet`, and `VBCSCompiler` processes using the repository rules.

| Required scenario | Evidence to retain |
| --- | --- |
| Startup scan and rename contend across processes | Gate order, verified target, durable journal state, and SQL observations after release and restart |
| A journal refers to an old or unavailable root | Original bound paths, precise recovery status, unchanged unrelated SQL rows and disk inventory |
| SQL commits between snapshot queries | One coherent returned state, no orphan file models, and measured lock/load cost |
| Commit succeeds before display refresh fails | Completed durable result, warning, prior published version retained, later publication to prepared and detached panes |
| Backup content or SQL baseline changes after preview | Stale-plan result, zero unapproved writes, and a new preview required |
| Commit acknowledgement is lost | One durable receipt, one effective import, and truthful counts on retry |
| Owner moves, splits, or copies an audio folder | Results in the relevant Folder Tree views, stable catalog track counts and genre after a move or split, and separate catalog IDs after creating the copy |
| A disc is renumbered, a track is reassigned, or a track number is reused | Manual-handling entries for structural changes, a conflict for a reused number assigned to another track, and before/after SQL assertions for both skipped and independently applied rows |
| Real worker transport and shutdown | Bounded progress payload proportional to root summaries/issues, one terminal publication, and no surviving child or lease after exit |
| Upgrade and sign-in migration | Old backups restore, existing references and settings survive, SQL password is protected, appropriate certificate options are enforced |

## Final User Test Instructions

**Prerequisites** Use a disposable Windows account or VM and two isolated SQL catalogs, such as `Cadenza_Architecture_A` and `Cadenza_Architecture_B`. Keep the existing installed profile and audio roots outside the exercise. Have an existing native backup that is safe to use as fixture data, a few copied FLACs in temporary genre folders, and the test candidate built from all stages. Retain a pre-upgrade backup of the fixture catalogs.

1. **Startup and contention.** In Database Setup select catalog A. In **Settings → Audio storage folders**, point an enabled tier at the temporary base and restart. During the startup scan, switch between the Music index, a limiting tier, and Folder Tree. Attempt a folder conversion while its conflicting scan is still active. Expect responsive navigation and an accurate wait or busy message. Once the scan releases the lock, perform a reviewed rename. Check the new folder name on disk and the target observation in Folder Tree after refresh or restart.
2. **Recovery and reverse.** Use the isolated integration fixture to stop after the physical move and before SQL reconciliation. Restart with the original binding and verify a completed journal and one reconciled target. Repeat with the configured root changed to a temporary copy. Verify the recovery message identifies the original binding and leaves the copy untouched. Restore access to the original binding and use the planned recovery action. Preview and explicitly perform reverse only from the completed journal.
3. **Snapshot and editor continuity.** Prepare Folder Tree, detach a pane where supported, then edit a catalog record associated with those rows. Save and return to Folder Tree. Verify the current rows and selected scope, retained keyboard focus, and accurate action availability. Use the failure fixture to verify that a successfully committed rename still shows a completed result plus a refresh warning. Reopen or refresh to verify eventual display of the committed state.
4. **External folder changes.** On temporary roots, move an intact folder from `BAROQUE` to `CLASSICAL`. Refresh the destination and source views after startup scanning finishes. Verify the same Disc ID and catalog title in Classical Folder Tree, use **Refresh selected** on that row, and confirm the ordinary catalog genre is unchanged. Split a second fixture into two suffixed folders under the same Disc ID and verify both occurrences. Copy another fixture, use **New disc** to assign it a new Disc ID, and name the new folder accordingly before refreshing. Verify the two copies use distinct catalog discs.
5. **Import identity and approval.** Export a post-upgrade baseline from A and restore it in B through **Settings → Replace library from file**. In A, change metadata, change a Disc ID, and move a track. Export again. In B, open **Settings → Import new or modified library data**. Verify that the preview flags the changed Disc ID and reassigned track for manual handling. Confirm the preview and verify that eligible independent edits apply while the flagged changes leave B’s records in place. Use the reused-number fixture to verify that the existing track remains intact and the preview explains the conflict. Repeat a preview with altered test input and confirm the stale-plan response leaves B unchanged. Try restoring a v3–v6 fixture into a separate disposable catalog and inspect the legacy incremental preview before applying anything.
6. **Writer ownership and SQL setup.** From a second disposable Windows profile, try setting up the already bound test catalog. Verify an explanatory refusal and unchanged root configuration. With the owning profile, verify Windows Authentication with LocalDB. Where a remote test server is available, set up SQL Authentication, restart, and verify the credential works and the saved connection string contains no password. Exercise the certificate validation default and the deliberate self-signed compatibility selection on that server.
7. **Cleanup.** Close the disposable app and confirm its worker has exited. Remove only the fixture SQL catalogs, temporary roots, and test settings/profile after reviewing the results. Keep the baseline backup and the acceptance evidence if a candidate will be packaged.

Post-completion user test: mandatory.

## Technical references

- [SQL Server transaction isolation](https://learn.microsoft.com/en-us/sql/t-sql/statements/set-transaction-isolation-level-transact-sql)
- [EF Core connection resiliency and uncertain commit verification](https://learn.microsoft.com/en-us/ef/core/miscellaneous/connection-resiliency#transaction-commit-failure-and-the-idempotency-issue)
- [SQL Server application locks](https://learn.microsoft.com/en-us/sql/relational-databases/system-stored-procedures/sp-getapplock-transact-sql)
- [Windows file sharing modes](https://learn.microsoft.com/en-us/dotnet/api/system.io.fileshare?view=net-10.0) and [Windows job objects](https://learn.microsoft.com/en-us/windows/win32/procthread/job-objects)
- [Windows DPAPI through ProtectedData](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.protecteddata) and [SQL client certificate validation](https://learn.microsoft.com/en-us/sql/connect/ado-net/encryption-and-certificate-validation)

## Completion log

| Date | Stage | Result |
| --- | --- | --- |
| 2026-11-22 | Planning | Mapped findings to stages and verification. Implementation and runtime tests await a request to execute the plan. |
| 2026-11-22 | Owner clarification | Recorded intact moves, suffixed splits, and new Disc IDs for copied folders. Added the cross-genre title and refresh regression and scoped the separate SQL import decision. |
| 2026-11-22 | Stage 6 decision | Owner approved flagging Disc ID changes and track reassignments for manual handling during incremental import, with protection against overwrites from reused track numbers. |
