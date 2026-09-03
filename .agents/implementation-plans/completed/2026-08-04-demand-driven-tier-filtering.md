# Demand-driven tier filtering

Status: Complete
Created: 2026-08-04
Last updated: 2026-08-04
Owner/context: Codex with project owner; post-2.4.2 startup population regression

## Related guidance

- `AGENTS.md`
- `.agents/context/architecture.md`
- `.agents/standards/architecture-principles.md`
- `.agents/standards/coding-standards.md`
- `.agents/standards/ui-mechanics.md`
- `docs/quality-requirements.md`
- `docs/ui-behaviour.md`
- Skills: `implementation-plan`, `plan-runner`, `code-review`

## Goal

Remove the catalog-wide eager filename-confidence pass from limiting-tier ordinary-view loading. Evaluate tier confidence only for rows returned by the requested view while preserving truthful filtering, cancellation, row caching, and post-scan refresh behavior.

## Non-goals

- Do not change filename matching rules or confidence thresholds.
- Do not pre-parse physical filenames (optimization step 2).
- Do not add a persisted warm-view cache.
- Do not change Folder Tree behavior, SQL schema, installer, or application version.

## Assumptions and current state

- The shared SQL filepath snapshot remains the authoritative in-memory input.
- `CatalogTrackTierConfidenceIndex` already caches a track result lazily within one snapshot.
- The regression comes from `LibraryRowsLoader.ResolveProjection` forcing confidence evaluation for every catalog track before querying the selected view.
- Background preload may prepare row-cache entries but must not establish the visible request used for refresh suppression.

## Desired end state

- Projection setup classifies discs and prepares the lazy confidence index without matching every track.
- Streaming and preload paths evaluate only rows returned by their query.
- A visible request remembers both visible and currently filtered candidate identities for that requested view.
- A new filepath snapshot re-evaluates only those remembered identities to decide whether the visible view must reload.

## Behavior-preserving boundary

- Limiting tiers omit a track only when it is confidently found in another enabled tier and not in the selected tier.
- Tracks without a confident match remain visible.
- A changed match for any row in the current requested view triggers a reload, including a previously hidden row becoming visible.
- Preload alone never suppresses the first visible refresh check.
- `ALL` remains unfiltered.

## Risks and mitigations

- Risk: remembering only visible rows would miss hidden-to-visible changes. Mitigation: cache and remember the complete queried candidate identity set plus its visible subset.
- Risk: cached/preloaded rows could lose refresh evidence. Mitigation: store membership evidence alongside each row-cache entry and activate it only on a visible request.
- Risk: stale/superseded requests could establish membership. Mitigation: remember membership only at existing current-request publication gates.

## Stage 1 — Implementation and characterization tests

Type: implementation/test
Status: Complete

- Refactor `LibraryRowsLoader` projection caching so it no longer builds a global visible-track set.
- Make row-cache entries carry view-specific scope-membership evidence.
- Re-evaluate remembered candidate identities on filepath snapshot refresh.
- Add tests proving unrelated catalog tracks do not affect current-view refresh and cached filtered rows can become visible after refresh.
- Preserve cancellation and preload ownership.
- Rollback point: revert `LibraryRowsLoader` and the added focused tests.
- Stop criteria: focused tests or build fail, or behavior requires a new user-visible decision.
- Plan runner may continue automatically when verification passes.

## Stage 2 — Verification and review

Type: verification/review
Status: Complete

- Run focused projection/tier tests.
- Run the required solution build and complete non-UI suite.
- Use `code-review` to check correctness, concurrency, cache invalidation, and architecture boundaries.
- Update project context if the implementation changes durable ownership detail.
- Do not build an installer.
- Plan runner may continue automatically when verification passes.

## Verification strategy

- Focused: `dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter \"FullyQualifiedName~Phase1BProjectionSearchTests|FullyQualifiedName~CatalogTrackTierConfidenceIndexTests\" /nodeReuse:false -p:UseSharedCompilation=false`
- Build: `dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false`
- Complete non-UI: command required by `AGENTS.md`.
- Manual timing: compare the same limiting-tier view population against the current diagnostic installation/source build.

## Decision points

None. The user explicitly selected optimization step 1. Any material change to matching semantics, persistence, or UI behavior requires a new decision.

## Final User Test Instructions

Prerequisite: run the updated application against the same catalog and storage settings used for the reported comparison.

1. Start Music Library in the previously restored limiting tier and `Music > Classical > composer` view.
2. Measure from window appearance until rows are displayed.
3. Confirm rows still exclude entries confidently located only in another tier.
4. Move or rename a representative physical file between enabled tiers, run the normal filepath refresh/scan, and confirm the current view updates without restarting.
5. Confirm `ALL` still includes every catalog row.

Expected success: row population is materially faster and tier contents remain truthful. Expected safety behavior: uncertain/unmatched tracks remain listed, and a background preload alone does not claim the visible view is current. No cleanup is required; restore any test file move afterward.

Post-completion user test: mandatory.

## Completion log

- 2026-08-04: Plan created; implementation not yet started.
- 2026-08-04: Removed the catalog-wide eager confidence loop. Row streaming and preload now retain requested-view candidate and visible identity sets in cache entries; snapshot refresh re-evaluates only those candidates.
- 2026-08-04: Preserved in-flight semantics: an unchanged snapshot does not cancel current work, while a newer snapshot cancels a load based on the preceding evidence.
- 2026-08-04: Added/strengthened focused coverage for unrelated-track changes, cached hidden-to-visible changes, deterministic preload completion, and in-flight snapshot replacement.
- 2026-08-04: Focused tests passed 77/77; complete non-UI tests passed 684/684; required solution build passed with 0 warnings/errors. Code review found no unresolved issue. UI automation and performance smoke tests were intentionally not run without a desktop-free confirmation; owner timing acceptance remains mandatory.
- 2026-08-04: A read-only real-catalog probe of `Classical > composer` returned 3,945 of 8,418 catalog tracks. Warm requested-view confidence filtering measured 892.5-916.5 ms, versus approximately 3.87 seconds for the preceding catalog-wide pass; warm snapshot load measured 547.8-646.0 ms and row query/projection 58.9-80.9 ms. This is diagnostic evidence rather than owner UI acceptance.

