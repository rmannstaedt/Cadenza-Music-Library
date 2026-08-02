# Library Data Scope Selector

**Status:** Completed  
**Created:** 2026-07-23  
**Last updated:** 2026-07-26
**Owner/context:** Ruben / global catalog data-scope selection

## Related Guidance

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
- Skills: `implementation-plan`, then `plan-runner`, `code-review`, `architecture-review`,
  `ui-review`, and `documentation-refresh`

## Goal

Replace the redundant `Music Library` text above the navigation tree with a persistent, global,
single-choice data selector:

`PRIME | NEW | 2nd SORT | ALL`

The selector determines which catalog discs participate in every ordinary library view, using the
shared last-known SQL filepath snapshot:

- `PRIME` selects discs belonging to the configured `MUSIC` storage root role.
- `NEW` selects discs belonging to the configured staging storage root role, currently identified
  internally as `CD-RIP`, plus catalog discs and unresolved location evidence that have no active
  qualifying location.
- `2nd SORT` selects discs belonging to the configured `LESS GOOD` storage root role.
- `ALL` preserves the current full-catalog behavior.

Switching the selector must not scan the filesystem. Startup scanning and manual Folder Tree
refresh remain the mechanisms that reconcile physical files into the SQL filepath snapshot.

## Non-Goals

- Do not change the configured audio paths or move physical files.
- Do not change scanning, reconciliation, stale-entry cleanup, or startup worker architecture.
- Do not add continuous filesystem monitoring.
- Do not change database schema or create a migration solely for this feature.
- Do not change internal staging identities such as `AudioStorageRootRole.Staging`,
  `StagingBasePath`, stable SQL root keys, backup field names, or persisted Folder Tree pane/view
  keys.
- Do not make backup, import, settings, editing, editor lookup suggestions, or editor file-location
  details scope-dependent.
- Do not close or replace an already-open editor when the selector changes.
- Do not change application versioning or produce an installer as part of this plan.

## Resolved Product Decisions

### Selector labels and storage mapping

| Selector button | Storage membership | User-visible storage label |
|---|---|---|
| `PRIME` | `AudioStorageRootRole.Curated` | `MUSIC` |
| `NEW` | `AudioStorageRootRole.Staging` plus no-active-location fallback | `INCOMING` |
| `2nd SORT` | `AudioStorageRootRole.Secondary` | `LESS GOOD` |
| `ALL` | Entire SQL catalog and all current Folder Tree evidence | Existing labels, with staging shown as `INCOMING` |

`NEW` remains the selector-button text requested by the owner. `INCOMING` replaces the user-visible
storage label `CD-RIP` throughout the application and documentation.

### Qualifying locations

- Only `Known` disc-folder locations are active qualifying locations.
- Their configured storage-root role determines normal selector membership.
- A disc with qualifying locations in more than one role appears in every applicable selector.
- A catalog disc with no active `Known` location in any role belongs to `NEW`.
  This includes a disc with only `Stale` or `Missing` evidence and a disc with no filepath evidence.
- A disc that has at least one active qualifying location is classified only by its active
  location roles. Additional stale or missing records do not also place it into the fallback
  portion of `NEW`.
- `ALL` includes every catalog disc regardless of filepath state.
- All identity matching uses internal `Disc.Id`; `Disc.DiscIndex` remains the user-visible catalog
  identifier and must not become a relationship key.

### Unresolved physical evidence

- In `NEW`, Folder Tree's `Unknown` pane includes all `Unverified`, `Stale`, and `Missing`
  unresolved evidence, even when the associated catalog disc has a known location elsewhere.
- Orphan unresolved evidence with no current catalog `Disc.Id` is also included in `NEW` so it
  remains visible for review and the existing stale/missing cleanup workflow.
- In `PRIME` and `2nd SORT`, orphan unresolved evidence is excluded because it cannot be assigned to
  those scopes.
- In `ALL`, unresolved evidence remains exactly as visible today.

### Folder Tree behavior

- `PRIME` directly displays the `MUSIC` tree without a Folder Tree tab strip.
- `2nd SORT` directly displays the `LESS GOOD` tree without a Folder Tree tab strip.
- `ALL` directly displays one combined collection tree of every known physical role without a
  Folder Tree tab strip. Storage role remains explicit in folder grouping so equal relative paths
  cannot merge.
- `NEW` alone displays Folder Tree tabs, and only `INCOMING` and `Unknown`.
- `INCOMING` contains known staging observations. `Unknown` contains catalog discs without a known
  location plus `Unverified`, `Stale`, and `Missing` folder/file evidence.
- The staging pane header and all related user-visible copy become `INCOMING`.
- Existing grouping, search, refresh, stale cleanup, notes, and exact-row commands remain unchanged
  where applicable. Single-tree surfaces label the full-root action `Refresh view`.

### Location status meaning

- `Known` is the only active qualifying location status.
- `Unverified` is imported backup evidence mapped to this workstation but not yet confirmed by a
  local filesystem scan. It belongs in `NEW > Unknown` until scanning promotes it to `Known` or
  marks it `Missing`.
- `Stale` and `Missing` remain unresolved evidence in `NEW > Unknown`.
- `Forget selected...` remains limited to `Stale`/`Missing`; an `Unverified` row is reviewable and
  refreshable but is not silently made deletable.

### Command targeting

- Ordinary catalog `Play disc`, `List files`, and `Open folder` commands in `PRIME`, `NEW`, and
  `2nd SORT` resolve only within the selected selector's corresponding storage role.
- When multiple eligible occurrences exist in that role, use a stable deterministic ordering and
  choose the first available occurrence.
- Scoped commands must never silently fall back to another storage role.
- A fallback `NEW` disc with no active staging occurrence remains visible, but catalog file/folder
  commands are truthfully unavailable until a suitable staging occurrence exists.
- `ALL` retains the current cross-role target-preference behavior.
- Folder Tree pane commands continue to operate on the exact selected physical row/folder rather
  than the top selector's preferred role.

### Global operations

The following remain full-catalog operations, equivalent to `ALL`, regardless of selected scope:

- backup and restore;
- CSV import and other import/seed flows;
- settings;
- disc and track editing;
- editor lookup suggestions;
- the editor's read-only file-location list.

An open editor remains open and continues to represent its disc if the top selector changes or that
disc leaves the ordinary browser result set.

### Persistence

- Persist the selected data scope in local UI state.
- Existing installations, missing values, and unknown/future values default safely to `ALL`.
- Do not reuse or rename persisted view/category keys.
- Catalog selection memory must be scoped so a row selected under one data scope is not incorrectly
  restored under another.

## Current Architecture And Change Boundary

- Application query services currently return global SQL catalog results. They must remain global
  because editing and lookup consumers intentionally operate as `ALL`.
- `LibraryRowsLoader` owns ordinary browser complete-result loading, atomic publication,
  scope-membership comparison, and row caching. It is
  the Presentation boundary at which catalog rows can be restricted to the selected set of
  `Disc.Id` values without contaminating repositories or editor query APIs.
- `LibraryBrowserViewModel` owns the current catalog view, search, typed jump, selection, counts,
  and cancellation of superseded row loads.
- `FolderTreeWorkspaceViewModel` projects the shared filepath snapshot into its physical and
  `Unknown` panes. It must apply the same disc-membership rules while preserving demand-driven,
  background, generation-checked publication.
- `CatalogDiscAudioTargetResolver` owns ordinary catalog file/folder target resolution and should
  receive explicit scope context.
- `MainWindowViewModel` is the Presentation coordinator for selected scope, persistence, ordinary
  browser reload, Folder Tree scope changes, and command-state refresh.
- `MainWindow.xaml` owns the four adjacent WPF selector controls; no selector logic belongs in
  code-behind.
- The executable composition root continues to own WPF mechanics and concrete wiring.

## Desired End State

1. The selected scope is always visibly apparent and changes with one click.
2. Every ordinary catalog view, its search results, visible count, typed jump, and restored
   selection contain only discs in the selected data set.
3. Folder Tree exposes one direct tree in `PRIME`, `2nd SORT`, and `ALL`; `NEW` exposes only
   `INCOMING` and `Unknown`.
4. Scope changes publish only results for the newest scope and never flash cached/out-of-scope rows.
5. Startup scan completion and manual refresh can move discs between scopes without blocking the UI
   or publishing stale projections.
6. Catalog commands target only the relevant role in scoped modes and keep current behavior in
   `ALL`.
7. Global operations remain global.
8. The user's choice survives restart, with `ALL` as the compatibility default.
9. `CD-RIP` is replaced by `INCOMING` only in user-visible text; stable internal identities remain
   compatible.

## Stage 1 — Introduce And Characterize The Scope Model

**Type:** Application design + pure unit tests  
**Status:** Completed

### Steps

1. Add an Application-owned scope value representing `All`, `Prime`, `New`, and `SecondSort`.
   Keep user-visible labels in Presentation; do not make WPF types part of the Application model.
2. Add a pure scope-classification component that consumes the immutable shared filepath snapshot
   and produces:
   - the included catalog `Disc.Id` set;
   - the selected storage role, when one exists;
   - the unresolved-evidence inclusion rule required by Folder Tree.
3. Centralize the definition of an active qualifying location as `Known` so the
   ordinary browser, Folder Tree, and command behavior cannot drift.
4. Add a membership matrix covering:
   - one active occurrence in each role;
   - one disc active in two or three roles;
   - `Known` and `Unverified`;
   - stale-only, missing-only, no-location, and orphan unresolved evidence;
   - mixed active and stale/missing evidence;
   - active staging membership versus fallback `NEW` membership;
   - every record under `ALL`;
   - internal `Disc.Id` matching when catalog indices differ or could be confused.
5. Confirm the model remains independent of repositories, EF, WPF, filesystem enumeration, and
   mutable view state.

### Acceptance criteria

- One tested rule set determines scope membership for every consumer.
- Scope calculation performs no I/O.
- `ALL` produces the full catalog set.
- Fallback `NEW` membership occurs only when no active qualifying location exists.
- Orphan unresolved evidence is explicitly available to Folder Tree only for `NEW` and `ALL`.

### Stage result

- Added `Application/Filesystem/LibraryDataScope.cs` with the pure scope value, immutable
  membership result, active/unresolved status rules, selected-role mapping, and snapshot
  classifier.
- Added `MusicLibrary.Tests/LibraryDataScopeClassifierTests.cs` with 12 cases covering role
  membership, multiple roles, stale/missing/no-location fallback, mixed active and stale evidence,
  unknown roots, orphan evidence, cross-pane evidence retention, `ALL`, and `Disc.Id` identity.
- Verification:
  `dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName~LibraryDataScopeClassifierTests" /nodeReuse:false -p:UseSharedCompilation=false`
  passed (12 tests).
- Deviations: none.
- Next stage: persist and coordinate selected scope.

**Rollback:** remove the isolated model and tests; no runtime behavior has changed.  
**Stop criteria:** correct membership would require filesystem access, a persistence query inside
the classifier, or relationship matching by `DiscIndex`.  
**Automatic continuation:** Yes.

## Stage 2 — Persist And Coordinate Selected Scope

**Type:** Presentation state + persistence + focused tests  
**Status:** Completed

### Steps

1. Extend `StoredUiState` with a stable serialized data-scope value.
2. Deserialize missing, invalid, or unknown values as `ALL`; preserve compatibility with existing
   settings files.
3. Add selected-scope state to `MainWindowViewModel` with idempotent change handling.
4. On a real scope change:
   - persist the new value;
   - cancel superseded ordinary-browser loading;
   - request the current view again with the new scope;
   - notify Folder Tree workspaces of the new scope without eagerly publishing every inactive
     workspace;
   - refresh catalog command availability and targets;
   - leave settings and open editor state unchanged.
5. Give selection memory a scope-aware identity such as `(scope, view key)` while retaining stable
   persisted view/category keys.
6. Preserve the current view and search text where valid; clear or replace an out-of-scope selected
   row truthfully rather than retaining hidden command context.
7. When the shared filepath snapshot changes after startup completion, manual refresh, or stale
   cleanup, recompute membership once and refresh only consumers whose effective membership or
   active projection may have changed.
8. Preserve the established separation between frequent startup-progress notifications and the
   single terminal filepath-data change notification.

### Acceptance criteria

- Existing settings launch in `ALL`.
- A valid selection survives restart.
- Invalid persisted data cannot prevent startup.
- Scope changes never close an editor or alter editor lookup/file-location scope.
- Location changes update membership without restoring per-root projection churn.

### Stage result

- Added a stable `SelectedDataScope` name to `StoredUiState` and compatibility parsing that maps
  missing, empty, numeric, unknown, or future values to `ALL`.
- `MainWindowViewModel` now loads, exposes, changes, and saves the selected scope while suppressing
  editor-selection prompts during browser reprojection.
- `LibraryBrowserViewModel` now owns explicit scope state, cancels superseded loads on a scope
  change, and keys in-memory row selection by `(scope, view)`.
- Added settings round-trip and compatibility coverage.
- Verification:
  `dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName~JsonUserSettingsStoreTests|FullyQualifiedName~LibraryDataScopeClassifierTests" /nodeReuse:false -p:UseSharedCompilation=false`
  passed (24 tests).
- Deferred planned integration: Folder Tree propagation and terminal filepath-membership refresh
  are implemented with their actual projection behavior in Stage 4 to avoid a temporary no-op
  workspace contract.
- Next stage: make ordinary catalog loading scope-aware.

**Rollback:** ignore/remove the new settings value and run as `ALL`.  
**Stop criteria:** persistence requires renaming existing view keys, scope changes recreate editor
state, or the startup scanner again drives repeated full projections.  
**Automatic continuation:** Yes.

## Stage 3 — Make Ordinary Catalog Loading Scope-Aware

**Type:** Presentation loading pipeline + caching/cancellation tests  
**Status:** Completed

### Steps

1. Add explicit data-scope context to `LibraryRowsLoader` requests and cache identity.
2. Filter ordinary catalog rows by allowed `Disc.Id` at the Presentation loading boundary while
   leaving `MusicLibraryQueryService` and repository results global for non-browser consumers.
3. Apply identical filtering to:
   - cached rows;
   - streamed rows;
   - final rows;
   - search results;
   - visible counts.
4. Ensure visible publication cannot briefly expose rows from another scope.
5. Include scope and filepath-membership generation in cache validity, or invalidate the affected
   cache deterministically when membership changes.
6. Version and cancel requests so a slow result from an earlier scope/search/view cannot overwrite
   the newest selection.
7. Keep fast paths and preloading scope-aware; avoid multiplying eager preload work across all four
   scopes.
8. Verify typed jump, keyboard routing, row selection, scrolling, column rebuilding, and persisted
   column widths operate on the filtered displayed collection without changing their stable keys.
9. Add focused tests for rapid scope switching, scope change during an in-flight stream, atomic
   complete-result publication, search/count correctness, scoped selection memory, and latest-request-wins
   publication.

### Acceptance criteria

- No ordinary browser row outside the selected data set is displayed or targetable.
- `ALL` matches the pre-feature result set and count for every view.
- Rapid selector use produces only the newest scope.
- Editor suggestions and editing queries remain full-catalog.
- Scope filtering does not regress typed jump or persisted column behavior.

### Stage result

- Added scope to `LibraryRowsLoadRequest` and the row-cache identity.
- `LibraryRowsLoader` now filters streamed, final, search, and preloaded rows through the pure
  `Disc.Id` membership set while leaving `IMusicLibraryQueryService` global. Acceptance polish
  replaced transient preview/partial publication with one complete visible result.
- Split filepath-membership invalidation from catalog invalidation so selector and snapshot changes
  do not unnecessarily discard the global SQL catalog cache.
- Browser current-request checks now include scope, preloading is limited to the current scope, and
  terminal/manual filepath changes reload a non-`ALL` browser once.
- Added tests proving stream/count filtering, atomic complete-result publication, cache
  partitioning, and cancellation of a superseded scope load.
- Verification:
  - combined classifier/settings/browser run passed (57 tests);
  - complete `Phase1BProjectionSearchTests` run passed (34 tests).
- Deviations: none.
- Next stage: apply the same membership to Folder Tree with generation-safe background projection.

**Rollback:** force the browser loader to `ALL` while retaining the isolated scope model.  
**Stop criteria:** filtering must be moved into repositories and thereby affects global consumers,
or stale asynchronous results can overwrite current scope.  
**Automatic continuation:** Yes.

## Stage 4 — Apply Scope To Folder Tree Without Reintroducing Startup Lag

**Type:** Folder Tree projection + concurrency/performance tests  
**Status:** Completed

### Steps

1. Pass the selected scope and membership generation into
   `FolderTreeWorkspaceViewModel` projection requests.
2. Filter catalog-backed projection input by the shared included `Disc.Id` set before building pane
   rows.
3. Expose one direct physical tree for `PRIME`, `2nd SORT`, and `ALL`; expose only `INCOMING` and
   `Unknown` tabs for `NEW`.
4. Preserve multiple physical occurrences within the selected role. Combine all known roles under
   `ALL` while keeping storage role explicit in grouping.
5. Scope `Unknown` so it includes:
   - selected catalog discs without a scannable active filepath row;
   - stale/missing evidence for selected fallback discs;
   - orphan stale/missing evidence in `NEW`;
   - all existing unresolved evidence in `ALL`.
6. Keep Folder Tree selection, search, notes, stale-entry deletion, exact-row Play/Open behavior,
   manual `Refresh tab`, and comprehensive Music-category Folder Tree behavior intact.
7. Reuse immutable background preparation and generation checks so:
   - projection work stays off the WPF dispatcher where established;
   - only the newest scope/snapshot generation is published;
   - inactive workspaces are not eagerly materialized;
   - a late scope projection cannot reactivate Folder Tree or replace another view;
   - one scope change does not fan out repeated large WPF collection replacements.
8. Add tests for pane retention, multi-role occurrences, scoped `Unknown`, orphan cleanup visibility,
   scope changes during background preparation, and terminal startup-scan membership changes.

### Acceptance criteria

- The selector exposes only the Folder Tree surface appropriate to its scope.
- `NEW` provides the requested cleanup visibility for stale/no-location material.
- Manual refresh remains a supplement to the once-per-startup scan.
- Folder Tree opening and selector changes remain responsive with production-scale data.
- No recursive dispatcher repost, per-root projection churn, or eager inactive-workspace
  publication is reintroduced.

### Stage result

- Folder Tree workspaces now accept explicit data scope, capture it with each background projection,
  reject late results from older scopes, and avoid publishing stale projections when reactivated.
- Catalog rows, physical rows, disc-only rows, and unresolved rows share the Application membership
  result. Scoped modes expose one role-specific tree, `ALL` exposes one combined known tree, and
  `NEW` exposes only `INCOMING` and `Unknown`.
- `NEW` retains all `Unverified`/stale/missing evidence in `Unknown`, and scoped manual refresh passes only
  participating catalog discs while retaining existing root-scan semantics.
- Main-window scope changes propagate to all workspaces; only active or detached prepared panes
  rebuild, preserving demand-driven inactive workspaces.
- Added Folder Tree tests for pane retention, multi-role occurrences, scoped `Unknown`, orphan stale
  cleanup visibility, and manual refresh membership.
- Verification:
  - complete `FolderTreePresentationTests` run passed (30 tests);
  - the added scoped-refresh test passed.
- Deviations: none.
- Next stage: make catalog Play/List/Open resolution role-correct.

**Rollback:** keep Folder Tree in `ALL` while ordinary catalog filtering remains isolated.  
**Stop criteria:** scope projection blocks the dispatcher, stale generations can publish, or the
existing stale cleanup workflow becomes inaccessible.  
**Automatic continuation:** Yes.

## Stage 5 — Make Catalog File/Folder Commands Role-Correct

**Type:** Command resolution + unit/ViewModel tests  
**Status:** Completed

### Steps

1. Extend `CatalogDiscAudioTargetResolver` with explicit selected-scope context.
2. For `PRIME`, `NEW`, and `2nd SORT`, consider only eligible active occurrences in the scope's
   storage role.
3. Define and test stable deterministic ordering within a role before selecting the first
   occurrence.
4. Retain existing cross-role preference ordering for `ALL`.
5. Disable catalog `Play disc`, `List files`, and `Open folder` when a visible fallback `NEW` disc
   has no eligible staging occurrence; do not fall back to another role.
6. Keep Folder Tree commands bound to the exact selected row/folder.
7. Ensure `List files` navigates only when its scoped target can be represented truthfully in the
   corresponding Folder Tree pane.
8. Refresh `CanExecute` and target resolution when scope or filepath membership changes.
9. Add resolver and MainWindow tests for multiple locations in one role, multiple roles, fallback
   `NEW`, unavailable targets, and unchanged `ALL` behavior.

### Acceptance criteria

- Scoped catalog commands never open or play from the wrong root role.
- The same multi-role disc can resolve differently under different selectors.
- No-target fallback discs remain visible with truthful disabled commands.
- Folder Tree exact-row behavior is unchanged.

### Stage result

- `CatalogDiscAudioTargetResolver` now accepts explicit data scope.
- Scoped resolution filters by the selected storage role and active `Known` state,
  retains deterministic root/folder/file ordering, and prohibits cross-role fallback.
- `ALL` retains the previous reveal eligibility and preference ordering.
- Main-window catalog Play/List/Open command resolution passes the selected scope; Folder Tree
  exact-row commands remain untouched.
- Added resolver tests for all three scoped roles, no cross-role playable fallback, fallback folder
  behavior, stale rejection in scoped mode, and unchanged `ALL`.
- Verification:
  `dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName~CatalogDiscAudioTargetResolverTests" /nodeReuse:false -p:UseSharedCompilation=false`
  passed (6 tests).
- Deviations: none.
- Next stage: add the four-button WPF surface and user-visible `INCOMING` rename.

**Rollback:** disable scoped catalog commands rather than permit cross-role targeting.  
**Stop criteria:** command correctness would require probing the filesystem during scope changes,
or a scoped command can silently target another role.  
**Automatic continuation:** Yes.

## Stage 6 — Add The Four-Button UI And Rename Staging Display Text

**Type:** WPF UI + accessibility + compatibility audit  
**Status:** Completed

### Steps

1. Replace the left-sidebar `Music Library` text with four adjacent single-choice controls:
   `PRIME`, `NEW`, `2nd SORT`, and `ALL`.
2. Bind controls to `MainWindowViewModel` state through MVVM; add no business behavior to
   `MainWindow.xaml.cs`.
3. Use a true single-choice WPF pattern with:
   - a clearly visible selected state;
   - keyboard navigation and activation;
   - logical tab order;
   - automation names/IDs;
   - sufficient hit targets and contrast;
   - no clipping at the supported minimum window width and text scaling.
4. Keep navigation-tree layout stable below the selector.
5. Replace user-visible staging text `CD-RIP` with `INCOMING` in:
   - Audio Storage Folders settings;
   - Folder Tree pane header;
   - tooltips, status/error copy, dialogs, and accessible names;
   - relevant documentation and user instructions.
6. Audit every `CD-RIP` occurrence and classify it before editing. Preserve internal/configuration,
   SQL, migration, backup, serialized, stable-key, and default physical-path occurrences required
   for compatibility.
7. Do not rewrite historical migrations or model snapshots merely to alter display text. If a
   runtime root display name is synchronized from a catalog definition, update that current
   display source without changing its stable key.
8. Add XAML mechanics and ViewModel tests for exclusivity, selection visibility, keyboard behavior,
   default state, accessible labeling, and persistence binding.

### Acceptance criteria

- Exactly one selector is selected at all times.
- Switching requires one click and the active data set is unmistakable.
- The controls fit the existing sidebar and supported accessibility scaling.
- No user-visible `CD-RIP` label remains where the staging role is being named.
- Existing settings, databases, backups, paths, migrations, and pane-state persistence remain
  compatible.

### Stage result

- Replaced the redundant sidebar title with adjacent `PRIME`, `NEW`, `2nd SORT`, and `ALL`
  `RadioButton` controls bound to four contained asynchronous ViewModel commands.
- Added visible selected, hover, keyboard-focus, and disabled states; automation names/IDs, tooltips,
  one-choice grouping, equal sizing, and a wider safe sidebar minimum.
- Added ViewModel selection booleans and command-state refresh while busy.
- Changed current user-visible staging labels to `INCOMING` in root definitions, genre and All Music
  Folder Tree panes, Audio Storage settings, Quick Reference, tooltips, and accessible names.
- Preserved `CdRip` root keys, `StagingBasePath`, physical `CD-RIP` path defaults, scripts, database
  identities, historical migrations, backup/configuration compatibility, and persisted pane keys.
- Updated UI automation text expectations and added XAML mechanics tests for selector semantics and
  staging display-label hygiene.
- Verification: combined WPF mechanics, Folder Tree, storage configuration, resolver, and settings
  run passed (92 tests).
- Deviations: none.
- Next stage: review, documentation refresh, full build/test verification, and production UI
  acceptance instructions.

**Rollback:** restore the header text and force `ALL`; do not roll back by changing stable internal
identities.  
**Stop criteria:** display renaming requires a breaking key/configuration change, or the selector
cannot remain accessible at supported window sizes.  
**Automatic continuation:** Yes.

## Stage 7 — Review, Documentation, And Full Verification

**Type:** Review + documentation + regression verification  
**Status:** Completed

### Steps

1. Run focused unit and Presentation tests after each implementation stage.
2. Use `code-review` to inspect membership edge cases, cache identity, cancellation, command
   targeting, settings compatibility, and exception handling.
3. Use `architecture-review` because the feature spans Application policy, global query behavior,
   Presentation projection, WPF state, and shared filepath runtime state.
4. Use `ui-review` for selector mechanics, accessibility, truthful command availability, Folder
   Tree behavior, layout stability, and loading responsiveness.
5. Apply accepted findings and rerun affected focused tests.
6. Use `documentation-refresh` to update:
   - user-visible behavior and storage naming;
   - business rules for scope membership and `NEW` fallback;
   - architecture/context decisions;
   - current progress and handoff state.
7. Run `git diff --check`.
8. Run the required solution build:

   ```powershell
   dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false
   ```

9. Run the complete non-UI suite:

   ```powershell
   dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false
   ```

10. Warn the owner and wait for desktop availability before running
    `Phase2WpfUiAutomationTests`, `Phase3PerformanceSmokeTests`, or any unfiltered suite containing
    them.
11. Check for and stop only leftover `dotnet`, `MusicLibrary`, or `VBCSCompiler` processes clearly
    created by the verification run.
12. Complete the manual acceptance matrix below with production data.
13. Move this plan to `completed/` only after automated and owner-facing acceptance criteria pass.

**Rollback:** revert by coherent stage, preserving any independently valid test or documentation
corrections.  
**Stop criteria:** required build/non-UI tests fail, High/Critical review findings remain, `ALL`
differs from the current catalog, or startup responsiveness regresses.  
**Automatic continuation:** Automated review and verification may continue automatically; owner
desktop availability and production-data acceptance remain explicit gates.

### Interim result

- Code review found and corrected:
  - stale/missing evidence from a disc with another active role incorrectly entering fallback
    `NEW`;
  - orphan missing-file evidence being excluded when its unmatched folder row was active;
  - persisted scoped startup briefly lacking truthful filepath-membership readiness;
  - overlapping scope/snapshot refreshes racing editor-selection prompt suppression;
  - production DI constructing `LibraryRowsLoader` without the shared snapshot provider;
  - scope preload querying before membership was ready.
- Architecture review confirms the pure policy remains in Application, global query/repository
  behavior remains unchanged, Presentation owns only scoped projection/state coordination, and no
  WPF behavior moved into code-behind.
- UI review confirms a true one-choice accessible selector, truthful pending status, retained
  Folder Tree panes, scoped command availability, and generation-safe background publication.
  Production-size layout, text scaling, and live responsiveness remain in the owner acceptance
  matrix.
- Documentation refresh updated the user guide, stable behavior/quality rules, architecture,
  durable decision record, project/installation guides, progress, and handoff.
- The first complete non-UI run exposed pending EF model changes because the display rename had
  changed seeded model data. The persistence configuration now retains historical `CD-RIP` seed
  text while startup synchronization applies current `INCOMING` display text to live roots; no
  migration is required. All four migration-chain tests then passed.
- Verification so far:
  - focused post-review coverage passed (120 tests);
  - migration-chain coverage passed (4 tests);
  - complete non-UI suite passed (472 tests);
  - required solution build passed with 0 warnings and 0 errors;
  - `git diff --check` passed (line-ending conversion warnings only).
- The owner later confirmed desktop availability; current Phase 2/Phase 3 results are recorded
  below. Production-data acceptance remains the final gate.
- Owner production review then exposed a Stage 4 behavior error: a scoped Folder Tree projected
  nonselected-role occurrences of an included disc. Stage 4 was corrected so scoped physical panes
  are role-local and nonmatching panes are empty; `ALL` remains unchanged. The focused Folder Tree
  suite passes (31 tests). Source and installer metadata were bumped to 2.3.0 before the correction,
  as requested. Combined Folder Tree/WPF/version coverage passes (75 tests), the complete non-UI
  suite passes (472 tests), and a lock-isolated solution build passes with 0 warnings and 0 errors.
- The owner then removed the redundant physical tab layer: direct `MUSIC`, direct `LESS GOOD`, and
  one combined `ALL` tree have no tab strip; only `NEW` keeps `INCOMING | Unknown`. `Unverified`
  was confirmed as imported-but-not-locally-checked evidence and is reclassified from active to
  `NEW > Unknown`, including evidence for a disc known elsewhere; it remains non-forgettable.
- The correction builds only the visible projection for each scope so the combined `ALL` tree does
  not duplicate hidden role/Unknown row construction during startup. Direct trees use
  `Refresh view`; the two `NEW` tabs retain `Refresh tab` and detach/reattach behavior.
- Fresh review found and corrected the hidden-projection performance duplication and a brief
  old-scope publication window during scope switching. No High/Critical code, architecture, or UI
  review findings remain.
- Fresh verification:
  - focused classifier/Folder Tree/target/selection coverage passed (53 tests);
  - required complete non-UI suite passed (474 tests);
  - required solution build passed with 0 warnings and 0 errors;
  - `git diff --check` passed (line-ending conversion warnings only).
- The owner confirmed desktop availability. The complete Phase 2 WPF automation suite passed
  (41 tests), and the Phase 3 performance smoke suite passed (7 tests). Verification corrected
  stale automation assumptions rather than product behavior: direct Folder Tree surfaces
  synchronize on their published grid/loading controls, combined `ALL` folder headings include
  the storage role, the navigation-tree test establishes its starting selection/focus, and the
  real-scale `Unknown` measurement selects `NEW` before switching between `INCOMING` and
  `Unknown`. No test-created `dotnet`, `MusicLibrary`, or `VBCSCompiler` process remained.
- Remaining gate: owner production-data acceptance using the matrix below.
- Owner acceptance then identified two ordinary-grid startup redraws. The first was visible preview
  plus partial-batch publication immediately before the complete result. The later redraw was the
  terminal startup-scan snapshot event unconditionally reloading every scoped catalog view.
  `LibraryRowsLoader` now publishes one complete result, remembers visible-request per-scope Disc-ID
  membership, and lets `LibraryBrowserViewModel` ignore an unchanged snapshot notification before
  cancelling any current work. A real membership change still invalidates and reloads.
- Acceptance-polish verification passes: focused browser/loader coverage 39/39, complete non-UI
  508/508, solution build with 0 warnings/errors, complete Phase 2 WPF 44/44, and Phase 3
  performance 7/7. The owner's immediate production-data impression is positive and release 2.3.4
  was requested. On 2026-08-02 the owner declared all outstanding acceptance actions closed; the
  broader production-data acceptance matrix is therefore accepted and the plan is complete.

## Verification Strategy

### Focused automated coverage

- New pure data-scope classifier tests.
- `CatalogDiscAudioTargetResolverTests`.
- `JsonUserSettingsStore`/stored UI state compatibility tests.
- `LibraryRowsLoader` complete-result publication, streaming, membership comparison, cache,
  search, cancellation, and latest-result tests.
- `LibraryBrowserViewModel` selection-memory, typed-jump, and scope-switch tests.
- `FolderTreePresentationTests`, including scoped `Unknown` and stale cleanup.
- Main-window coordination and command-availability tests.
- WPF/XAML mechanics tests for radio-button semantics, keyboard routing, and accessibility.
- Existing startup-scan notification and Folder Tree responsiveness regressions.

### Manual production-data acceptance

1. Start from an existing settings file with no scope value and confirm `ALL` is selected.
2. Establish an `ALL` baseline for representative views, searches, counts, and the combined Folder
   Tree.
3. Select each scope and confirm representative catalog discs and counts:
   - curated-only material under `PRIME`;
   - active staging material under `NEW`;
   - secondary material under `2nd SORT`;
   - the full baseline under `ALL`.
4. Confirm unverified, stale-only, missing-only, no-location, and orphan unresolved evidence appear
   under `NEW > Unknown`; confirm only stale/missing rows can be forgotten.
5. Confirm unresolved evidence from a disc known elsewhere remains visible in `NEW > Unknown`
   without making that disc a fallback `NEW` catalog result.
6. Confirm a disc stored in multiple roles appears in every applicable selector, but each scoped
   Folder Tree shows only the occurrence(s) from its selected role; `ALL` shows one combined tree.
7. For a multi-role disc, verify catalog Play/List/Open uses the selected scope's role and `ALL`
   retains its existing preference.
8. Verify a fallback `NEW` disc with no staging target has disabled file/folder commands.
9. Exercise search, typed jump, keyboard navigation, row selection, scrolling, and view switching
   in every scope.
10. Open a disc editor, change scope so the disc leaves the browser, and confirm the editor stays
    open with global suggestions and all retained file locations.
11. Restart and confirm the selected scope is restored; corrupt/unknown stored scope values must
    fall back to `ALL`.
12. Launch while Folder Tree is restored, switch scopes and views during startup scanning, and
    confirm the UI stays responsive and publishes only current results.
13. Reorganize test files while the app is open, run manual `Refresh view` (or `Refresh tab` in
    `NEW`), and confirm membership and command targets update once reconciliation completes.
14. Confirm Settings and Folder Tree say `INCOMING`, while the configured staging path and existing
    state remain intact.
15. Return to `ALL` and confirm the original baseline is restored.

## Final User Test Instructions

**Prerequisites/setup**

- Close any older Music Library instance.
- Launch the current build at
  `bin\Debug\net10.0-windows\MusicLibrary.exe` against the normal workstation database and audio
  storage settings.
- Let the one startup filepath scan finish for the most conclusive status checks; navigation and
  selector switching must remain responsive while it runs.
- Choose a few known examples from `MUSIC`, `LESS GOOD`, and `CD-RIP`/INCOMING, plus one stale,
  missing, unverified, or location-less catalog entry when available.

**Actions and expected success**

1. In `ALL`, note a representative catalog count/search and open `Music\folder tree`. Expect the
   complete catalog and one combined known-location tree whose folder headings preserve the
   storage role.
2. Select `PRIME`. Expect every ordinary view/search and the direct Folder Tree to contain only
   catalog discs/physical rows with known `MUSIC` evidence.
3. Select `2nd SORT`. Expect the same role-local behavior for `LESS GOOD`, with no `MUSIC` or
   INCOMING physical occurrence leaking into Folder Tree.
4. Select `NEW`. Expect Folder Tree to show exactly `INCOMING | Unknown`: known staging evidence
   under `INCOMING`, and location-less plus unverified/stale/missing evidence under `Unknown`.
   `Forget selected...` must enable only for stale/missing evidence, never for unverified evidence.
5. For a disc present in more than one role, confirm it appears in every applicable selector and
   that Play/List/Open uses only the selected role. In `ALL`, expect the established
   `MUSIC` → `LESS GOOD` → staging preference.
6. Choose a fallback `NEW` catalog disc with no known staging occurrence. Expect its catalog
   file/folder commands to remain disabled rather than falling back to another role.
7. Open an editor, switch to a scope that excludes its disc, and verify the editor stays open with
   global lookup suggestions and all retained file locations.
8. Restart once and verify the selected scope is restored. Return to `ALL` and confirm the original
   count/search baseline is restored.
9. In Settings and Folder Tree, expect the staging role to read `INCOMING`; the configured physical
   path may still be named `CD-RIP`, and no stable root/configuration identity should change.
10. During startup scanning, rapidly switch scopes and ordinary views. Expect immediate input
    response, no old-scope row flash, and only the newest selection to remain visible.

**Expected failure/safety result**

- A scoped Folder Tree must never show a physical occurrence from another storage role.
- Unverified evidence must remain visible and refreshable under `NEW > Unknown` but not deletable.
- Fallback `NEW` catalog entries must not acquire Play/List/Open targets from `MUSIC` or
  `LESS GOOD`.
- No selector change should scan, move, rename, create, or delete physical audio files.

**Where to inspect**

- The selected top-left scope button, ordinary result rows/count, Folder Tree heading/status and
  tabs, command enabled state, Settings audio-root labels, and the detached editor's file-location
  list.

**Cleanup/reset**

- Leave the selector on the preferred persisted scope, or return it to `ALL`.
- No filesystem cleanup is required. Use manual `Refresh view`/`Refresh tab` only if files were
  deliberately reorganized during the test.

Post-completion user test: mandatory.

## Risks And Mitigations

- **Transient data leak through visible or cached results:** include scope and filepath generation in load
  identity and apply the same filter before every publication path.
- **Late asynchronous overwrite:** cancel and generation-check ordinary and Folder Tree work; only
  the newest scope may publish.
- **Startup responsiveness regression:** preserve worker-process scanning, terminal-only location
  change notification, background projection, and demand-driven inactive workspaces.
- **Incorrect fallback membership:** centralize and test the exact `Known`-only active rule;
  mixed active-plus-stale evidence must not trigger fallback.
- **Wrong command root:** make scope explicit in the resolver and prohibit cross-role fallback
  outside `ALL`.
- **Global-operation contamination:** keep Application query services global and filter only the
  ordinary browser/Folder Tree projections.
- **Editor disruption:** keep editor lifetime and lookup/file-location data independent of selector
  changes.
- **Stable-key breakage:** treat `INCOMING` as display text only and audit every `CD-RIP`
  occurrence before changing it.
- **Selection confusion:** key selection memory by scope and clear invalid current selections.
- **Duplicate-disc misunderstanding:** model membership as a set of catalog IDs while deliberately
  retaining multiple physical occurrences in Folder Tree.
- **Unresolved evidence lost from cleanup:** explicitly include all unresolved evidence in
  `NEW` and preserve all evidence in `ALL`.
- **Excess memory/CPU from four scope caches:** avoid eager all-scope preloading and invalidate
  bounded caches when filepath membership changes.

## Decision Gates

The owner has resolved the product behavior needed to begin implementation. No pre-implementation
decision gate remains.

Implementation must pause for owner direction only if repository evidence contradicts one of these
assumptions:

- the top button is `NEW`, while the underlying user-visible storage/pane label is `INCOMING`;
- editor lookup suggestions and the editor file-location list both remain global;
- unresolved orphan evidence belongs in `NEW` for review/cleanup even though it has no catalog
  `Disc.Id`;
- a fallback `NEW` disc without an active staging occurrence has disabled catalog file/folder
  commands rather than cross-role fallback.

## Completion Criteria

- All seven stages are complete.
- Automated focused, build, and complete non-UI verification pass.
- Required UI/performance testing is run only with owner-confirmed desktop availability and passes.
- Production-data acceptance confirms correct membership, command targeting, persistence,
  accessibility, and startup responsiveness.
- `ALL` demonstrably preserves the current application dataset and behavior.
- Documentation and durable context describe the implemented rules.
- No stable internal `CD-RIP`/staging identity or persisted view key has been unintentionally
  renamed.
