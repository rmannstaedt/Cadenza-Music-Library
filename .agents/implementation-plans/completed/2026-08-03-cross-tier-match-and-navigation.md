# Cross-tier match guidance and catalog navigation continuity

**Status:** Completed  
**Created:** 2026-08-03  
**Last updated:** 2026-08-03  
**Owner/context:** MusicLibrary catalog tier usability follow-up

## Related guidance

- `AGENTS.md`
- `.agents/standards/architecture-principles.md`
- `.agents/standards/coding-standards.md`
- `.agents/standards/ui-mechanics.md`
- `.agents/skills/implementation-plan/SKILL.md`
- `.agents/skills/plan-runner/SKILL.md`
- `docs/business-rules.md`
- `docs/ui-behaviour.md`
- `.agents/context/architecture.md`

## Goal

1. When a limiting tier has no confident playable-file match for the selected catalog entry on a disc that spans tiers, identify and name any other limiting tier(s) that do have a confident match.
2. When switching between library data tiers, including switching into `ALL`, in an ordinary catalog view, retain the same selected view and restore the exact selected catalog row when available; otherwise select and position a nearby row based on the prior visible result position.

## Non-goals

- Persisting a catalog-track-to-file association.
- Reading the filesystem during selection or tier switching.
- Changing filename matching rules or tier membership.
- Treating `ALL` as a physical storage tier in the guidance message.
- Changing Folder Tree pane/tab selection semantics; Folder Tree structures differ by tier and retain their existing scoped behavior.
- Rebuilding the installer or changing the application version.

## Assumptions

- The shared immutable audio-location snapshot remains the authoritative source for cross-tier match evidence.
- `ALL` contains every catalog row; therefore a row visible in any limiting tier must restore exactly when switching to `ALL` under the same view and search.
- Exact row identity is `DiscId` plus `TrackId`, as already implemented by `LibraryRowIdentity`.
- The selected row is the navigation anchor. Cross-tier selection must represent catalog identity, never an unrelated row that happens to occupy a similar list position.
- Existing `SelectedRowRestored` handling remains the WPF positioning boundary and must be reused rather than adding scrolling policy to the ViewModel.

## Current state

- Limiting-tier selection reports only that no confident match was found in the current tier.
- `CatalogDiscAudioTargetResolver` can already resolve each tier independently from the shared snapshot.
- `LibraryBrowserViewModel` remembers selection separately per view and tier. A tier switch restores the destination tier's former selection or its first row, rather than carrying the current row across tiers.

## Desired end state

- The uncertainty status adds `A confident match was found in PRIME`, `... in NEW`, `... in 2nd SORT`, or a natural-language list when several other tiers match. If no other tier matches, the existing uncertainty statement remains sufficient.
- Ordinary catalog tier switching, including into `ALL`, preserves the selected `LibraryViewOption` and search/sort state. It restores exact row identity first, falls back to the first visible row of the same disc only when that disc survives, and otherwise clears selection and shows the top of the destination with a truthful message.
- Restored selection uses the existing WPF row-restoration event so the result grid scrolls it into view without stealing focus.

## Behavior-preserving boundary

- Tier membership, query projection, search, sorting, grouping, column widths, editor dirty-selection safeguards, Folder Tree behavior, Play/List/Open target selection, and filesystem scanning remain unchanged.
- Single-tier discs, confident matches in the current tier, and `ALL` keep their existing ordinary selection status.
- Existing per-tier remembered selection remains available for ordinary view-to-view navigation; a direct tier switch simply gives the outgoing current row priority as its navigation anchor.

## Intentional behavior changes

- Limiting-tier uncertainty can name other tiers with confident candidates.
- Ordinary catalog tier switching carries the current row/location into the destination tier instead of preferring an older destination-tier selection.

## Risks and mitigations

- **False status implication:** Report only `CredibleFileMatch`, never fallback, and name actual limiting tiers rather than `ALL`.
- **Selection drift:** Never translate position into identity. Restore exact row identity, then same-disc context, otherwise clear selection and reset to the top.
- **WPF scrolling regression:** Reuse `SelectedRowRestored` and existing grid positioning; do not add dispatcher or `ScrollIntoView` logic.
- **Editor selection prompts:** Keep the existing `MainWindowViewModel` selection-restore guard around scope changes.
- **Repeated resolver cost:** At most two additional per-disc in-memory resolutions on a selection change; no filesystem access.

## Stage 1 — Cross-tier status evidence (Completed)

**Type:** Implementation and test  
**Goal:** Enrich uncertainty status with concrete other-tier matches.

### Affected areas

- `Presentation/ViewModels/MainWindowViewModel.cs`
- `MusicLibrary.Tests/Phase1BProjectionSearchTests.cs`

### Steps

1. After current-tier uncertainty is established, resolve the same disc/track against the other limiting scopes.
2. Retain only targets classified as `CredibleFileMatch`.
3. Append a concise tier list when at least one match exists; preserve the existing message otherwise.
4. Cover one other tier, several other tiers, fallback-only other tiers, current-tier confidence, and `ALL` silence.

### Verification

- Focused `Phase1BProjectionSearchTests` filter.

### Rollback point

- Revert only status composition and its focused tests.

### Stop criteria

- Stop if reliable tier identity cannot be derived from existing scopes without changing persistence or matcher contracts.

### User action

- No blocking user action.

## Stage 2 — Cross-tier catalog selection restoration (Completed)

**Type:** Implementation and test  
**Goal:** Carry the outgoing catalog identity across tier changes without implying that unrelated rows correspond.

### Affected areas

- `Presentation/ViewModels/LibraryBrowserViewModel.cs`
- `MusicLibrary.Tests/Phase1BProjectionSearchTests.cs`
- Existing `MainWindow.xaml.cs` restoration handler (verification only unless a gap is found)

### Steps

1. Capture the selected row identity before changing scope.
2. After destination rows load, restore the exact row if present.
3. If only the same disc survives, select its first visible entry.
4. If the disc is absent, clear selection, request a viewport reset to the top, and publish the destination-tier message.
5. Preserve existing per-view/per-tier memory outside the direct scope-change handoff.
6. Add tests for exact restoration, same-disc fallback, missing-disc top reset/message, empty destination, unchanged view, and existing scope-memory behavior.

### Verification

- Focused browser projection/search tests.
- Static WPF mechanics tests if source mechanics change.

### Rollback point

- Revert the scope-handoff anchor while retaining Stage 1 independently.

### Stop criteria

- Stop if implementation requires new WPF dispatcher timing or changes grouped-grid positioning contracts.

### User action

- No blocking user action.

## Stage 3 — Documentation, review, and verification (Completed)

**Type:** Documentation, review, and verification  
**Goal:** Record behavior and verify the complete change without desktop interference.

### Steps

1. Update business rules, UI behavior, user/project guides, and durable AI context.
2. Run code review and UI review against the final diff.
3. Run focused tests, required solution build, and complete non-UI suite.
4. Run `git diff --check` and inspect for unexpected generated artifacts/processes.
5. Move this plan to `completed/` with a completion log.

### Verification commands

```powershell
dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false
dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false
```

### Behavior that remains unchanged

- No UI automation is run without fresh confirmation that the computer is free.
- No installer rebuild or version bump.

### User action

- No blocking user action after automated verification; manual acceptance remains mandatory post-completion.

## Decision points / open questions

None. Current-session requirements establish the status content and navigation intent. The conservative defaults above avoid changing Folder Tree behavior or physical-file ownership.

## Final User Test Instructions

### Prerequisites

- Start the freshly built MusicLibrary application after the startup filepath scan has completed.
- Use a disc known to have active occurrences in more than one tier, with a selected catalog track confidently matched in one tier but not another.

### Test cross-tier guidance

1. Select the limiting tier without the confident match.
2. Open the ordinary catalog view containing the track and select it.
3. Confirm the status line says no confident match was found in the current tier and names the other tier(s) where a confident match exists.
4. Select a row whose other tiers also have no confident match and confirm the message does not claim one.
5. Select `ALL` and confirm the uncertainty guidance is not shown.

### Test tier navigation continuity

1. In an ordinary grouped view such as `Classical > composer`, select a track roughly midway through the results.
2. Switch to another limiting tier containing that track, then also switch to `ALL`.
3. Confirm the same view remains selected and the exact track remains selected in both destinations. Exact restoration in `ALL` is required, not best-effort. Confirm the grid positions it visibly without stealing focus.
4. Select a track whose disc is absent from another tier and switch there.
5. Confirm selection clears, the destination moves to the top, and the status says the entry is not present in that tier.
6. Repeat with search text active and confirm the search remains unchanged and restoration is based on the visible filtered results.

### Expected safety result

- Tier switching never starts playback, scans the filesystem, edits catalog data, or changes Folder Tree pane state.

### Inspection and cleanup

- Inspect only the main-window status line, selected navigation view, selected row, and viewport position.
- No cleanup is required; switch back to the preferred tier when finished.

Post-completion user test: mandatory.

## Completion log

- Presentation now names other limiting tiers with a credible filename match while leaving current-tier targeting unchanged.
- Ordinary catalog scope changes carry exact row identity; exact restoration is mandatory when switching from a limiting tier to `ALL`, while same-disc fallback and missing-disc clear/top/message behavior are covered separately.
- Folder Tree parsing, projection, panes, and scope-shaped navigation remain unchanged. The existing `SelectedRowRestored` WPF boundary performs viewport positioning.
- Focused `Phase1BProjectionSearchTests`: 61/61 passed.
- Complete non-UI suite: 653/653 passed.
- Required solution build: 0 warnings, 0 errors. A restricted final restore first encountered environment-only NuGet authentication failure; an approved restore repaired assets, three build-created orphan MSBuild processes were stopped, and the final no-restore build was clean.
- `git diff --check` found no whitespace errors; only the repository's LF-to-CRLF notices were emitted.
- Code review: no unresolved finding. UI review: no unresolved finding; manual WPF acceptance remains mandatory.
- UI automation was not run because no fresh desktop-free confirmation was requested. The 2.4.1 installer was not rebuilt and its SHA-256 remains `EA5A4AD1549AAA8E1CB1B4C2672BC4CCAEE1A30A8A6AE7D787181ED5DB4C7817`.
- Post-completion acceptance found that the browser restored the row before WPF had necessarily applied the replacement grid `ItemsSource`. The WPF handoff now defers the still-current row to `DispatcherPriority.Loaded`, then uses the existing measured selection/positioning coordinator so the destination row is visibly and functionally selected rather than serving only as a ViewModel/viewport anchor.
- Post-acceptance verification: focused WPF mechanics tests 62/62, complete non-UI suite 654/654, and isolated-output solution build 0 warnings/0 errors. The first normal-output test attempt was blocked by the owner's running application; the app was left untouched. An isolated full-suite pass showed 12 expected repository-path failures caused solely by relocating the test binary, so the test project was rebuilt without project references and the definitive suite was rerun successfully from its normal repository output path.
- A later acceptance pass showed that nearest-index fallback falsely implied a relationship between unrelated catalog rows. That fallback is superseded: exact row identity wins; same-disc/missing-track selects the disc's first visible entry; missing disc clears selection, requests top-of-view, and reports `The selected entry is not present in <tier>; showing the top of the view.` Focused tier-navigation and WPF mechanics tests pass 125/125, complete non-UI passes 656/656, and the isolated-output solution build is clean at 0 warnings/0 errors. The repository-local temporary test output was removed after verification.
- Owner acceptance passed and the behavior was released in the official 2.4.2 installer. Final release
  verification is recorded in `.agents/context/progress.md`; the installer was built but not launched.
