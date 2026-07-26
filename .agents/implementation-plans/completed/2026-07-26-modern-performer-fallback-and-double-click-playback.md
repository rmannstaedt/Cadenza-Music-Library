# Modern Performer Fallback And Double-Click Playback

**Status:** Completed  
**Created:** 2026-07-26  
**Last updated:** 2026-07-26  
**Owner/context:** Ruben / Music Library 2.3.4 production browsing behavior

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
- Skills: `implementation-plan`, then `plan-runner`, `code-review`, `ui-review`, and
  `documentation-refresh`

## Goal

Make ordinary modern-category browsing reflect the catalog convention that a blank `performed by`
value means the composer is also the performer, without changing stored metadata. Also make a
double-click on a playable result invoke the same contextual playback command as `Ctrl+P`.

The owner defines modern categories as the categories beneath the navigation divider:

- `Christmas`
- `Modern Compilations`
- `Ethnic`
- `Folk`
- `Heavy Metal`
- `Jazz & Neo`
- `Modern`
- `Musical & Plays`
- `New Age`
- `Russian`
- `Singer-Songwriter`
- `Sounds & Other`
- `Techno`

## Non-Goals

- Do not copy composer values into `Track.PerformedBy` or update SQL.
- Do not alter the editor, validation, import, export, backup, or lookup semantics of either field.
- Do not apply the fallback to `Music`, Baroque, Classical, Classical Compilations, Gregorian, or
  Neoclassical views.
- Do not change the existing representative-track rule for modern disc-level rows.
- Do not infer performers from disc titles, folder names, filenames, or physical audio metadata.
- Do not change `Enter`, `Ctrl+E`, the `Editor` button, or `Edit selection...`; they remain editing
  actions.
- Do not add a second playback implementation or bypass the current data-scope-aware target
  resolver.

## Resolved Decisions And Assumptions

1. The fallback is view-time only:
   `effective performer = nonblank PerformedBy ?? Composer`.
2. Whitespace-only `PerformedBy` counts as blank.
3. A nonblank explicit performer always wins over composer.
4. Explicit `Various` and `Traditional` values are not replaced by composer. Their existing
   exclusion from grouped `performed by` views remains unchanged.
5. If both fields are blank, the modern index remains blank and the disc remains absent from the
   grouped `performed by` view.
6. “All modern views” means the ordinary `index` and `performed by` projections beneath the
   navigation divider. Folder Tree has no performer projection.
7. “Double-click plays” is contextual:
   - in an ordinary catalog view, it invokes `PlayDiscCommand`, which plays the first eligible
     retained file for the clicked disc in the current `PRIME | NEW | 2nd SORT | ALL` scope;
   - in Folder Tree, it invokes `PlayInMusicPlayerCommand` only for one playable physical file row,
     which plays that exact file.
8. Double-clicking a group heading, column header, empty grid area, folder-only row, unresolved
   row, or non-playable row does nothing.
9. Command availability, status reporting, error handling, scope resolution, and Windows default
   player handoff remain owned by the existing commands.

## Current Problem

`LibraryViewProjector.BuildModernRow` uses only the representative track's raw `PerformedBy`
value. Modern index rows therefore display a blank performer when only `Composer` is populated,
and `performed by` drops those discs because its required category is empty. Heavy Metal currently
shows only the Rammstein discs whose `PerformedBy` happens to be explicitly populated.

Both the cached/full-catalog projection and the `CatalogTrackRow` projection have separate modern
row builders, so a fix must cover both paths with one rule.

The ordinary result grid already has `OnLibraryRowsGridMouseDoubleClick`, but it calls
`viewModel.Editor.EditSelectionCommand`. That editor-internal command is unavailable while the
normal browser is active, so the handler commonly does nothing. More importantly, editing is no
longer the desired double-click behavior.

Folder Tree currently has no row-level double-click playback handler. Its existing `Ctrl+P` and
Play button correctly use `PlayInMusicPlayerCommand`.

## Desired End State

- Every modern-category index row displays explicit `PerformedBy`, or its `Composer` fallback when
  explicit performer is blank.
- Every modern-category `performed by` view groups and includes those effective performers.
- Search results, sorting, counts, and typed jump operate on the same projected effective performer
  visible in the grid.
- Classical-side and general `Music` projections remain unchanged.
- Double-clicking an ordinary result row behaves exactly like contextual `Ctrl+P`.
- Double-clicking a playable Folder Tree physical-file row behaves exactly like Folder Tree
  `Ctrl+P`.
- No physical file, catalog row, persisted setting, or database schema is changed by either feature.

## Behavior-Preserving Boundary

- Existing data-scope membership and `CatalogDiscAudioTargetResolver` preference rules remain
  unchanged.
- Existing playback services, status messages, failure handling, and default-player handoff remain
  unchanged.
- Modern projections remain one disc-level row based on the existing representative matching
  track.
- Search continues to inspect raw catalog fields. Composer is already searchable, so the fallback
  must not introduce a second search index.
- Existing `Various`/`Traditional` sentinel handling remains unchanged.
- Selection, keyboard navigation, typed jump buffering, grouping, sorting, column widths, and
  viewport positioning remain unchanged except that visible effective-performer text naturally
  participates where `PerformedBy` already participates.

## Intentional Behavior Changes

- A modern-category row with blank `PerformedBy` and nonblank `Composer` now displays and groups
  under composer as its effective performer.
- Such a disc now appears in the modern-category `performed by` view.
- Ordinary grid double-click changes from the ineffective edit attempt to playback.
- Folder Tree gains double-click playback for eligible physical-file rows.

## Affected Areas

Primary implementation:

- `Application/Services/LibraryViewProjector.cs`
- `MainWindow.xaml.cs`
- `FolderTreePane.xaml`
- `FolderTreePane.xaml.cs`

Likely tests:

- `MusicLibrary.Tests/Phase1BProjectionSearchTests.cs`
- `MusicLibrary.Tests/WpfViewPaneMechanicsTests.cs`
- `MusicLibrary.Tests/FolderTreeWpfMechanicsTests.cs`
- `MusicLibrary.Tests/Phase2WpfUiAutomationTests.cs`

Documentation/context:

- `docs/business-rules.md`
- `docs/ui-behaviour.md`
- `.agents/context/progress.md`
- `.agents/context/HANDOFF.md`

No schema, migration, installer-format, backup-format, or configuration change is expected.

## Stage 1 — Characterize And Implement Effective Modern Performer

**Type:** Application projection + focused tests  
**Status:** Completed

### Goal

Apply one explicit effective-performer rule to both modern projection paths while proving the
navigation-divider boundary.

### Steps

1. Add focused characterization tests for:
   - blank performer plus composer in a modern index;
   - blank performer plus composer in a modern `performed by` view;
   - explicit performer overriding composer;
   - whitespace-only performer using composer;
   - both values blank remaining ungrouped;
   - explicit `Various`/`Traditional` retaining current sentinel behavior;
   - every below-divider genre using modern projection;
   - classical and general `Music` projections remaining unchanged.
2. Introduce one small projection-owned helper for resolving effective modern performer.
3. Use the helper in both `BuildModernRow(Disc, ...)` and
   `BuildModernRow(CatalogTrackRow, ...)`.
4. Store the effective value in `LibraryViewRow.PerformedBy` and use it to form the
   `ByPerformer` category.
5. Keep raw entities/models unchanged.
6. Confirm search by the fallback composer succeeds through the existing composer search field,
   and typed jump/sort consume the projected `PerformedBy` value without special cases.

### Verification

- Run focused `Phase1BProjectionSearchTests`.
- Run any affected typed-jump/sorting tests.
- Run the required solution build.

### Risks And Mitigations

- **Projection-path mismatch:** call one helper from both modern row builders and cover both cached
  and row-source paths.
- **Classical behavior leak:** gate only through the existing modern-genre classification and add
  negative tests.
- **Hidden persistence mutation:** keep the helper pure and assert source entity/model values remain
  unchanged.
- **Explicit value overwritten:** test a different explicit performer and composer.

### Rollback

Revert the helper and its two call sites; no data rollback is needed.

### Stop/Review Criteria

Stop if the category list below the divider cannot be made to agree with the Application's modern
genre classification without a broader ownership change.

### Documentation Impact

Add the view-time rule to business rules and UI behavior after implementation.

**Automatic continuation:** Yes.

## Stage 2 — Route Ordinary Grid Double-Click Through Catalog Playback

**Type:** WPF mechanics + command reuse + focused tests  
**Status:** Completed

### Goal

Replace the ineffective edit-command double-click path with the exact existing catalog playback
command.

### Steps

1. Characterize the existing XAML event binding and handler behavior.
2. Update `OnLibraryRowsGridMouseDoubleClick` so it:
   - accepts only a `DataGridRow`;
   - establishes the clicked row as the single active selection when necessary;
   - invokes `viewModel.PlayDiscCommand` only through `CanExecute`/`Execute`;
   - does not contain target-resolution or player-launch logic;
   - marks the event handled only when appropriate.
3. Preserve Enter and explicit edit commands as editing actions.
4. Add mechanics tests proving double-click is wired to contextual playback rather than either
   editor command.
5. Add ViewModel/UI coverage proving the selected disc and current data scope reach the existing
   playback resolver.

### Verification

- Run focused WPF mechanics tests.
- Run catalog playback/ViewModel tests.
- Run the required solution build.

### Risks And Mitigations

- **Stale multi-selection:** explicitly synchronize the clicked row before command evaluation.
- **Playback bypasses scope:** invoke only `PlayDiscCommand`.
- **Headers/empty space activate:** retain the `DataGridRow` ancestor gate.
- **Double action:** mark the handled event after successful routing and ensure no edit command is
  invoked.

### Rollback

Revert the handler change; no persisted state or data rollback is needed.

### Stop/Review Criteria

Stop if WPF selection ordering cannot reliably establish the clicked row before command execution;
introduce a narrowly owned selection-routing helper rather than timing delays or duplicated
playback logic.

### Documentation Impact

Document ordinary result double-click as equivalent to contextual `Ctrl+P`.

**Automatic continuation:** Yes.

## Stage 3 — Add Folder Tree Physical-File Double-Click Playback

**Type:** WPF mechanics + command reuse + focused tests  
**Status:** Completed

### Goal

Apply the same interaction rule to Folder Tree physical-file rows.

### Steps

1. Add a row-level double-click handler to `FolderTreePane`.
2. Require a `DataGridRow` whose row model represents one physical file.
3. Ensure that row is the sole selected row before command evaluation.
4. Invoke only `PlayInMusicPlayerCommand`; reuse its existing eligibility, status, exception, and
   shell-handoff behavior.
5. Leave disc-folder-only, group, unresolved, stale/missing, and empty-space double-clicks inert.
6. Preserve tab-header double-click detach behavior; row and tab double-click routing must not
   overlap.
7. Extend mechanics and UI automation coverage using the existing isolated external-player test
   service rather than launching a real player.

### Verification

- Run focused Folder Tree ViewModel and XAML mechanics tests.
- With owner-confirmed desktop availability, run the targeted Folder Tree double-click UI test.
- Run the required solution build.

### Risks And Mitigations

- **Tab detaches from row double-click:** handlers live on distinct surfaces and tests cover both.
- **Folder row sent to player:** require a physical-file row and command eligibility.
- **Real player launched by tests:** use the established UI-test external-player adapter.
- **Multi-selection ambiguity:** reduce the double-click target to exactly the clicked physical row.

### Rollback

Remove the Folder Tree row handler and XAML binding; `Ctrl+P` and the Play button remain available.

### Stop/Review Criteria

Stop if event routing reaches the tab detach handler from a row double-click or if the clicked row
cannot be made the sole selection synchronously without timing assumptions.

### Documentation Impact

Document Folder Tree file double-click as equivalent to contextual `Ctrl+P`.

**Automatic continuation:** Yes, except desktop UI automation waits for owner availability.

## Stage 4 — Review, Full Verification, And Documentation

**Type:** Review + regression verification + documentation  
**Status:** Completed

### Goal

Confirm consistent projection and interaction behavior without persistence, scope, navigation, or
editing regressions.

### Steps

1. Run `code-review` over the effective-performer logic and command routing.
2. Run `ui-review` over discoverability, command availability, selection truthfulness,
   accessibility, and double-click target boundaries.
3. Correct all High/Critical findings and relevant Medium findings.
4. Run:
   - focused projection/search/sort/typed-jump tests;
   - focused main-grid and Folder Tree mechanics tests;
   - complete non-UI suite;
   - required solution build.
5. With owner-confirmed desktop availability, run targeted and then proportionate Phase 2 WPF UI
   automation. Run Phase 3 only if review or implementation changes performance-sensitive loading
   or projection structure.
6. Use `documentation-refresh` to update stable behavior and durable context.
7. Check `git diff --check` and audit leftover test/build processes.

### Verification Commands

```powershell
dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false
```

```powershell
dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false
```

Phase 2 commands must be selected from the affected test names after implementation and run only
after the owner confirms the desktop is free.

### Risks And Mitigations

- **Release regression after 2.3.4:** keep the change projection/UI-local and require complete
  non-UI plus targeted WPF verification.
- **Documentation implies stored inference:** state explicitly that the fallback is display-only.
- **Editing becomes undiscoverable:** keep Enter, `Ctrl+E`, Editor, and `Edit selection...`
  unchanged and document the new mouse behavior.

### Rollback

Revert the two behavior stages independently. No migration, database repair, or filesystem cleanup
is required.

### Stop/Review Criteria

Do not complete with a failing build/test, playback target mismatch, classical projection change,
real external-player launch in automated tests, or unresolved High/Critical review finding.

### Documentation Impact

Update `docs/business-rules.md`, `docs/ui-behaviour.md`, progress, handoff, and this completion log.

**Automatic continuation:** Automated work may continue; desktop UI automation remains an explicit
owner-availability gate.

## Verification Strategy

### Focused automated coverage

- Both modern row builders resolve the same effective performer.
- All 13 below-divider genres receive the fallback.
- Classical-side and general `Music` views do not receive it.
- Explicit performers win; blank/whitespace falls back; both blank remains blank.
- `Various`/`Traditional` sentinel behavior remains unchanged.
- Modern index, `performed by`, search, sort, and typed jump observe the projected value.
- Ordinary double-click routes to `PlayDiscCommand` for exactly the clicked row.
- Folder Tree physical-file double-click routes to `PlayInMusicPlayerCommand`.
- Headers, group headings, empty space, folder-only rows, unresolved evidence, and ineligible
  selections do not play.
- Enter and explicit editor commands remain editing actions.
- Ctrl+P remains unchanged in both contexts.

### Regression coverage

- Complete non-UI suite.
- Required solution build.
- Targeted Phase 2 WPF UI automation after desktop confirmation.
- Phase 3 performance only if the implementation alters loading/projection topology.

## Final User Test Instructions

### Prerequisites

- Use a production-data build containing this plan's implementation.
- Ensure Heavy Metal contains:
  - a disc with composer populated and `performed by` blank;
  - a disc such as Rammstein with explicit `performed by`;
  - retained playable filepath evidence in the selected data scope.
- Set the Windows default `.flac` application as desired.

### Actions And Expected Success

1. Open `Heavy Metal > index`.
   - Rows with blank stored `performed by` should display their composer in the `performed by`
     column.
   - Rammstein should continue to display Rammstein rather than its composer value.
2. Open `Heavy Metal > performed by`.
   - The view should contain the effective performers from the index, not only explicitly
     populated performers.
3. Search for one fallback composer.
   - The matching disc should remain visible and grouped under that effective performer.
4. Compare one classical-side `index` and `performed by` view.
   - Blank stored performers must remain blank/omitted; no composer fallback should appear.
5. In an ordinary catalog view, select a playable row and press `Ctrl+P`; then double-click the
   same row.
   - Both actions should hand off the same first eligible file from the same selected data scope.
   - Neither action should open the editor.
6. Double-click a different playable catalog row.
   - The newly clicked disc, not the formerly selected disc, should play.
7. In Folder Tree, double-click one physical FLAC.
   - That exact file should be handed to the Windows default player.
8. Double-click a Folder Tree group heading, folder-only/unresolved row, and empty area.
   - Nothing should play and no editor should open.
9. Press Enter on an ordinary catalog row and use `Ctrl+E`.
   - Existing editing behavior should remain available.
10. Repeat representative playback under `PRIME`, `NEW`, `2nd SORT`, and `ALL`.
    - Double-click and `Ctrl+P` must resolve identically and must not cross the selected scope.

### Cleanup/Reset

- No database or filesystem cleanup is required because the fallback is projection-only and
  playback is read-only handoff.
- Close any player windows opened during manual testing.

Post-completion user test: mandatory.

## Completion Log

- 2026-07-26: Plan created after owner confirmation that the modern performer rule is view-time
  only and that “modern” means every category beneath the navigation divider.
- 2026-07-26: Repository inspection found that both modern projection paths use raw
  `PerformedBy`; the ordinary grid's existing double-click handler calls an editor-internal
  command that is unavailable in the normal browser state; Folder Tree has no row double-click
  playback binding.
- 2026-07-26: Stage 1 completed. `LibraryViewProjector` resolves one effective modern performer
  from explicit `PerformedBy` or, when blank, `Composer`, and both modern row builders use it for
  the visible performer and grouped category. The source catalog remains unchanged. Tests cover
  every below-divider genre, explicit/blank/sentinel cases, the catalog-row preview path, and
  classical/general negative boundaries. Focused projection and typed-jump verification passes
  58/58; the solution build succeeds with zero warnings/errors. No blocking user action.
- 2026-07-26: Stage 2 completed. The ordinary result-grid double-click handler now accepts only a
  left-button `DataGridRow`, makes the clicked row the single accepted catalog selection, and
  invokes only the existing `PlayDiscCommand` through `CanExecute`. Enter and explicit editor
  actions are unchanged. Focused projection/WPF mechanics verification passes 113/113; the
  solution build succeeds with zero warnings/errors. No blocking user action.
- 2026-07-26: Stage 3 implementation completed. `FolderTreePane` accepts only a left-button
  physical-file `DataGridRow`, makes it the sole pane selection, and invokes only the existing
  `PlayInMusicPlayerCommand` through `CanExecute`. Folder/group/unresolved rows remain ineligible,
  and tab-header detach routing is unchanged. Focused Folder Tree/player verification passes
  15/15; the solution build succeeds with zero warnings/errors. Targeted Phase 2 desktop
  verification remains pending owner confirmation that the desktop is free; automated review and
  non-UI verification continue without blocking.
- 2026-07-26: Stage 4 code and UI review found no unresolved High/Critical or relevant Medium
  implementation issue. The one confirmed test-contract regression was that several Phase 2
  scenarios still opened the editor by double-click; those setup steps now use the explicit Editor
  action, while dedicated ordinary-grid and Folder Tree cases assert double-click playback through
  the isolated UI-test player. Focused projection and WPF mechanics verification passes 121/121.
  Stable business/UI behavior and current context are refreshed. Complete non-UI verification
  passes 526/526, the solution build succeeds with zero warnings/errors, and `git diff --check` is
  clean. The process audit found only the owner's installed MusicLibrary instance and left it
  untouched. Desktop-gated Phase 2 verification remains.
- 2026-07-26: Desktop verification completed after the owner confirmed availability. Targeted
  catalog playback, Folder Tree exact-file playback, and Enter-to-edit automation passes 3/3.
  The first complete Phase 2 run exposed two pre-existing test synchronization gaps: the tests
  treated an already-visible matching row as proof that a typed search had completed. Both now
  wait for the nonmatching row to disappear, and Clear invocation itself is the retryable enabled
  state predicate. The corrected complete Phase 2 suite passes 44/44. Phase 3 was not run because
  projection text and mouse command routing do not change loading/rendering topology or performance
  budgets. Final build succeeds with zero warnings/errors, `git diff --check` is clean, and the
  final process audit found no `dotnet`, `testhost`, compiler-server, or MusicLibrary process.
