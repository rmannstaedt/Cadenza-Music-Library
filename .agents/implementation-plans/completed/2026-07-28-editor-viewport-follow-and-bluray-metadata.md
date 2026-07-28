# Editor Viewport Follow And Blu-ray Audio Metadata

**Status:** Completed  
**Created:** 2026-07-28  
**Last updated:** 2026-07-28  
**Owner/context:** Ruben / editor-to-browser continuity and Blu-ray audio metadata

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

Implement two editor improvements:

1. While a single disc is being edited from a browser view that visibly contains that disc, keep
   useful context for that disc in the browser throughout the edit session. After a track save,
   select and reveal the saved track while showing as many rows from its disc as the viewport
   reasonably permits, preferring the later/bottom disc rows when all rows cannot fit. Transfer
   that follow context to a newly created disc when appropriate.
2. Treat `blu-ray` as audio-format-metadata-capable media, using the same lossless/lossy editor
   behaviour and persistence rules already used by `file`.

## Non-Goals

- Do not attempt to diagnose, remove, merge, or automatically prevent duplicate catalog tracks.
- Do not alter catalog sorting, grouping, search text, selected data scope, navigation view, or
  active filters merely to reveal an edited disc.
- Do not make an edited disc visible when it is absent from the current browser projection.
- Do not apply viewport follow to an Edit Selection operation spanning multiple discs.
- Do not add an independent scrolling framework or duplicate the existing
  `DataGridPositioningCoordinator`.
- Do not use fixed elapsed delays, dispatcher-pass counts, or scheduler-turn assumptions.
- Do not change database schema, backup format, domain enum values, or migrations.
- Do not expand the current codec, sample-rate, bit-depth, or bit-rate choice vocabularies.
- Do not change application versioning or create an installer as part of this plan.

## Resolved Product Decisions

### Editor viewport follow

- A disc counts as shown when at least one displayed data row with its internal `Disc.Id`
  intersects the current ordinary result-grid viewport. A group heading alone does not count.
- Opening a single-disc editor while that disc is shown starts a viewport-follow session.
  Single-disc Edit Selection may participate; selection across several discs does not.
- A user may scroll, select another row, sort, search, or otherwise adjust the view without taking
  over while at least one row of the edited disc remains shown.
- The user takes over only when a user-originated view change settles with no row from the edited
  disc shown. Once taken over, that editor session does not automatically re-arm if the user later
  returns to the disc.
- Temporary disappearance caused by application-controlled reload, collection replacement,
  virtualization, layout, or positioning is not user takeover.
- When an edited track is saved and follow remains active, the saved row is selected and shown.
  The viewport should show as many rows of that disc as possible and, when not all fit, prefer the
  later/bottom rows while retaining the saved row.
- The existing browser order remains authoritative. The feature positions the viewport; it does
  not reorder rows or flatten groups.
- Starting a new-disc draft from a followed disc preserves the follow opportunity. When the new
  disc is first saved, follow transfers to the new internal `Disc.Id` if that disc is present in
  the current projection.
- If the saved track/disc is excluded by the current scope, search, category, or view, the browser
  is not changed to reveal it and no viewport jump occurs.
- Closing the editor ends the follow session. Existing selection restoration and editor
  unsaved-change prompts remain authoritative.

### Blu-ray audio metadata

- `file` and `blu-ray` both expose the complete audio-format section.
- Selecting either capable medium with no format selected defaults Format to `Lossless`, matching
  current File behaviour.
- `Lossless` exposes Sample rate and Bit depth and clears Codec and Bit rate.
- `Lossy` exposes Sample rate, Codec, and Bit rate and clears Bit depth.
- Switching between `file` and `blu-ray` preserves compatible audio metadata.
- Switching from either capable medium to `CD` clears Format, Sample rate, Bit depth, Codec, and
  Bit rate.
- The existing editable lookup controls, allowed-value validation, and persistence fields are
  reused. No new Dolby/DTS-specific choice values are introduced by this plan.

## Current State And Change Boundary

### Editor/browser continuity

- `DiscEditorWorkspaceViewModel` already reports each successful save through
  `reloadRowsAndSelectAsync(discId, trackId)`.
- `MainWindowViewModel.ReloadRowsAndSelectFromEditorAsync` coordinates the save reload and
  suppresses treating the saved selection as an unrelated editor-selection change.
- `LibraryBrowserViewModel.ReloadRowsAndSelectAsync` reloads the current projection and restores
  the exact `LibraryRowIdentity` when it remains visible.
- `MainWindow` receives `SelectedRowRestored` and delegates positioning to
  `LibraryRowsGridViewManager`.
- `LibraryRowsGridViewManager` and `DataGridPositioningCoordinator` already own generation-safe,
  event-driven WPF realization and positioning. The follow feature belongs at this WPF mechanics
  boundary because viewport visibility is not ViewModel or Application state.
- Current positioning ensures the saved row is visible but does not retain an editor-session
  follow contract or optimize the surrounding viewport for the saved row's disc.

### Blu-ray metadata

- `Disc`, `DiscEditorModel`, backup payloads, repository mappings, and persistence already contain
  Format, Sample rate, Bit depth, Codec, and Bit rate.
- `DiscEditViewModel.IsFileMedia`, the editor section visibility, and
  `DiscMediaMetadataRules.NormalizeFileMetadata` currently treat those values as File-only.
- The durable project decision and user documentation explicitly say Blu-ray clears those fields;
  those documents must change with the implementation.

## Desired End State

1. Saving tracks during a followed single-disc edit keeps the saved track and useful same-disc
   context visible without undoing deliberate navigation away from that disc.
2. Small user scrolls do not disable follow merely because the viewport changed.
3. A user who moves completely away is never pulled back by a later save in the same editor
   session.
4. Automatic reload and virtualization never falsely count as user takeover.
5. New-disc creation transfers follow from the preceding shown disc to the saved new disc when the
   current projection can display it.
6. Blu-ray discs can edit, validate, save, reload, back up, and restore the same format-dependent
   audio metadata as File media.
7. CD retains the current clearing behaviour.

## Behavior-Preserving Boundary

- Keep MVVM/Application/persistence responsibilities unchanged.
- Keep internal identity based on `Disc.Id` and `Track.Id`, never `DiscIndex`.
- Preserve existing editor commands, save atomicity, validation, look-ahead behaviour, focus,
  unsaved-change prompting, and detached-window ownership.
- Preserve result-grid grouping, sorting, selection, typed jump, keyboard navigation, column
  rebuilding, width persistence, and pointer-cancellation semantics.
- Preserve data-scope filtering and the rule that editor data operations are global while the
  browser projection remains scoped.
- Preserve existing File lossless/lossy behaviour and CD metadata clearing.
- Preserve backup compatibility and existing database contents.

## Risks And Mitigations

- **False user-takeover detection during reload:** only evaluate takeover after a user-originated
  interaction and a settled current layout; never infer it from collection replacement alone.
- **Programmatic positioning mistaken for user scrolling:** keep explicit follow-session and
  positioning generations so scroll/layout events caused by the coordinator cannot cancel follow.
- **Virtualized rows make visibility uncertain:** query realized row bounds through the existing
  WPF view manager and treat uncertain/transient realization as neither proof of visibility nor
  proof of user takeover until the relevant layout/request settles.
- **Grouped views have variable header/row space:** derive the candidate viewport from displayed
  row order, then use the existing coordinator for measured, event-driven realization and
  confirmation. Do not assume a fixed number of rows or fixed timing.
- **Late save/reload completion overwrites newer navigation:** bind every follow request to the
  current editor session, browser load generation, target IDs, and active view/scope identity.
- **Blu-ray metadata is still cleared below the UI:** change and test the shared Application
  normalization rule as well as Presentation visibility/state.
- **Renaming File-specific properties causes unnecessary churn:** introduce capability-oriented
  properties deliberately and retain established serialized/persistence field names.

## Stage 1 — Characterize And Introduce The Follow Contract

**Type:** Presentation design + focused unit tests  
**Status:** Completed

### Goal

Define one explicit, testable editor viewport-follow session and saved-row positioning request
without placing WPF geometry in a ViewModel.

### Affected Areas

- `Presentation/ViewModels/MainWindowViewModel.cs`
- `Presentation/ViewModels/DiscEditorWorkspaceViewModel.cs`
- `Presentation/ViewModels/MainWindowWorkspaceFactory.cs`
- new small Presentation coordination model/service if justified
- focused Presentation tests

### Steps

1. Represent editor save/reload context with a typed request containing saved `Disc.Id`,
   `Track.Id`, and enough information to distinguish an ordinary track save from the first save of
   a new disc.
2. Represent follow-session lifecycle explicitly: inactive, following one disc, transferred to a
   saved new disc, or cancelled by user takeover.
3. Start eligibility only for a single edited disc; leave cross-disc selection editing inactive.
4. Keep viewport visibility acquisition and user-interaction observation outside the ViewModels;
   expose only the minimum callbacks/events needed by the executable coordinator.
5. Ensure editor close and superseded editor sessions invalidate late requests.
6. Add pure tests for:
   - single-disc start versus multi-disc non-start;
   - small-scroll/visible-disc continuation;
   - user-settled no-disc visibility cancellation;
   - automatic reload non-cancellation;
   - permanent cancellation for the session;
   - new-disc transfer;
   - stale session/generation rejection;
   - absent saved row producing no forced navigation.

### Must Remain Unchanged

- Save persistence and transaction boundaries.
- Browser search/view/scope state.
- Existing exact-row selection restoration when follow is inactive.

### Verification

- Run the focused follow-session/ViewModel test filter.
- Run the required solution build.

### Rollback Point

Remove the isolated contract and tests; runtime behaviour remains unchanged.

### Stop/Review Criteria

- Stop if the contract requires WPF types in Presentation ViewModels or Application.
- Stop if reliable behavior appears to require fixed delays rather than observable state.

### Documentation Impact

- None until runtime behavior is implemented.

### Automatic Continuation

Yes.

### Stage Result

- **Status:** Completed 2026-07-28.
- Added typed `EditorBrowserReloadRequest`/completion context and carried the saved editor mode
  through every browser-reload save path so first saves of new discs are distinguishable.
- Added `DiscEditorWorkspaceViewModel.ViewportFollowSourceDiscId`, including single-disc selection
  eligibility and new-disc source-disc capture without exposing WPF geometry.
- Added executable-owned `EditorViewportFollowSession` with explicit start/end generations,
  user-settled takeover, application-reload preservation, saved-row acceptance, and new-disc
  transfer.
- Added eight focused follow-session tests and updated editor test composition for the typed
  callback.
- Verification:
  - focused follow/editor tests passed: 45/45;
  - required solution build passed with 0 warnings and 0 errors.
- Deviations: the pure follow-session state lives in the WPF executable rather than Presentation
  because it coordinates viewport ownership and must remain executable-owned. Typed save context
  remains in Presentation.
- User action: **No blocking user action.**
- Next stage: integrate the session with measured WPF visibility and disc-aware positioning.

## Stage 2 — Integrate Disc-Aware Viewport Positioning

**Type:** WPF implementation + UI mechanics tests  
**Status:** Completed

### Goal

Use the existing grid view manager and positioning coordinator to observe disc visibility, detect
actual user takeover, and position a saved row with maximum practical same-disc context.

### Affected Areas

- `LibraryRowsGridViewManager.cs`
- `DataGridPositioningCoordinator.cs` only if a reusable capability is genuinely missing
- `MainWindow.xaml.cs`
- `MainWindow.xaml` only if an event binding is needed
- WPF mechanics and UI automation tests

### Steps

1. Add a view-manager query for whether any realized row with a target `Disc.Id` intersects the
   data-row viewport.
2. Add a disc-context positioning operation that:
   - targets the exact saved row;
   - examines displayed row order for rows sharing the saved `Disc.Id`;
   - chooses a viewport placement that includes the saved row and maximizes same-disc rows;
   - breaks equivalent choices toward later/bottom rows;
   - preserves required group-header context;
   - completes only after the current generation is measurably positioned.
3. Observe direct user viewport/navigation actions using existing WPF input and settled-layout
   signals. Mark a pending takeover evaluation, then cancel follow only if the edited disc is no
   longer shown.
4. Cover mouse wheel, scrollbar/pointer movement, keyboard navigation, row selection, sorting,
   search, view/category changes, and scope changes without cancelling on application-controlled
   collection replacement.
5. Route current editor save restoration through disc-context positioning only while the current
   follow session remains active; otherwise keep the existing positioning path.
6. Ensure a late position request cannot override a newer view, scope, search, editor session, or
   direct user action.
7. Add focused tests for flat and grouped grids, top/middle/bottom targets, fewer rows than the
   viewport, more disc rows than the viewport, partial visibility, user takeover, automatic
   reload, and new-disc transfer.

### Must Remain Unchanged

- Ordinary typed jump, End/Home/Page navigation, selection restoration, and editor-close focus.
- Folder Tree view-manager behavior.
- Grid virtualization and responsive publication.

### Verification

- Run focused WPF mechanics tests that do not control the desktop.
- Run the required solution build.
- Run Phase 2 WPF automation only after warning the owner and receiving explicit confirmation that
  the desktop is free.

### Rollback Point

Route editor saves back to the existing `PositionRowWithoutSelectionChange` path and remove the
isolated follow coordinator.

### Stop/Review Criteria

- Stop if the implementation starts duplicating `DataGridPositioningCoordinator`.
- Stop if programmatic reload can still be interpreted as user takeover.
- Stop if positioning changes row order or alters filters.

### Documentation Impact

- Update after acceptance in Stage 4.

### Automatic Continuation

Yes through non-UI verification; stop before desktop-controlling Phase 2 tests unless permission
is already current and explicit.

### Stage Result

- **Status:** Completed 2026-07-28, with desktop-controlling acceptance retained for Stage 4.
- Added the pure `LibraryDiscViewportWindowSelector`, which chooses a target-containing viewport
  window that maximizes rows from the saved disc and resolves ties toward later/bottom rows.
- Extended `LibraryRowsGridViewManager` with measured visible-disc detection and editor-save
  positioning/restoration that reuses `DataGridPositioningCoordinator`.
- Added explicit editor-session versions to save reload requests so a late completion from an old
  editor session cannot take over a newer session.
- Integrated follow start/end, user-originated projection/viewport change settlement, save
  acceptance, new-disc transfer, and editor-close restoration in `MainWindow`.
- Added the observable `LibraryBrowserViewModel.RowsLoaded` completion event so search/view/scope
  takeover is evaluated against a completed current projection rather than a fixed delay or
  transient cleared collection.
- Reordered Save-and-Close browser reload before editor close so the active follow session can
  position the saved row; durable save semantics remain unchanged.
- Added four pure viewport-window tests and one stale-editor-session test.
- Verification:
  - combined follow, positioning-policy, editor, navigation, and WPF mechanics tests passed:
    129/129;
  - required solution build passed with 0 warnings and 0 errors.
- Deviations: real virtualized-grid verification is intentionally deferred to the approved Phase
  2/manual gate in Stage 4. No fixed timing was introduced.
- User action: **No blocking user action.**
- Next stage: enable shared File/Blu-ray audio metadata behavior.

## Stage 3 — Enable Audio Metadata For Blu-ray

**Type:** Application rule + Presentation UI + focused tests  
**Status:** Completed

### Goal

Make Blu-ray and File share the established lossless/lossy metadata workflow while CD remains
metadata-ineligible.

### Affected Areas

- `Application/Services/DiscMediaMetadataRules.cs`
- `Presentation/ViewModels/DiscEditViewModel.cs`
- `EditorWindow.xaml`
- `MusicLibrary.Tests/DiscMediaMetadataRulesTests.cs`
- `MusicLibrary.Tests/Phase1DEditorViewModelTests.cs`
- `MusicLibrary.Tests/WpfViewPaneMechanicsTests.cs`

### Steps

1. Centralize the audio-format-metadata-capable media predicate for `File` and `BluRay`.
2. Update normalization so both capable media retain and normalize Format, Sample rate, Bit depth,
   Codec, and Bit rate according to Lossless/Lossy.
3. Keep CD as the branch that clears all five values.
4. Update editor state properties so:
   - the section is visible for File and Blu-ray;
   - unknown format defaults to Lossless when either is selected interactively;
   - switching File ↔ Blu-ray preserves compatible values;
   - Lossless shows Bit depth and hides/clears Codec and Bit rate;
   - Lossy hides/clears Bit depth and shows Codec and Bit rate.
5. Bind XAML visibility to capability-oriented properties without changing tab order or lookup
   mechanics.
6. Add tests for:
   - Blu-ray Lossless persistence/normalization;
   - Blu-ray Lossy persistence/normalization;
   - File ↔ Blu-ray preservation;
   - Blu-ray/File → CD clearing;
   - default Lossless behavior;
   - exact section and child-control visibility bindings;
   - save and reload through editor models.

### Must Remain Unchanged

- Existing field values and validation vocabulary.
- File behaviour.
- CD behaviour.
- Storage/backup schema and mappings.

### Verification

- Run `DiscMediaMetadataRulesTests`, focused editor ViewModel tests, and
  `WpfViewPaneMechanicsTests`.
- Run the required solution build.

### Rollback Point

Restore File-only capability predicates and normalization; no schema rollback is needed.

### Stop/Review Criteria

- Stop if existing persisted Blu-ray records require migration or reinterpretation not covered by
  the current request.
- Stop if File behavior changes outside the explicitly shared capability rule.

### Documentation Impact

- Update durable metadata decision, user guide, UI behavior, business rules, and project context.

### Automatic Continuation

Yes.

### Stage Result

- **Status:** Completed 2026-07-28.
- Replaced the misleading File-only shared normalization entry point with
  `NormalizeAudioFormatMetadata` and added the explicit
  `SupportsAudioFormatMetadata(File|BluRay)` capability rule.
- Updated editor state and XAML to expose the same format section for File and Blu-ray.
- File ↔ Blu-ray now preserves compatible values; CD clears all five metadata values.
- Lossless retains Sample rate and Bit depth while clearing Codec/Bit rate. Lossy retains Sample
  rate, Codec, and Bit rate while clearing Bit depth.
- Updated Infrastructure import, backup mapping, and repository normalization callers so Blu-ray
  values are not lost below the UI.
- Added Blu-ray lossless/lossy normalization and capability tests, expanded media-transition
  ViewModel coverage, and updated the XAML mechanics contract.
- Verification:
  - focused metadata, editor, WPF mechanics, editing, backup, and import tests passed: 137/137;
  - required solution build passed with 0 warnings and 0 errors.
- Deviations: none. Existing codec/sample/bit choice vocabularies remain unchanged.
- User action: **No blocking user action.**
- Next stage: full verification, required reviews, documentation refresh, then desktop/manual gate.

## Stage 4 — Integrated Verification, Reviews, And Documentation

**Type:** Verification + review + documentation  
**Status:** Completed

### Goal

Prove the two changes integrate without editor, grid, persistence, or responsiveness regressions,
then refresh durable project truth.

### Steps

1. Run focused tests from Stages 1–3.
2. Run:

   ```powershell
   dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false
   ```

3. Run the complete non-UI suite:

   ```powershell
   dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false
   ```

4. Use `code-review` for save/reload identity, state invalidation, metadata clearing, and
   regression gaps.
5. Use `architecture-review` for WPF/ViewModel responsibility and reuse of the existing
   positioning coordinator.
6. Use `ui-review` for truthful follow behavior, grouped positioning, focus, accessibility, and
   Blu-ray field visibility/tab order.
7. Use `documentation-refresh` to update:
   - `.agents/context/decisions.md`;
   - `.agents/context/progress.md`;
   - `.agents/context/HANDOFF.md`;
   - `docs/business-rules.md`;
   - `docs/ui-behaviour.md`;
   - `docs/USER_GUIDE.md`;
   - `docs/quality-requirements.md` if the observable-state mechanics need clarification.
8. After explicit desktop-free confirmation, run focused Phase 2 WPF automation and inspect for
   leftover test/build processes as required by `AGENTS.md`.

### Must Remain Unchanged

- No installer/version change.
- No live catalog or live audio-root mutation by automated tests.

### Rollback Point

Each feature can be disabled independently: revert the follow integration while retaining Blu-ray
metadata, or restore File-only metadata eligibility while retaining follow.

### Stop/Review Criteria

- Any save targets the wrong `Disc.Id`/`Track.Id`.
- User navigation is pulled back after the edited disc has completely left the viewport.
- Automatic reload falsely cancels follow.
- Blu-ray values appear in the editor but are cleared during Application normalization.
- UI behavior depends on fixed timing.

### Documentation Impact

- Required before completion.

### Automatic Continuation

No. Stop for the mandatory owner acceptance test.

### Stage Result

- **Status:** Completed 2026-07-28; owner acceptance passed and the behavior is packaged in
  version 2.3.9.
- Code review found and corrected two omissions:
  - ordinary result-grid keyboard navigation now participates in the same user-takeover
    settlement as mouse, wheel, sorting, search, scope, and Folder Tree navigation;
  - Save-and-Close now closes after a durable save even if the following browser reload faults,
    preserving the established close semantics while still allowing successful reloads to
    position before close.
- Architecture review found no unresolved boundary drift. Typed save identity remains in
  Presentation, audio-format policy remains in Application, Infrastructure only applies that
  shared rule at persistence/import/backup boundaries, and WPF geometry/session mechanics remain
  executable-owned while reusing `DataGridPositioningCoordinator`.
- UI review found no unresolved substantive issue. The existing editor layout, lookup controls,
  tab order, search/scope truth, and grouping remain authoritative; follow uses measured visible
  rows and observable loaded-state settlement.
- Documentation refresh updated architecture/context, the durable decisions, project/user guides,
  business rules, and UI behavior. `docs/quality-requirements.md` required no change because
  QR-01.7 already states the applicable observable-state/no-fixed-timing invariant.
- Added three focused Phase 2 scenarios for Blu-ray field visibility, followed-save exact-row
  selection, and no pull-back after user navigation hides the edited disc.
- Hardened the shared UI-test application cleanup so each launched process is closed by retained
  process identity and force-terminated only if graceful shutdown does not complete.
- Verification:
  - focused follow/editor/WPF mechanics tests passed: 109/109;
  - complete non-UI suite passed: 563/563;
  - required solution build passed with 0 warnings/errors;
  - test-project build including the new Phase 2 scenarios passed with 0 warnings/errors;
  - complete Phase 2 WPF automation passed: 47/47;
  - the three new Phase 2 scenarios passed again outside the filesystem sandbox: 3/3;
  - `git diff --check` passed.
- A deliberately restricted diagnostic launch was denied access to the normal roaming
  `appsettings.json` and produced the observed pre-host application-error dialog. The identical
  scenario passed cleanly when run in the required unrestricted desktop context. This was an
  environmental test-launch failure, not a product exception.
- Process audit found no remaining `dotnet`, `testhost`, `MusicLibrary`, or `VBCSCompiler`
  process.
- Deviations: none to product behavior. WPF automation must run outside the workspace filesystem
  sandbox because normal application startup reads the per-user roaming configuration.
- User action: **No blocking user action.** Mandatory owner acceptance is post-completion.
- Next stage: none.

## Verification Strategy

- Pure tests establish session transitions and positioning-window choice without WPF timing.
- Existing editor ViewModel tests establish media-transition behavior and save payloads.
- Application rule tests establish durable metadata normalization for every media/format branch.
- Static XAML mechanics tests establish section visibility, child controls, bindings, and tab
  order.
- WPF mechanics tests establish measured viewport behavior and protection against stale
  generations.
- The complete non-UI suite protects editor, persistence, projection, backup, and grid policy.
- Focused Phase 2 automation validates real virtualization, scrolling, editor saves, and field
  visibility after the owner confirms the desktop is free.
- Manual testing validates the feel of the viewport policy with real catalog-scale grouped views.

## Decision Points / Open Questions

No blocking product questions remain.

The following implementation choices are intentionally delegated to the existing architecture:

- the smallest typed follow-session/coordinator shape;
- whether the reusable disc-context viewport-window selection belongs in
  `LibraryRowsGridViewManager` or a small pure helper;
- which existing event is sufficient to mark a save as the first persisted identity of a new
  disc.

These choices may not move WPF geometry into ViewModels, introduce fixed delays, or change
Application/persistence ownership.

## Final User Test Instructions

### Prerequisites

- Use a test build connected to the normal catalog only for ordinary editing; do not run automated
  tests against live audio roots.
- Open an ordinary index view containing a disc with enough tracks to exercise scrolling.

### Editor viewport follow

1. Select a visible track, open the editor, change that track, and save.
   - Expected: the saved track is selected and visible.
   - Expected: as many rows from its disc as practical remain visible, favoring later/bottom rows
     when the disc is taller than the viewport.
2. Repeat while scrolling slightly but leaving at least one row of the edited disc visible.
   - Expected: follow remains active and the next save returns useful context around the saved
     track.
3. Open the editor, scroll until no row from that disc remains visible, then save.
   - Expected: the save succeeds but the browser does not pull the view back to the edited disc.
4. Trigger a normal save/reload without touching the browser while the disc is visible.
   - Expected: automatic reload does not cancel follow.
5. From a followed disc, create and save a new disc in a projection where the new disc is eligible.
   - Expected: follow transfers to the new disc and its saved track.
6. Repeat where search/scope excludes the saved disc.
   - Expected: no search, scope, or view state changes merely to reveal it.

### Blu-ray metadata

1. Edit or create a disc and choose `blu-ray`.
   - Expected: Format and Sample rate are shown; Format defaults to Lossless if blank.
   - Expected: Bit depth is shown for Lossless; Codec and Bit rate are hidden.
2. Change Format to Lossy.
   - Expected: Sample rate, Codec, and Bit rate are shown; Bit depth is hidden and cleared.
3. Save, close, and reopen the Blu-ray disc.
   - Expected: the applicable values persist.
4. Switch between `blu-ray` and `file`.
   - Expected: compatible values are preserved.
5. Switch to `CD`.
   - Expected: the complete audio-format section disappears and all five metadata values are
     cleared after save/reload.

### Cleanup

- Revert or delete any catalog records created solely for manual testing using the application's
  normal editor actions.
- No filesystem cleanup should be required.

**Post-completion user test: mandatory.**

## Completion Log

- 2026-07-28: Plan created. No source, database, or runtime behavior changed.
- 2026-07-28: All four stages completed. Build, complete non-UI, complete Phase 2 automation,
  focused reviews, and documentation refresh are clean. Plan moved to `completed/` for
  post-completion owner acceptance.
- 2026-07-28: Owner acceptance passed. Source and installer metadata advanced to 2.3.9; the
  official ReadyToRun installer is `artifacts/installer/MusicLibrarySetup-2.3.9.exe`.
