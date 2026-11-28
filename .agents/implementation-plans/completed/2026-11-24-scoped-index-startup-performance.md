# Reduce the time to the first scoped Music index

| | |
| --- | --- |
| Status | Completed |
| Owner acceptance | Pending normal startup check |
| Created | 2026-11-24 |
| Last updated | 2026-11-24 |
| Owner and context | Ruben · initial Music/index in ALL and PRIME |
| Baseline | 6ec4459 |

## Goal

Reduce time to the first complete catalog result when Cadenza opens in a limiting tier. Ruben observed about 2.2 seconds for Music/index in ALL and about 6 seconds for the same view in PRIME on his catalog.

ALL can stream the index immediately. PRIME waits for the coherent SQL filepath snapshot and applies disc membership and filename confidence before publishing the requested rows. The main window and Folder Tree both request a full initial snapshot when an ordinary limiting view starts with no snapshot. The confidence index also matches filenames for tracks that have no eligible candidates in competing tiers. In a probe with 65,536 synthetic tracks, skipping those matches reduced median projection setup and filtering from 977.1 ms to 88.5 ms with identical visible Track IDs.

## Stage 1 — Reuse the initial snapshot

Use the existing startup Folder Tree preparation to load the one shared filepath snapshot for the ordinary catalog view. Keep the catalog-only fallback for a workspace without Folder Tree. Keep existing worker updates, current request checks, and non-modal loading feedback. Exercise ALL and PRIME startup, the first complete result and alert publication, navigation during the load, and release of the snapshot after recovery.

## Stage 2 — Skip filename scoring where it cannot change membership

Use the confidence index's existing candidate sets to tell whether any eligible file in a different tier could affect inclusion. Score filenames when that evidence exists. Check cross-tier, same-tier, unavailable, and uncertain input with the existing confidence and browser tests. Rerun the synthetic probe against the actual build and compare the selected Track IDs. SQL persistence and backup compatibility remain outside this performance change.

## Stage 3 — Review and verify

Review the changes for snapshot and selection correctness. Update the current architecture and project guide. Build the solution, run the focused tests and complete non-desktop suite, and record the synthetic comparison. Check for test processes. Revert the snapshot and matching changes independently if required.

Both implementation stages can continue automatically. The plan describes behavior-preserving changes and requires no choice about the catalog or installer.

## Final User Test Instructions

Use the same catalog and workstation for both tiers. In the verified Release build at `src/Cadenza/bin/Release/net11.0-windows/Cadenza.exe`, select Music/index and ALL, close Cadenza, and reopen it. Measure from launching to the first complete usable result rows. Repeat three times. Then repeat three times with Music/index and PRIME saved as the startup view. Compare the medians with the reported baseline. Check that PRIME shows the expected rows and that a disc split across active tiers still follows its filename evidence. While a scoped startup is in progress, switch to another ordinary view and verify the late initial load leaves that view selected. Restore the preferred startup view and tier after the test.

Post-completion user test: mandatory.

## Completion log

- 2026-11-24 · Traced the 2.5.1 startup path and reproduced avoidable filename scoring on a synthetic catalog. The workstation startup measurements came from the owner.
- 2026-11-24 · **Stage 1 complete.** The PRIME startup regression counted two initial snapshot reads on the baseline and one after the change. The first published result includes the PRIME row and excludes the NEW-only row. The ALL startup and application error alert regressions pass.
- 2026-11-24 · **Stage 2 complete.** The confidence index keeps tracks when it has no eligible candidate in another tier. The existing matcher still determines inclusion when another tier has candidates. Across five samples of each Release build, median setup and filtering fell from 974.7 ms to 228.0 ms on 65,536 synthetic tracks. The before and after builds returned exactly the same 60,932 PRIME Track IDs.
- 2026-11-24 · **Stage 3 complete.** The Release build had zero warnings and errors. The focused suites passed 84/84 and the complete non-desktop suite passed 898/898. Architecture, project guidance, whitespace, and process cleanup were checked. The benchmark folder was removed. Read-only workstation timings are recorded below.

## Read-only startup measurements on the owner’s catalog

The original 2.5.1 code at `6ec4459` and the updated source each ran in three fresh processes per tier on the configured catalog. The temporary builds used the release publish flags, original SQL reads, and real WPF grid. The probe used an in-memory view selection and skipped startup writes and the filesystem scan. Profile file hashes matched before and after the runs. Timings below are medians. SQL times include transfer and EF materialization. The display time ends at the first populated WPF frame. Some work overlaps and the launch totals include process and window initialization.

| Phase in seconds | 2.5.1 ALL | 2.5.1 PRIME | Updated ALL | Updated PRIME |
| --- | ---: | ---: | ---: | ---: |
| Launch to first populated frame | 1.76 | 6.28 | 1.74 | 3.09 |
| Storage bindings read | 0.40 | 0.39 | 0.39 | 0.38 |
| Music/index SQL read | 0.10 | 0.13 | 0.09 | 0.26 |
| First filepath snapshot SQL and journal | 0.00 | 0.60 | 0.00 | 0.55 |
| In-memory tier setup and filtering | 0.00 | 3.73 | 0.00 | 0.61 |
| Rows ready to first populated frame | 0.52 | 0.52 | 0.53 | 0.47 |

The original PRIME run fetched the 36,252 filepath observations twice. Its second snapshot spent a median 0.44 seconds in SQL, partly overlapping the index stream. The updated PRIME run fetched them once. Both builds displayed 8,640 rows in ALL and 7,104 in PRIME. The original PRIME launch samples were 6.28, 6.33, and 6.21 seconds. The updated PRIME samples were 3.64, 3.09, and 3.01 seconds.
