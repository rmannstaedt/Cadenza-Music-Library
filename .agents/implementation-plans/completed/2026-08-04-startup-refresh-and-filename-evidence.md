# Startup refresh and reusable filename evidence

Status: Complete
Created: 2026-08-04
Last updated: 2026-08-04
Owner/context: Codex with project owner; follow-up to demand-driven tier filtering

## Related guidance

- `AGENTS.md`
- `.agents/context/architecture.md`
- `.agents/standards/architecture-principles.md`
- `.agents/standards/coding-standards.md`
- `.agents/standards/ui-mechanics.md`
- `docs/quality-requirements.md`
- `docs/ui-behaviour.md`
- Skills: `implementation-plan`, `plan-runner`, `code-review`, `documentation-refresh`

## Goal

Remove the avoidable grey/second-publication effect when a startup filepath snapshot arrives, and reduce limiting-tier matching cost by parsing each relevant physical filename once per snapshot candidate set rather than once per catalog-track comparison.

## Non-goals

- Do not change filename matching semantics, confidence thresholds, or tier truth rules.
- Do not add a SQL indexed view, schema migration, persisted tier bitmask/table, or saved rendered-view cache in this pass.
- Do not change Folder Tree behavior, installer artifacts, or application version.
- Do not run desktop UI/performance automation without the project owner's explicit computer-free confirmation.

## Assumptions and current state

- Ordinary SQL view projection is already fast enough that it is not the primary regression.
- A startup scan can publish a newer filepath snapshot while the initial limiting-tier view is loading.
- The current refresh path cancels the earlier load, clears the grid, and starts again even when the requested view's membership ultimately has not changed.
- Candidate filenames contain reusable intrinsic evidence that can be prepared independently of any catalog track.

## Desired end state

- A newer snapshot waits for an in-flight visible scope load to finish before deciding whether a replacement is necessary.
- If replacement is necessary, the completed current rows remain visible until the replacement is ready and are then replaced atomically.
- Candidate evidence is prepared lazily per requested disc/tier candidate set and reused across all catalog rows compared with that set.
- Existing raw-candidate matcher callers remain behavior-compatible.

## Behavior-preserving boundary

- Limiting-tier contents and confidence decisions must remain identical.
- Cancellation caused by user navigation remains prompt; only the snapshot-refresh decision is coalesced.
- Cached-row and ordinary initial-load behavior remains unchanged.
- `ALL` remains unfiltered.

## Risks and mitigations

- Risk: waiting on an in-flight load could deadlock refresh. Mitigation: completion is signaled from the load's `finally` block with asynchronous continuations and no shared lock held while awaiting.
- Risk: changed membership could leave stale rows visible. Mitigation: re-evaluate remembered candidate identities against the newest snapshot after the in-flight load completes, then reload when membership differs.
- Risk: prepared evidence could subtly change matcher results. Mitigation: retain the raw API as a wrapper and add equivalence coverage across representative fixtures.
- Risk: eager preparation could reintroduce startup cost. Mitigation: prepare lazily per disc/tier candidate set, not catalog-wide.

## Stage 1 — Coalesced snapshot refresh

Type: implementation/test
Status: Complete

- Track completion of visible scope loads.
- Make snapshot membership refresh await an older in-flight load before re-evaluating the latest evidence.
- Add a refresh-load option that preserves existing rows until atomic replacement.
- Update focused tests for unchanged and changed membership during an in-flight load.
- Rollback point: revert loader/request/browser changes and focused tests.
- Stop criteria: concurrency cannot be made deterministic, or behavior requires a user-visible policy decision.
- Plan runner may continue automatically when verification passes.

## Stage 2 — Lazy reusable candidate evidence

Type: implementation/test
Status: Complete

- Separate candidate-intrinsic parsing from track-dependent scoring.
- Cache prepared evidence lazily for each requested disc/tier candidate set in `CatalogTrackTierConfidenceIndex`.
- Preserve the current raw matcher API for playback resolution and existing callers.
- Add equivalence and lazy-reuse focused coverage.
- Rollback point: revert matcher/index changes and focused tests.
- Stop criteria: observable matching semantics change or preparation becomes catalog-wide.
- Plan runner may continue automatically when verification passes.

## Stage 3 — Verification, measurement, and review

Type: verification/review/documentation
Status: Complete

- Run focused projection/tier/matcher tests.
- Run the required solution build and complete non-UI suite.
- Re-run the real-catalog probe for the same limiting-tier view and compare matching time.
- Use `code-review` for concurrency, caching, matching equivalence, and architecture boundaries.
- Refresh durable project context if ownership or behavior detail changed.
- Do not build an installer.
- Plan runner may continue automatically when verification passes.

## Verification strategy

- Focused: projection-refresh and matcher/index test classes.
- Build: `dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false`.
- Complete non-UI: command required by `AGENTS.md`.
- Manual timing: start in the same limiting tier and `Music > Classical > composer` view; observe first paint and any subsequent repaint.

## Decision point — Persisted tier materialization

After measured results and owner acceptance, decide whether a persisted per-track tier-confidence cache is warranted. This is a durable persistence/business-rule decision and is intentionally not automatic. A normal SQL index or indexed view is not expected to address filename matching cost; any materialized design must define invalidation for scans, file moves/renames, metadata edits, tier settings, and matcher-version changes.

## Final User Test Instructions

Prerequisite: run the updated application against the same catalog and storage settings used for the reported comparison.

1. Start Music Library in a limiting tier and `Music > Classical > composer`.
2. Confirm the first complete rows remain visible and the grid does not turn grey and repaint after the startup scan publishes.
3. Confirm entries confidently located only in another tier remain omitted.
4. Move or rename a representative physical file, run the normal scan/refresh, and confirm the visible rows update without being cleared first.
5. Compare window-start and row-display timing with the current 2.2-2.4 second observation.

Expected success: no grey intermediate state, no unnecessary second row publication when membership is unchanged, identical tier contents, and reduced requested-view filename matching time. Restore any test file move afterward.

Post-completion user test: mandatory.

## Completion log

- 2026-08-04: Plan created; Stage 1 started.
- 2026-08-04: Snapshot refresh now waits for an older visible scoped load before comparing the latest requested-view membership. Unchanged membership causes no second load; changed membership preserves the complete current rows until replacement. User navigation cancellation remains unchanged.
- 2026-08-04: Physical candidate sets are prepared lazily per encountered disc/role. Normalized text, key, explicit/anchored work numbers, and catalog-scheme lookups are reused without changing the raw matcher contract or confidence semantics.
- 2026-08-04: Real-catalog `Classical > composer` verification retained 3,146 included rows. Warm matching measured approximately 601.5-650.7 ms after preparation, versus 892.5-916.5 ms before it.
- 2026-08-04: Focused projection/matcher/index verification passed 147/147; complete non-UI verification passed 685/685; the required solution build passed with 0 warnings/errors. Code review found no unresolved concurrency, matching, ownership, or architecture issue. Desktop UI/performance automation was not run without a new computer-free confirmation. No version or installer change was made; owner UI timing/paint acceptance remains mandatory.
