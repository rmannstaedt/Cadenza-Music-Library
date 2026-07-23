# Relocated File Observation Cleanup

- Status: Completed
- Created: 2026-07-23
- Last updated: 2026-07-23
- Owner/context: Music Library audio-location reconciliation; requested after physically moving Disc ID 1536 from INCOMING to MUSIC
- Related standards: `AGENTS.md`, `.agents/standards/architecture-principles.md`, `.agents/standards/coding-standards.md`
- Related behavior docs: `docs/business-rules.md`, `docs/ui-behaviour.md`
- Skills: `implementation-plan`; follow with `code-review` and `documentation-refresh`

## Goal

Automatically forget obsolete missing file observations when a successful scan proves that the same catalog disc and exact filenames now exist in another audio-storage location.

## Non-goals

- Do not move, rename, or delete physical files.
- Do not change catalog discs or tracks.
- Do not infer relocation from fuzzy names, track numbers, metadata, sizes, hashes, or folder names.
- Do not remove unmatched, stale, unverified, or unavailable-root evidence.
- Do not add a schema migration or change backup formats.

## Assumptions and Decisions

- Disc identity is the shared catalog `Disc.Id`, reached through the observed Disc ID association.
- A filename match compares the basename including extension with `StringComparer.OrdinalIgnoreCase`, matching Windows filename semantics.
- Only observations already marked `Missing` by a successful enumeration are eligible for automatic cleanup.
- A matching missing file observation is removed when a `Known` observation for the same catalog disc has the same filename in another retained folder occurrence.
- Partial matches remove only matching missing files. Non-matching files remain `Missing`.
- A missing folder observation is removed only when cleanup removes all of its retained file observations. An empty missing folder with no filename evidence remains.
- A failed or unavailable scan preserves prior observations and performs no missing-state transition or relocation cleanup.

## Current Problem

Audio locations are retained by storage root and relative path. After files are moved between roots, a successful scan records the destination as `Known` and marks the old location `Missing`, but both observations remain indefinitely. The user must manually forget the obsolete source observations even when exact disc-and-filename evidence proves a move.

## Desired End State

After a successful scan:

- exact same-disc filename matches at a known destination remove their old missing observations;
- a fully matched missing source folder disappears from NEW > Unknown;
- a partially matched source folder remains with only genuinely absent filenames;
- unsuccessful scans never cause cleanup.

## Behavior-Preserving Boundary

Scanning, path parsing, catalog association, stale/unverified handling, manual Forget, UI projection, backup/import, and physical filesystem behavior remain unchanged. The Folder Tree continues to display the SQL snapshot; it simply no longer receives redundant missing rows after proven relocation.

## Affected Areas

- `Infrastructure/Persistence/AudioFileLocationRepository.cs`
- `MusicLibrary.Tests/AudioFileLocationRepositoryTests.cs`
- `docs/business-rules.md`
- `.agents/context/progress.md`
- `.agents/context/HANDOFF.md`

No schema, migration, installer, or version change is planned.

## Risks and Mitigations

- False matches between unrelated files with the same name: require the same catalog `Disc.Id` and exact Windows-style filename.
- Loss of partial evidence: delete per-file matches only and retain unmatched files.
- Data loss on unavailable storage: cleanup runs only after successful enumeration; failed scans return before reconciliation.
- Startup performance regression: restrict cross-root comparison to catalog discs affected by the current successful scan and use in-memory hash lookup after one bounded query.
- Retry/transaction inconsistency: perform status reconciliation and cleanup inside the existing database transaction.

## Stages

### Stage 1 — Characterization tests

- Status: Complete
- Type: Test
- Goal: Lock down full relocation, partial relocation, exact-name, and failed-scan safety behavior.
- Files: `MusicLibrary.Tests/AudioFileLocationRepositoryTests.cs`
- Steps:
  1. Add a scan-result helper accepting explicit filenames.
  2. Add a full-match scenario proving the old missing folder and files disappear.
  3. Add a partial-match scenario proving only unmatched missing filenames remain.
  4. Add a failed-root scenario proving known source observations are preserved and not cleaned.
  5. Verify filename comparison is exact apart from Windows casing.
- Unchanged: Physical files are not involved; existing reconciliation tests remain valid.
- Verification: focused `AudioFileLocationRepositoryTests`.
- Risk: Tests may accidentally depend on scan order; cover destination-before-source-missing and source-missing-before-destination where practical.
- Rollback: Test-only commit/state.
- Stop criteria: Expected behavior is unambiguous and tests fail before implementation.
- Documentation impact: None yet.
- Automatic continuation: Yes.

### Stage 2 — Persistence reconciliation

- Status: Complete
- Type: Implementation
- Goal: Prune only proven relocated missing observations.
- Files: `Infrastructure/Persistence/AudioFileLocationRepository.cs`
- Steps:
  1. Collect affected catalog disc IDs from the successfully reconciled scan scope.
  2. Persist current reconciliation state inside the existing transaction.
  3. Load known and missing occurrences only for affected discs.
  4. Remove exact matching missing file rows.
  5. Remove missing parent folders only when no retained file evidence remains.
  6. Save and commit atomically.
- Unchanged: Failed scans return before cleanup; stale/unverified rows remain; no physical or catalog mutation.
- Tests: Run Stage 1 plus existing repository tests.
- Verification: focused repository test filter, then solution build.
- Risk: Repeated startup scans could cause broad queries; candidate-disc filtering is mandatory.
- Rollback: Revert repository implementation while retaining characterization tests as pending.
- Stop criteria: All focused tests pass and query scope is bounded.
- Documentation impact: Behavior rule needs documentation.
- Automatic continuation: Yes.

### Stage 3 — Review, documentation, and full verification

- Status: Complete
- Type: Review / Documentation / Verification
- Goal: Confirm correctness, architecture fit, performance safety, and durable documentation.
- Files: behavior docs and context files listed above.
- Steps:
  1. Run the `code-review` workflow on the final diff.
  2. Run `documentation-refresh` for reconciliation behavior and current status.
  3. Build the solution.
  4. Run the complete non-UI suite.
  5. Inspect the final diff for unrelated changes and design drift.
- Unchanged: Existing uncommitted Folder Tree search/typed-jump work is preserved.
- Verification:
  - `dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false`
  - `dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests&FullyQualifiedName!~Phase3PerformanceSmokeTests" /nodeReuse:false -p:UseSharedCompilation=false`
- Risk: Existing worktree changes can obscure scope; review only this feature’s hunks while preserving all prior work.
- Rollback: Revert feature-specific code/tests/docs only.
- Stop criteria: Build and non-UI suite pass; review has no unresolved findings.
- Documentation impact: Required.
- Automatic continuation: Yes.

## Verification Strategy

Automated tests must prove:

1. all matching filenames relocate cleanly;
2. partial filename matches retain only genuinely missing files;
3. different filenames do not match;
4. case-only filename differences follow Windows semantics;
5. failed enumeration preserves prior data;
6. existing multiple-occurrence and missing-state behavior still passes.

No WPF automation is required because the UI already projects retained SQL observations and this change adds no UI mechanics.

## Decision Points / Open Questions

None. The user explicitly defined the matching and missing-retention policy. Exact filename equality is implemented as basename including extension, case-insensitive for Windows.

## Final User Test Instructions

Prerequisites:

- Start with one catalog disc represented in INCOMING.
- Move all or some of its files to a folder for the same Disc ID under MUSIC.

Actions and expected results:

1. Refresh the successfully accessible source and destination views.
2. For a full exact filename match, open NEW > Folder Tree > Unknown. The obsolete INCOMING folder and its files should no longer appear.
3. For a partial match, the obsolete INCOMING folder should remain and list only filenames not found under another known occurrence of that Disc ID.
4. Rename one moved file so its filename differs, refresh, and confirm the old filename remains `Missing`.
5. Make a root unavailable and refresh it. Confirm its prior observations are preserved rather than forgotten.
6. Confirm the physical folders/files and catalog disc metadata are untouched.

Cleanup/reset: Restore any temporarily renamed or moved test files and refresh the affected views.

**Post-completion user test: mandatory.**

## Completion Log

- 2026-07-23: Plan created from the agreed same-disc exact-filename relocation rule.
- 2026-07-23: Added full-match, partial-match/exact-name, and failed-scan integration coverage. Focused persistence tests pass 17/17.
- 2026-07-23: Implemented candidate-disc-bounded, transaction-contained cleanup in `AudioFileLocationRepository`.
- 2026-07-23: Code review found no unresolved correctness, persistence, performance, or layer-boundary issues. Durable rules and current context were refreshed.
- 2026-07-23: Isolated solution build passes with zero warnings/errors. Complete non-UI verification passes 487/487. Normal output was unavailable because the owner had Music Library open, so verification used ignored repository-local/temporary output directories.
- 2026-07-23: Owner confirmed the normal startup scan removed the obsolete relocated observations from production data. Post-completion user acceptance passed; plan completed.
