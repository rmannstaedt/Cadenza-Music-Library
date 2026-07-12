# Delete Empty Discs After Track Moves

Status: Complete
Created: 2026-07-12
Last updated: 2026-07-12
Owner/context: Disc ID move persistence and catalog integrity

## Goal

Ensure an atomic Disc ID move deletes every source disc left without tracks.

## Non-goals

- No reuse or decrement of catalog numbering state.
- No change to destination-disc selection or metadata rules.
- No direct delete-disc editor action.
- No deletion of discs that retain at least one track.
- No automatic cleanup or migration for empty discs created before this fix; the project owner will clean those rows manually.

## Current State

`UpdateDiscsAndTracksAsync` updates track foreign keys but does not delete emptied source discs. The view projects tracks and therefore hides those orphaned disc rows, while SQL still contains them. Discs 466 and 467 are confirmed examples.

## Desired State

- The same EF transaction that moves tracks identifies source discs with no unselected tracks and deletes them before commit.
- Partial moves keep their source disc.
- `CatalogState.NextDiscIndex` remains unchanged, so removed numbers are not reused.

## Risks And Mitigations

- Accidental source deletion during a partial move: determine emptiness from persisted tracks excluding only the tracks actually moved away, and cover both full and partial moves.
- Retry ambiguity: derive cleanup from each fresh context and preserve the existing idempotent retry path.

## Stages

### 1. Transactional move cleanup

Type: implementation/test

- Track original disc IDs only when a persisted track changes parent.
- Before commit, remove a source disc only when no non-moved track remains.
- Add repository transaction coverage for full and partial moves.

Verification: focused repository tests and non-UI suite.
Rollback point: repository implementation and tests.
Plan-runner may continue automatically: yes.

### 2. Documentation and release verification

Type: documentation/verification

- Update business rules, UI behavior, decisions, progress, and handoff.
- Run the complete non-UI suite and solution build.
- Rebuild the installer if the application version remains the release vehicle for this correction.

Verification:

```powershell
dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests" /nodeReuse:false -p:UseSharedCompilation=false
dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false
```

UI automation remains excluded unless the owner confirms the desktop is free.
Plan-runner may continue automatically: yes.

## Decision Points

Resolved from the catalog invariant and reported data:

- Empty source discs are deleted, not retained as invisible catalog rows.
- Existing empty discs are intentionally left for the project owner to clean manually.
- Deleted disc numbers remain consumed because the catalog high-water mark is untouched.

## Final User Test Instructions

1. After manually removing existing empty rows such as 466 and 467, move every track from a test source disc to an existing destination with `Edit disc ID`; expect the source disc row to be deleted automatically.
2. Move only some tracks from another source disc; expect its row and remaining tracks to stay.
3. Create a new disc afterward and confirm numbering continues from the existing high-water mark rather than reusing removed numbers.

Post-completion user test: mandatory.

## Completion Log

- 2026-07-12: Plan created after SQL evidence confirmed Disc ID moves update all track foreign keys but retain empty source disc rows.
- 2026-07-12: Existing-data migration removed from scope at the project owner's request; only future move transactions will enforce cleanup.
- 2026-07-12: `UpdateDiscsAndTracksAsync` now records immutable track IDs and original internal disc IDs for actual parent changes, deletes only source discs with no non-moved tracks, and commits move/edit/cleanup together.
- 2026-07-12: Repository integration coverage passes for two fully emptied source discs and for a partial move that preserves its source. Complete non-UI suite passed 245/245 after one timing-smoke rerun, solution build completed with zero warnings and errors, and the 1.3.9 installer was rebuilt.
