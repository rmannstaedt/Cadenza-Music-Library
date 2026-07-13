# Audio Folder Naming Migration

**Status:** Superseded on 2026-07-12 by `2026-07-12-folder-tree-filesystem-integration.md`; do not apply the generated manifest  
**Created:** 2026-07-11  
**Last updated:** 2026-07-12  
**Owner/context:** MusicLibrary filesystem integration and F-drive naming migration

> This plan and its artifacts describe the abandoned ` -dddd[a]` target convention.
> They remain useful as safety and inventory evidence only. The approved direction is
> the gradual in-app Folder Tree workflow and `<title> #dddd[a]` convention documented
> in the replacement plan. No Apply operation from this plan is authorized.

## Goal

Safely migrate recognized audio catalog folders from the current mixed identifier placement to one uniform trailing identifier token, while preserving every file, directory, catalog identity, segment suffix, timestamp, and descriptive name character not explicitly involved in moving the identifier.

Proposed target convention:

```text
<existing human-readable description> -<four-digit DiscIndex><optional lowercase segment>
```

Examples:

```text
Royal Philharmonic Chamber Ensemble - Dvorak - String Quartet No. 12 -0106
Beethoven - Symphonies -1777c
'1492' Conquest of Paradise - Vangelis -0734
```

## Non-Goals

- Do not redesign descriptive folder names during the mechanical migration.
- Do not rename audio files, `disk N` folders, structural category folders, or unrecognized folders.
- Do not process `F:\CD-RIP\-incoming-` or any descendant.
- Do not change `DiscIndex`, `Disc.Id`, database rows, FLAC tags, notes, or audio content.
- Do not implement Resonic playback, notes export, or the permanent MusicLibrary filesystem feature in this migration.
- Do not allow FreeFileSync or another tool to propagate changes before local verification and the rollback decision gate.

## Assumptions

- `F:\MUSIC` is the primary curated collection.
- `F:\MUSIC - LESS GOOD` is a secondary collection root.
- `F:\CD-RIP` is a staging root where overlap with curated locations is expected.
- `F:\CD-RIP\-incoming-` contains unprocessed material and is outside the catalog association boundary.
- Existing leading identifiers use `dddd` plus an optional lowercase segment letter.
- Existing identifiers beneath `MUSIC\MUSICAL & PLAYS` use a final `(dddd)` token; other quoted, parenthesized, or embedded numbers are descriptive text.
- A folder may share a numeric base ID with other folders when distinct suffixes identify intentional segments.
- The migration will run locally on the F: volume using PowerShell 7 / modern .NET long-path handling.
- No source or target folder will be edited concurrently during an apply or rollback run.

## Current Problem

The current tree contains approximately 1,800 catalog-bearing directories and uses two identifier-placement conventions. Several paths are already longer than the traditional Windows `MAX_PATH` boundary, and the collection is synchronized to a file server with FreeFileSync. A broad manual rename would make transcription mistakes, duplicate targets, incomplete batches, ambiguous rollback, accidental sync propagation, and inconsistent split-disc suffixes difficult to detect.

Combining mechanical identifier movement with subjective descriptive retitling would remove the ability to prove a deterministic old-to-new mapping.

## Desired End State

- Every recognized catalog folder uses exactly one trailing ` -dddd[a]` identity token.
- All non-identity descriptive text is byte-for-byte equivalent at the end of the mechanical phase, aside from necessary trimming of the separator adjacent to the moved token.
- Every pre-migration catalog key maps to exactly one recorded post-migration path occurrence.
- Intentional split-disc suffixes are preserved.
- Expected staging overlap remains represented without being mistaken for a conflict.
- The migration manifest, verification report, and rollback manifest are retained until local use and file-server synchronization are accepted.
- Later descriptive improvements can be made gradually without changing or rediscovering filesystem identity.

## Behavior-Preserving Boundary

- Files and subdirectories remain on the same F: volume and are renamed only through their containing catalog directory.
- File contents, sizes, modification timestamps, FLAC metadata, and relative structure below each catalog directory remain unchanged.
- The SQL catalog remains authoritative and unchanged.
- Existing root roles and the exclusion of `CD-RIP\-incoming-` remain unchanged.
- No source directory is deleted, copied to another volume, merged, or overwritten.

## Intentional Behavior Changes

- Catalog folder identity moves from a leading token or special trailing parenthetical token to the uniform final ` -dddd[a]` form.
- Alphabetical filesystem sorting becomes description-first rather than identifier-first.
- The `MUSICAL & PLAYS` root no longer requires a special identity format after migration.

## Proposed Migration Utility And Artifacts

Recommended implementation: a repository-owned PowerShell 7 utility under `scripts/` with explicit `Plan`, `Apply`, `Verify`, and `Rollback` modes. Use modern `System.IO` APIs for same-volume directory renames. The normal mode must be read-only; mutation must require both an approved manifest and an explicit apply/rollback switch.

Durable run artifacts should be written outside the audio tree, under a dated directory such as:

```text
artifacts/folder-migration/2026-07-11-HHmmss/
```

Required artifacts:

- immutable JSON or CSV migration manifest;
- human-readable review report;
- rejected/ambiguous candidate report;
- preflight inventory summary;
- apply journal recording every attempted and completed state transition;
- post-apply verification report;
- reverse rollback manifest;
- FreeFileSync preview evidence and final acceptance note.

## Recognition And Transformation Rules

1. Exclude `CD-RIP\-incoming-` before attempting any identifier parsing.
2. Recognize already-migrated folders by final ` -dddd[a]`; report and skip them idempotently.
3. Under ordinary roots, recognize only a leading `dddd[a] ` token.
4. Beneath `MUSIC\MUSICAL & PLAYS`, recognize only final `(dddd[a])` as the legacy ID.
5. Never interpret quoted numbers, embedded years, opus numbers, bracketed title numbers, or other parenthetical numbers as IDs.
6. Preserve the four-digit representation and lowercase segment suffix.
7. Reject a folder containing conflicting recognizable identity tokens.
8. Reject a proposed target that already exists or collides case-insensitively with any other target.
9. Reject nested catalog candidates unless the tool can prove a safe deepest-first order and correctly rewrite descendant manifest paths.
10. Never infer or rewrite the descriptive portion from database metadata.

## Risks And Mitigations

- **Wrong ID extraction:** Use root-specific anchored parsers, catalog cross-checking, fixtures for quoted/embedded numbers, and a zero-mutation planning pass.
- **Target collision or overwrite:** Require a globally reviewed target set and fail the entire batch before applying if any target exists or duplicates another target.
- **Partial run or interruption:** Journal every source-to-temporary and temporary-to-final transition; make verify and rollback resumable from the journal.
- **Rename cycles/case-only changes:** Use a unique temporary directory name within the same parent before finalization when needed; never improvise temporary names during recovery.
- **Long paths:** Record old/new lengths, component lengths, and the longest descendant file path. Reject components exceeding filesystem limits and validate the longest-path pilot through the chosen APIs and Resonic.
- **Open handles:** Stop MusicLibrary, Resonic, FreeFileSync/RealTimeSync, rippers, taggers, and other media tools before apply or rollback.
- **FreeFileSync propagates an unverified mass change:** Pause scheduled/real-time jobs, complete local verification first, then inspect a comparison preview before synchronization.
- **Remote mirror performs delete-and-copy instead of move:** Confirm that the existing FreeFileSync pair has a valid database and `Detect moved files` enabled where supported. The manual states that move detection requires the database and stable file IDs; preview the proposed operations and stop if it plans substantial retransmission or unsafe deletion.
- **Loss of rollback after later edits:** Keep the collection frozen until local acceptance. After acceptance, rollback must re-plan and reject paths that gained new or changed content.
- **Backup mirrors the mistake:** Take or retain an independent pre-migration snapshot/version before allowing the mirror job to run.
- **Subjective retitling introduces mistakes:** Separate it from the mechanical migration and perform it later in small, user-reviewed batches.

## Stages

### 1. Resolve Migration Decisions

**Status:** Completed 2026-07-11  

**Type:** Decision  
**Goal:** Freeze the naming grammar, scope, backup strategy, and synchronization handling before building or running anything.

**Resolved decisions:**

- Final identity format is ` -dddd[a]`.
- Migrate `MUSIC`, `MUSIC - LESS GOOD`, and processed folders under `CD-RIP`; always exclude `CD-RIP\-incoming-`.
- The mechanical phase changes only the position/format of the existing identity token and preserves descriptive text.
- FreeFileSync is configured and ready; no automated tasks are running.
- The collection may remain frozen indefinitely during review and migration.
- Run a small representative pilot before any wider batch.
- Use local migration first, local verification, then FreeFileSync preview and controlled propagation.

**Rollback point:** No changes exist.  
**Stop/review criteria:** Do not continue until destructive-behavior, backup, and synchronization decisions are explicit.  
**Continue automatically:** No.

### 2. Implement And Test A Manifest-First Utility

**Status:** Completed 2026-07-12 — implementation, safety hardening, and synthetic tests pass  

**Type:** Implementation and test  
**Goal:** Build a default-read-only tool that can plan, validate, apply, verify, and reverse deterministic same-volume directory renames.

**Affected areas:**

- New focused utility under `scripts/`.
- Test fixture trees under a temporary workspace, not F:.
- Optional usage documentation adjacent to the script.

**Concrete steps:**

1. Implement exact old/new parsers and root/exclusion policy.
2. Generate manifests without changing directories.
3. Capture source/target paths, base ID, suffix, root role, old/new lengths, descendant file count, total bytes, and state.
4. Validate ID preservation, duplicate targets, existing targets, illegal names, path-component limits, nested candidates, and inaccessible directories.
5. Implement apply as journaled same-parent renames with fail-fast preflight.
6. Implement verify and rollback from the immutable manifest and journal.
7. Make repeated Plan and Verify runs idempotent.

**Tests:**

- ordinary leading IDs;
- suffixed split discs;
- `MUSICAL & PLAYS` trailing IDs;
- quoted numbers and years in titles;
- structural and `disk N` folders;
- excluded incoming subtree;
- already-migrated names;
- target collisions and malformed/conflicting IDs;
- Unicode names;
- nested candidates;
- simulated interruption after the temporary phase;
- rollback after complete and partial application;
- paths beyond 260 characters in the temporary test root where supported.

**Behavior preserved:** No production or F-drive directories are touched during implementation tests.  
**Rollback point:** Remove the utility and fixture artifacts.  
**Stop/review criteria:** Apply mode must remain unavailable unless all preflight validation succeeds.  
**Documentation impact:** Document operational switches and safety invariants.  
**Continue automatically:** Yes, but only through local fixture testing.

### 3. Generate And Review The Live Dry-Run Manifest

**Status:** In progress — live manifest and database comparison generated; review decisions remain  

**Type:** Verification and decision  
**Goal:** Produce the complete proposed mapping from the live F: tree without mutation.

**Concrete steps:**

1. Freeze rips/transfers long enough to obtain a consistent scan.
2. Generate the manifest and reports.
3. Cross-check recognized numeric IDs against a fresh native MusicLibrary backup or equivalent read-only SQL query.
4. Report missing database IDs, database file-media entries with no location, ambiguous IDs, duplicate exact segment keys, unrecognized likely catalog folders, existing target paths, and path-length risks.
5. Verify that `CD-RIP\-incoming-` contributes zero candidates.
6. Review every rejection and a representative sample of accepted mappings.

**Verification:** Candidate counts, ID/suffix multiset, root counts, and before/after path-length distributions must be reported.  
**Rollback point:** Delete only generated dry-run artifacts if no longer wanted; F: remains unchanged.  
**Stop/review criteria:** Zero collisions, zero overwrites, zero unexplained ID changes, and explicit user approval of the manifest.  
**Continue automatically:** No.

### 4. Establish Recovery And Synchronization Safety

**Type:** Verification  
**Goal:** Ensure a mistake cannot immediately propagate or destroy the last known-good copy.

**Concrete steps:**

1. Complete and verify the current FreeFileSync job before migration.
2. Preserve a dated server snapshot, versioned backup, or independently protected pre-migration copy.
3. Pause scheduled FreeFileSync and RealTimeSync jobs.
4. Save/export the current FreeFileSync configuration and preserve its `sync.ffs_db` files.
5. Confirm available disk space if the server might fall back to copy-and-delete.
6. Close programs that may hold audio-tree handles.

**Verification:** Demonstrate recovery of at least one test folder from the protected pre-migration copy.  
**Rollback point:** No F-drive rename has occurred.  
**Stop/review criteria:** Do not apply without an independent recovery source and paused synchronization.  
**Continue automatically:** No.

### 5. Apply A Representative Pilot Batch

**Type:** Implementation and verification  
**Goal:** Prove the migration and rollback mechanics on a small, deliberately varied batch.

**Pilot should include:**

- a simple modern album;
- a classical album with nested `disk N` folders;
- a suffixed split disc;
- a `MUSICAL & PLAYS` folder containing unrelated numbers in its title;
- a processed `CD-RIP` folder;
- one of the longest-path candidates.

**Concrete steps:**

1. Apply only approved pilot manifest rows.
2. Verify source absence, target presence, ID/suffix preservation, file counts, total bytes, timestamps, descendant relative paths, and journal completeness.
3. Open representative files directly and through Resonic.
4. Run rollback and verify restoration.
5. Reapply the same pilot and verify idempotent final state.

**Rollback point:** Journaled reverse rename before any FreeFileSync run.  
**Stop/review criteria:** Any mismatch, inaccessible file, unexpected application behavior, or non-reversible state stops the migration.  
**Continue automatically:** No.

### 6. Apply In Reviewed Batches

**Type:** Implementation and verification  
**Goal:** Complete the local migration without a single all-or-nothing rename event.

**Batch policy:**

- Process one top-level category or another bounded set at a time.
- Re-run preflight immediately before each batch.
- Do not continue after any failed row.
- Verify each batch before authorizing the next.
- Keep synchronization paused throughout the local migration and rollback window.

**Verification after every batch:**

- completed/failed/skipped journal totals;
- unchanged ID/suffix multiset;
- unchanged descendant file count and total bytes;
- no old paths remaining for completed rows;
- every target accessible;
- no unrecognized partial temporary names.

**Rollback point:** Per-batch reverse manifest, while the tree remains frozen.  
**Stop/review criteria:** Any unexplained discrepancy or path-access error.  
**Continue automatically:** No.

### 7. Validate Locally And Accept Or Roll Back

**Type:** Verification and decision  
**Goal:** Decide whether the local migrated state is accepted before it reaches the server.

**Concrete steps:**

1. Perform a full post-migration scan.
2. Compare pre/post identity multisets and inventory summaries.
3. Verify all recognized directories use the new grammar and no temporary names remain.
4. Test MusicLibrary catalog lookup assumptions with a read-only reconciliation report.
5. Test Resonic with ordinary, split, nested, Unicode, and longest-path examples.
6. Manually browse representative categories for usability.

**Rollback point:** Full reverse manifest before synchronization or new content changes.  
**Stop/review criteria:** Explicit user acceptance is mandatory.  
**Continue automatically:** No.

### 8. Propagate Through FreeFileSync Under Preview Control

**Type:** Verification and implementation  
**Goal:** Reproduce the accepted rename safely on the file server.

**Concrete steps:**

1. Run FreeFileSync Compare only.
2. Confirm whether moves/renames are detected rather than mass copy-and-delete.
3. Review deletion/versioning destinations and operation counts.
4. Stop if the preview is materially different from the accepted manifest or would remove the protected recovery copy.
5. Run synchronization only after approval.
6. Run a second comparison and require a clean/equal result.
7. Optionally run content comparison for the pilot/longest-path set or a statistically useful sample.

**Rollback point:** Protected server snapshot/version plus local migration manifest.  
**Stop/review criteria:** Unexpected deletions, retransmission scale, errors, or mismatched counts.  
**Continue automatically:** No.

### 9. Document The Durable Convention

**Type:** Documentation and review  
**Goal:** Record the final naming grammar and root policies for the future filesystem feature.

**Affected docs:**

- `.agents/context/decisions.md`
- `.agents/context/architecture.md` when filesystem integration is implemented
- `docs/business-rules.md`
- relevant user/installation documentation once the feature is user-visible
- `.agents/context/progress.md` and `HANDOFF.md` while work is active

**Follow-on reviews:**

- `code-review` for migration utility safety and verification contracts;
- `architecture-review` before permanent filesystem integration;
- `documentation-refresh` after the convention and feature behavior are accepted.

**Rollback point:** Documentation can be corrected independently; do not document unaccepted behavior as final.  
**Continue automatically:** Yes after acceptance.

## Verification Strategy

- Pure parser and transformation tests against representative names.
- Temporary-tree Plan/Apply/Verify/Rollback scenarios, including interruption recovery.
- Live read-only manifest review before any F-drive mutation.
- Database/backup identity cross-check.
- Per-batch file-count, total-byte, timestamp, and path inventory comparison.
- Longest-path access tests through the migration utility, MusicLibrary's future filesystem adapter, Resonic, and FreeFileSync.
- FreeFileSync Compare preview before sync and clean comparison afterward.
- Independent protected recovery copy retained until final acceptance.

Normal application build/test commands are required only if application or project source is changed:

```powershell
dotnet build MusicLibrary.slnx /nodeReuse:false -p:UseSharedCompilation=false
dotnet test MusicLibrary.Tests\MusicLibrary.Tests.csproj --filter "FullyQualifiedName!~Phase2WpfUiAutomationTests" /nodeReuse:false -p:UseSharedCompilation=false
```

The migration itself does not justify running WPF UI automation unless later application UI behavior is added; warn the owner and wait for confirmation before any such run.

## Decision Points

Resolved 2026-07-11:

1. **Final token:** Use ` -dddd[a]`.
2. **Roots:** Migrate all processed catalog roots, including processed `CD-RIP`, while permanently excluding `CD-RIP\-incoming-`.
3. **Description changes:** Preserve descriptive text during the mechanical migration; later semantic renaming is separate work.
4. **FreeFileSync:** It is configured and ready; retain the planned preview and recovery gates before propagation.
5. **Remote propagation:** Use FreeFileSync only after local acceptance and comparison preview.
6. **Rollback window:** The collection can remain frozen indefinitely; no automated tasks are running.
7. **Rollout:** Apply and reverse a small representative pilot before wider batches.

## Final User Test Instructions

### Prerequisites

- Approved immutable migration manifest.
- Verified pre-migration native MusicLibrary backup.
- Verified independent audio-tree recovery copy or snapshot.
- FreeFileSync/RealTimeSync paused.
- MusicLibrary, Resonic, rippers, and taggers closed during apply.

### Required actions

1. Review the pilot manifest and confirm each old/new path.
2. Apply the pilot.
3. Browse every pilot target and play at least one FLAC from each through Resonic.
4. Verify a split disc, a multi-disc nested release, a soundtrack with unrelated numbers in its title, a processed `CD-RIP` item, and the longest-path pilot.
5. Roll back the pilot and confirm the original paths and playback.
6. Reapply and accept the pilot.
7. After each production batch, inspect the journal and verification report before approving the next.
8. After full local migration, review the FreeFileSync comparison preview and confirm it proposes only the expected moves/renames and controlled deletions/versioning.
9. Synchronize, compare again, and open representative server-side files.

### Expected safety behavior

- Any collision, ambiguous identity, missing source, existing target, inaccessible descendant, inventory mismatch, or changed manifest row prevents mutation.
- An interrupted run resumes verification from the journal and never guesses the next state.
- Rollback refuses to overwrite a path or reverse a folder whose post-migration contents changed unexpectedly.

### Cleanup

- Keep manifests, journals, reports, and the protected pre-migration version until local playback, server synchronization, and subsequent normal use have been accepted.
- Resume scheduled synchronization and normal collection changes only after explicit acceptance.

Post-completion user test: mandatory.

## Completion Log

- 2026-07-11: Stage 1 decisions resolved. No audio-folder changes have been made.
- 2026-07-11: Added a manifest-first PowerShell 7 utility with Plan, Apply, Verify, and Rollback modes plus disposable synthetic tests. Tests passed for ordinary and special parsing, split suffixes, incoming exclusion, Unicode, collision/repeated-key rejection, manifest hash protection, apply/verify/rollback, interruption recovery, and paths longer than 260 characters.
- 2026-07-11: Focused code review blocked live dry-run use pending four hardening changes: require explicit entry IDs for every Apply operation; reject artifact output inside the audio root; reject/review reparse points and junctions; and give journals unique run identity instead of mixing repeated runs in fixed files.
- 2026-07-12: Implemented all four review fixes. Apply and Rollback require explicit entry IDs; artifacts and approved manifests are rejected inside the audio root; candidates containing reparse points/junctions are rejected and reported; and every mutation run receives a unique journal with run header, manifest hash, root, and selected IDs.
- 2026-07-12: Hardened synthetic tests passed, including the four review fixes. Stage 2 is complete; no audio-folder changes have been made.
- 2026-07-12: The first live Plan attempt stopped safely because full-drive enumeration encountered protected `F:\$RECYCLE.BIN`. Restricted enumeration to the three approved collection roots, added a regression fixture for unrelated roots, and reran the synthetic suite successfully.
- 2026-07-12: Generated the current read-only manifest at `artifacts/folder-migration/2026-07-12-live-dry-run-retry2/` with SHA-256 `BBD26197127DB057C4283C24F8CEC9CA99420BD39D50765EC8EBBC6E9060470F`. It contains 1,818 Ready entries, zero AlreadyMigrated entries, and four Rejected entries. No F-drive paths were changed.
- 2026-07-12: Cross-checked the manifest against 1,822 database discs. Every recognized folder ID exists in the database. Twenty database IDs have no individually recognized folder; three File-media IDs are intentionally combined in one unparsed multi-ID folder.
- 2026-07-12: Generalized the legacy trailing-parenthesis parser to processed `MUSICAL & PLAYS` categories under all approved roots, recognizing staged disc 1796; synthetic tests passed and the manifest was regenerated.
- 2026-07-12: Review items: Eivør folders `Krákan` and `Larva` both use 0862 although the database says 0861 and 0862; disc 0585 is nested beneath disc 0586 and requires manual placement review; and three multi-ID containers require an approved trailing multi-ID syntax before migration.
- 2026-07-12: Proposed six-entry pilot recorded in `pilot-selection.csv` and `pilot-entry-ids.txt`: simple modern 0646, nested soundtrack 0708, quoted-number soundtrack 0734, split segment 1777a, processed staging 1547, and longest-path candidate 0418. No pilot rename has been applied.
