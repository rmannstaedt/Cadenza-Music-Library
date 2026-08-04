# Confident Tier Row Filtering And Selector Order

Status: Completed

Created: 2026-08-04  
Last updated: 2026-08-04

Owner/context: MusicLibrary owner production testing after the 2.4.2 release.

Related guidance:

- `AGENTS.md`
- `.agents/standards/architecture-principles.md`
- `.agents/standards/coding-standards.md`
- `.agents/standards/ui-mechanics.md`
- `docs/business-rules.md`
- `docs/ui-behaviour.md`
- `.agents/skills/implementation-plan/SKILL.md`

## Goal

Make ordinary catalog rows in `PRIME`, `NEW`, and `2nd SORT` follow confident physical-file
evidence at track level. Hide a catalog track when it has no confident match in the selected tier
but does have a confident match in another limiting tier. Preserve genuinely uncertain tracks that
have no confident match in any tier. Keep `ALL` complete. Reorder the visible tier selector to
`ALL`, `PRIME`, `NEW`, `2nd SORT`.

## Non-goals

- Do not change the filename matcher or its confidence threshold.
- Do not persist a catalog-track/file mapping.
- Do not change SQL, filesystem scanning, Folder Tree parsing/projection, editor data, or backup
  formats.
- Do not infer absence from first-file fallback.
- Do not rebuild an installer or bump the version during implementation acceptance work.

## Confirmed behavior

For every non-`ALL` ordinary catalog tier:

1. Confident match in the current tier: include the row.
2. No confident current-tier match, confident match in another tier: exclude the row.
3. No confident match in any limiting tier: include the row as genuinely uncertain.
4. Confident matches in both current and another tier: include the row.
5. `ALL`: include every catalog row.

The visible selector order becomes `ALL`, `PRIME`, `NEW`, `2nd SORT`; persisted enum values,
commands, automation IDs, scope meanings, and the default/fallback scope remain unchanged.

## Current state

- `LibraryDataScopeClassifier` classifies whole discs by active storage role.
- `LibraryRowsLoader` filters ordinary rows only by that disc membership and caches by scope/view/
  search.
- `CatalogAudioFileCandidateMatcher` is pure Application policy and already supplies the accepted
  confidence decision.
- `CatalogDiscAudioTargetResolver` applies the matcher to one selected track for playback/status.
- Startup-scan reload suppression currently compares only scoped Disc-ID membership, which is no
  longer sufficient when row visibility can change while disc membership stays constant.

## Ownership and design

- Application owns a pure, snapshot-backed track/tier confidence classifier. It groups active known
  candidates by disc and storage role and delegates confidence to
  `CatalogAudioFileCandidateMatcher`; it never reads the filesystem or stores a mapping.
- Presentation `LibraryRowsLoader` applies the resulting track visibility only to ordinary catalog
  rows, in complete loads and preload-cache construction.
- The classifier exposes stable visible Track-ID membership per limiting scope so
  `HasScopeMembershipChanged` detects filename-driven row changes as well as disc-role changes.
- WPF owns only the visual RadioButton order change.

## Risks and mitigations

- **False hiding from fallback:** only `CredibleFileMatch`-equivalent matcher success may exclude a
  row; missing/ambiguous evidence keeps it visible.
- **Matcher drift:** use the existing Application matcher rather than reimplementing title/opus/key
  logic.
- **UI stalls:** build per-snapshot indexes once, group candidates by disc/role, cache each
  track/role decision, and keep expensive classification off the WPF dispatcher where required.
- **Stale cache after scan:** include track visibility in scope membership comparison and clear the
  row/visibility caches on snapshot invalidation.
- **Folder Tree regression:** retain disc-level membership and Folder Tree behavior unchanged.
- **Tier-switch selection:** existing exact-row/same-disc/absent-disc handoff operates against the
  newly filtered destination rows and must remain truthful.

## Stage 1 — Pure confidence visibility policy

Type: implementation/test

Status: Completed 2026-08-04

Goal: add an Application-owned, in-memory track/tier classifier.

Steps:

1. Add a small pure service/index over `AudioLocationSnapshotState` that resolves active known FLAC
   candidates by storage role and calls the existing matcher for each catalog track.
2. Express the confirmed include/exclude truth table without using first-file fallback as evidence.
3. Add focused tests for current-only, other-only, both, nowhere, single-role, missing/unresolved
   files, and `ALL`.

Preserve: matcher scoring, root-role meanings, disc classifier, snapshot immutability, no I/O.

Verification: focused new policy and matcher tests.

Result:

- Added `CatalogTrackTierConfidenceIndex`, an Application-owned snapshot index that considers only
  active known file/location evidence, reuses `CatalogAudioFileCandidateMatcher`, and caches both
  per-track confident roles and per-scope visible Track IDs.
- Added six focused tests covering current-only, other-only, multi-tier, nowhere, unresolved, `ALL`,
  and unidentified-row behavior.
- Verification passed: `dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter
  "FullyQualifiedName~CatalogTrackTierConfidenceIndexTests" /nodeReuse:false
  -p:UseSharedCompilation=false` (6/6). The initial sandboxed restore failed NuGet authentication;
  the approved unrestricted rerun restored successfully and passed.
- No deviation from the planned ownership or truth table.
- User action: no blocking user action; continue automatically to Stage 2.

Rollback point: remove the new pure policy/tests; no production behavior has changed.

Stop criteria: any case requires inventing identity beyond existing confident matching.

Automatic continuation: yes.

## Stage 2 — Ordinary row loading and change detection

Type: implementation/test

Status: Completed 2026-08-04

Goal: apply track-level visibility consistently to visible loads, search, preload caches, row counts,
and snapshot membership-change decisions.

Steps:

1. Integrate the policy in `LibraryRowsLoader` after disc-level scope membership.
2. Use the same filtering for streamed complete loads and background preload results.
3. Replace/extend requested scope membership comparison so a changed confident track allocation
   reloads the current scoped view even when its Disc-ID set is unchanged.
4. Preserve atomic complete-result publication, generation checks, cancellation, and cache keys.
5. Update existing status-message scenarios whose rows are now intentionally absent; retain the
   uncertainty message for rows with no confident match anywhere.

Preserve: `ALL`, editor/global query services, Folder Tree, no partial result publication, search
responsiveness, exact/same-disc/absent-disc tier-switch rules.

Verification: focused `LibraryRowsLoader` and `Phase1BProjectionSearchTests` scenarios, including
scope switches in both directions.

Result:

- `LibraryRowsLoader` now resolves a snapshot projection containing both disc membership and
  track-confidence visibility. It applies the projection to complete streaming loads and preload
  cache construction, so search, counts, cached results, and normal loads agree.
- Projection construction runs away from the WPF dispatcher, is cached per published snapshot and
  tier, and reuses the thread-safe Application confidence index.
- Scan-change suppression now compares visible Track IDs as well as Disc IDs, so filename evidence
  can add/remove rows without requiring a disc-role change.
- Tier-switch restoration was verified against filtered destination rows: exact match when visible,
  first row of the same disc when the exact track is filtered, and the existing absent-disc behavior.
- Updated the former cross-tier warning scenario: confident-elsewhere rows are absent, while tracks
  with no confidence anywhere remain visible and retain their uncertainty warning.
- Verification passed: focused Stage 1 and `Phase1BProjectionSearchTests` run (73/73).
- One test fixture contained duplicate synthetic Track IDs; the index now tolerates that malformed
  input defensively by taking the first catalog snapshot record for a duplicated ID. Production
  Track IDs remain uniquely keyed.
- User action: no blocking user action; continue automatically to Stage 3.

Rollback point: remove Presentation integration while retaining the isolated policy.

Stop criteria: filtering differs between normal load, search, or preload; scan notification can
leave stale visible rows.

Automatic continuation: yes.

## Stage 3 — Selector order and UI mechanics

Type: implementation/test

Status: Completed 2026-08-04

Goal: display `ALL`, `PRIME`, `NEW`, `2nd SORT` in that order.

Steps:

1. Reorder the existing RadioButtons in `MainWindow.xaml` without renaming controls, commands,
   automation IDs, or persisted scope values.
2. Update/add XAML/mechanics coverage for exact visual order.

Preserve: selection styling, keyboard behavior, tooltips, automation identity, four equal columns.

Verification: focused WPF/XAML mechanics tests; no desktop automation without fresh owner
confirmation.

Result:

- Reordered the four existing `RadioButton` elements to `ALL`, `PRIME`, `NEW`, `2nd SORT`.
- Names, commands, checked bindings, tooltips, automation IDs, group semantics, and four-column layout
  are unchanged.
- Updated the XML/XAML mechanics assertion for the exact visible order.
- Verification passed: focused selector mechanics test (1/1). Desktop automation was not run because
  it was neither necessary for the element-order change nor freshly authorized.
- User action: no blocking user action; continue automatically to Stage 4.

Rollback point: restore XAML element order.

Automatic continuation: yes.

## Stage 4 — Review, documentation, and verification

Type: review/documentation/verification

Status: Completed 2026-08-04

Steps:

1. Run focused tests, required solution build, and complete non-UI suite.
2. Review Application/Presentation ownership, cache invalidation, cancellation, selection
   truthfulness, and UI order.
3. Use `code-review`, `ui-review`, `architecture-review`, and `documentation-refresh` as warranted.
4. Update business rules, UI behavior, user/project guides, architecture, decisions, progress, and
   handoff; archive this plan only after all gates pass.

No version or installer change is included.

Result:

- Code review corrected the async supersession window before requested projection membership is
  remembered, added per-track cancellation observation, and removed an unused public index helper.
- UI review found the filtered selection/tier-switch/status behavior truthful and the reordered
  existing controls accessible without new WPF mechanics.
- Architecture review found no dependency-direction or ownership drift: confidence remains pure
  Application policy, Presentation owns row projection/cache, Infrastructure and Domain are
  unchanged, and WPF owns only the visual element order.
- Documentation refresh updated README, project/user guides, business/UI rules, architecture,
  decisions, progress, and handoff. `BR-19.10` records the durable row-filter truth table.
- Required build passed with 0 warnings/errors.
- Complete non-UI verification passed 677/677. Focused confidence/browser tests passed 73/73 and
  the selector mechanics test passed 1/1.
- `git diff --check` passed. The process audit initially encountered sandbox access denial and was
  rerun with the required process-inspection access before handoff.
- Desktop automation and Phase 3 performance smoke were not run without a fresh desktop-free owner
  confirmation. The change has focused ViewModel/XAML coverage and mandatory owner production
  acceptance remains.
- No version metadata, publish payload, or installer was changed.
- User action: no blocking implementation action; mandatory post-completion user testing remains.

## Decision points

None open. The owner explicitly selected confident-match-only exclusion, preservation of genuinely
uncertain rows, complete `ALL`, and selector order `ALL`, `PRIME`, `NEW`, `2nd SORT`.

## Final User Test Instructions

Prerequisite: rebuild/relaunch the application with the completed source and allow the filepath
snapshot to finish loading.

1. In a scattered disc, identify a track confidently matched only in `PRIME`.
2. Confirm it is visible in `PRIME` and `ALL`, but absent from `NEW` and `2nd SORT` when those tiers
   have no confident match for it.
3. Identify a track on a scoped disc with no confident match in any tier. Confirm it remains visible
   in every tier whose disc-level membership includes that disc and still shows uncertainty when
   selected.
4. Confirm a track confidently matched in two tiers remains visible in both and in `ALL`.
5. Switch tiers while a row is selected. Confirm exact-row restoration, same-disc first-row fallback,
   and absent-disc clear/top/status behavior remain truthful against the filtered rows.
6. Confirm the buttons read left-to-right: `ALL`, `PRIME`, `NEW`, `2nd SORT`.
7. Confirm search and row counts reflect the filtered rows and Folder Tree remains unchanged.

Expected safety result: no row is hidden merely because its current tier uses fallback or because no
tier has a confident match; no filesystem, SQL, or catalog data changes occur.

Cleanup: none.

Post-completion user test: mandatory.

## Completion log

- 2026-08-04: Plan created after owner confirmation of the confidence-only exclusion rule and the
  requested selector order. No source code changed during planning.
- 2026-08-04: Stage 1 completed. Added and verified the pure snapshot-backed confidence index.
- 2026-08-04: Stage 2 completed. Ordinary row loading, preload caching, refresh detection, and
  tier-switch restoration now use track-confidence visibility consistently.
- 2026-08-04: Stage 3 completed. Selector order is now `ALL`, `PRIME`, `NEW`, `2nd SORT` with existing
  UI contracts preserved.
- 2026-08-04: Stage 4 completed. Reviews, documentation refresh, required build, and complete non-UI
  verification passed. Plan archived for mandatory owner acceptance; no installer was rebuilt.
